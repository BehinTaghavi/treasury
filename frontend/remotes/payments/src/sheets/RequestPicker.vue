<script setup lang="ts">
/**
 * The approved payment request a payment form pays, and what the form takes from it (manual: «مشخصات درخواست وجه … به این فرم منتقل
 * می گردد»): requester and department, request number and date, beneficiary, purpose group, purpose, references, amount, what is paid
 * and what remains. Only requests of the form's kind are offered.
 */
import { computed } from 'vue'
import { formatAmount, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { methodNames, remainingOf, type PaidRequest } from './payments'

const props = withDefaults(defineProps<{ requests: PaidRequest[]; locale?: Locale; departmentName?: (id: string | null) => string; refTitles?: [string, string] }>(),
  { locale: 'fa', departmentName: () => '', refTitles: () => ['', ''] })
const model = defineModel<string>({ required: true })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const method = (m: string) => (methodNames[m] ? (fa.value ? methodNames[m][0] : methodNames[m][1]) : m)
const choices = computed<Choice[]>(() => props.requests.map(r => ({
  value: r.id, label: `${num(r.number)} – ${r.beneficiaryName} – ${money(remainingOf(r))} ${r.currency === 'IRR' ? t('ریال', 'Rial') : r.currency}`,
  hint: `${method(r.method)} · ${t('اولویت', 'priority')} ${num(r.priority)}`,
})))
const r = computed(() => props.requests.find(x => x.id === model.value) ?? null)
</script>

<template>
  <fieldset>
    <legend>{{ t('درخواست وجه تایید شده', 'Approved payment request') }}</legend>
    <label class="wide req">{{ t('درخواست وجه (شماره – ذینفع – مانده)', 'Request (number – beneficiary – remaining)') }}
      <SearchSelect v-model="model" :options="choices" required :aria-label="t('درخواست وجه', 'Payment request')"
                    :none-text="t('درخواست تایید شده‌ای از این نوع پرداخت نیست', 'No approved request of this kind')" />
    </label>
    <template v-if="r">
      <label>{{ t('شماره و تاریخ درخواست', 'Request no. and date') }} <span class="tr-box num">{{ num(r.number) }} – {{ r.date }}</span></label>
      <label>{{ t('نوع پرداخت', 'Payment method') }} <span class="tr-box">{{ method(r.method) }}</span></label>
      <label>{{ t('نام درخواست کننده', 'Requester') }} <span class="tr-box">{{ r.requesterName }}</span></label>
      <label>{{ t('واحد درخواست کننده', 'Requesting department') }} <span class="tr-box">{{ departmentName(r.requesterDepartmentId ?? r.departmentId) || '—' }}</span></label>
      <label class="wide">{{ t('ذینفع', 'Beneficiary') }} <span class="tr-box">{{ r.beneficiaryName }} <span class="muted num">({{ r.beneficiaryDetailCode }})</span>
        <span v-if="r.hasMainBeneficiaries" class="tr-tag later">{{ t('ذینفعان اصلی دارد', 'Has main beneficiaries') }}</span></span></label>
      <label>{{ t('گروه بابت', 'Purpose group') }} <span class="tr-box">{{ r.purposeGroupName }}</span></label>
      <label class="wide">{{ t('بابت', 'Purpose') }} <span class="tr-box">{{ r.purpose }}</span></label>
      <label v-if="r.reference1">{{ refTitles[0] || t('عطف ۱', 'Reference 1') }} <span class="tr-box">{{ r.reference1 }}</span></label>
      <label v-if="r.reference2">{{ refTitles[1] || t('عطف ۲', 'Reference 2') }} <span class="tr-box">{{ r.reference2 }}</span></label>
      <label>{{ t('مبلغ درخواست', 'Requested') }} <span class="tr-box num">{{ money(r.amount) }} {{ r.currency }}</span></label>
      <label>{{ t('پرداخت شده تاکنون', 'Paid so far') }} <span class="tr-box num">{{ money(r.paidAmount) }}</span></label>
      <label>{{ t('مانده قابل پرداخت', 'Remaining') }} <span class="tr-box num"><strong>{{ money(remainingOf(r)) }}</strong></span></label>
      <label v-if="r.dueDate">{{ t('سررسید درخواستی', 'Requested due date') }} <span class="tr-box num">{{ r.dueDate }}</span></label>
      <label v-if="r.note" class="wide">{{ t('توضیحات درخواست', 'Request remarks') }} <span class="tr-box">{{ r.note }}</span></label>
    </template>
  </fieldset>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
