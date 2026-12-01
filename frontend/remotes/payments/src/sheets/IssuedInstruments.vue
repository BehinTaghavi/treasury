<script setup lang="ts">
/**
 * The cheques or notes of a payment sheet with their latest state. An issued cheque is ticked «ثبت صیادی شد» once it is recorded in the
 * banks' Sayad system, and only then handed to its beneficiary («تحویل چک به ذینفع», owner 15 Nov 2026; the tick keeps the computer's
 * date and time and the user). Notes are handed over with their sheet.
 * «ابطال و تعویض» (owner's answer to QE12, 29 Nov 2026): a cheque or note not yet paid by the bank is cancelled with its reason — before it
 * is handed over, or when the beneficiary hands it back; its reversal voucher is in its steps and the request is to be paid again.
 * Cheque printing, step 3 (owner's answers to Q12–Q18, 1 Dec 2026): «پیش‌نمایش و چاپ» under the number of an issued cheque opens its
 * preview and prints it; every print is recorded with the user and the time.
 */
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'
import { computed, reactive, ref } from 'vue'
import { createApi, formatAmount, formatJalaliDateTime, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import { issuedStateNames, type IssuedLine } from './payments'
import ChequePrintPanel from './ChequePrintPanel.vue'

const props = withDefaults(defineProps<{ lines: IssuedLine[]; apiBase?: string; locale?: Locale; token?: () => string | undefined; accountTitle?: (id: string | null) => string }>(),
  { apiBase: '', locale: 'fa', token: undefined, accountTitle: () => '' })
const emit = defineEmits<{ changed: [] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
const state = (s: string) => (issuedStateNames[s] ? (fa.value ? issuedStateNames[s][0] : issuedStateNames[s][1]) : s)
const busy = ref(false)
/** The cheque whose preview and print are open. */
const printingId = ref<string | null>(null)
const isCheque = (l: IssuedLine) => l.kind.endsWith('Cheque')
const message = ref<{ kind: 'error' | 'ok'; text: string } | null>(null)
const deliver = reactive<Record<string, { date: string; receivedBy: string }>>({})
const form = (l: IssuedLine) => (deliver[l.id] ??= { date: todayJalali(), receivedBy: '' })

async function tick(l: IssuedLine, registered: boolean) {
  busy.value = true
  const r = await api.post<string>(`/api/cashflow/instruments/${l.id}/sayad-registration`, { registered })
  busy.value = false
  message.value = r.ok ? null : { kind: 'error', text: translate(r.code, props.locale) }
  if (r.ok) emit('changed')
}

const cancelling = reactive<Record<string, { open: boolean; date: string; reason: string }>>({})
const cancelForm = (l: IssuedLine) => (cancelling[l.id] ??= { open: false, date: todayJalali(), reason: '' })
const canCancel = (l: IssuedLine) => l.state === 'Issued' || l.state === 'Delivered'
async function cancel(l: IssuedLine) {
  const f = cancelForm(l)
  busy.value = true
  const r = await api.post<string>(`/api/cashflow/payments/instruments/${l.id}/cancel`, { date: f.date, reason: f.reason })
  busy.value = false
  message.value = r.ok
    ? { kind: 'ok', text: t(`${l.number} باطل شد؛ مبلغ آن به درخواست وجه برگشت و درخواست دوباره در «درخواست‌های وجه آماده پرداخت» است (تعویض: پرداخت دوباره با چک جدید).`,
      `${l.number} cancelled; its amount went back to the request, which is again ready for payment (replace it by paying again).`) }
    : { kind: 'error', text: translate(r.code, props.locale) }
  if (r.ok) { f.open = false; emit('changed') }
}

async function handOver(l: IssuedLine) {
  const f = form(l)
  busy.value = true
  // A current cheque on an account with a backup account is drawn from the backup now (owner's answer to QE4).
  const r = await api.post<string>(`/api/cashflow/payments/cheques/${l.id}/deliver`, { date: f.date, receivedBy: f.receivedBy.trim() || null })
  busy.value = false
  message.value = r.ok ? { kind: 'ok', text: t(`چک ${l.number} به ذینفع تحویل شد.`, `Cheque ${l.number} handed over.`) } : { kind: 'error', text: translate(r.code, props.locale) }
  if (r.ok) emit('changed')
}
</script>

<template>
  <div class="tr-scroll">
    <table class="tr-table">
      <thead>
        <tr>
          <th>{{ t('شماره', 'Number') }}</th><th>{{ t('حساب بانکی', 'Bank account') }}</th><th>{{ t('سررسید', 'Due') }}</th><th>{{ t('مبلغ', 'Amount') }}</th>
          <th>{{ t('وضعیت', 'State') }}</th><th>{{ t('ثبت صیادی شد', 'Recorded in Sayad') }}</th><th>{{ t('تحویل به ذینفع', 'Hand over') }}</th><th>{{ t('ابطال و تعویض', 'Cancel and replace') }}</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="l in lines" :key="l.id">
          <td class="num">{{ l.number }}
            <div v-if="isCheque(l) && l.state === 'Issued'"><button type="button" class="tr-link" @click="printingId = printingId === l.id ? null : l.id">{{ t('پیش‌نمایش و چاپ', 'Preview and print') }}</button></div>
          </td>
          <td class="small">{{ accountTitle(l.bankAccountId) || '—' }}</td>
          <td class="num">{{ l.dueDate ?? (l.details?.onDemand ? t('عندالمطالبه', 'On demand') : '—') }}</td>
          <td class="num">{{ money(l.amount) }}</td>
          <td><span :class="['tr-tag', l.state === 'Delivered' ? 'current' : l.state === 'Cancelled' ? 'cancelled' : 'later']">{{ state(l.state) }}</span>
            <div v-if="l.state === 'Cancelled'" class="muted small">{{ l.history.find(h => h.action === 'Cancel')?.date }} – {{ l.history.find(h => h.action === 'Cancel')?.note }}</div></td>
          <td>
            <template v-if="l.sayadRegistrationRequired">
              <label class="tr-check"><input type="checkbox" :checked="!!l.sayadRegisteredAt" :disabled="busy || !l.canChangeSayadRegistration"
                                             @change="tick(l, ($event.target as HTMLInputElement).checked)" />
                <span v-if="l.sayadRegisteredAt" class="muted small">{{ formatJalaliDateTime(l.sayadRegisteredAt, locale) }} – {{ l.sayadRegisteredBy }}</span></label>
            </template>
            <span v-else class="muted small">{{ t('ندارد (سفته)', 'n/a (note)') }}</span>
          </td>
          <td>
            <div v-if="l.allowedActions.includes('Deliver')" class="tr-buttons">
              <input v-model="form(l).date" dir="ltr" style="width: 7.5rem" :aria-label="t('تاریخ تحویل', 'Date handed over')" />
              <input v-model="form(l).receivedBy" style="width: 9rem" :placeholder="t('نام تحویل‌گیرنده', 'Received by')" :aria-label="t('نام تحویل‌گیرنده', 'Received by')" />
              <button type="button" class="tr-secondary" :disabled="busy" @click="handOver(l)">{{ t('تحویل', 'Hand over') }}</button>
            </div>
            <span v-else-if="l.sayadRegistrationRequired && l.state === 'Issued'" class="muted small">{{ t('پس از تیک «ثبت صیادی شد»', 'After the Sayad tick') }}</span>
            <span v-else class="muted small">{{ l.history.find(h => h.action === 'Deliver')?.date ?? '—' }}
              <template v-if="l.history.find(h => h.action === 'Deliver')?.note"> – {{ l.history.find(h => h.action === 'Deliver')?.note }}</template></span>
          </td>
          <td>
            <template v-if="canCancel(l)">
              <button v-if="!cancelForm(l).open" type="button" class="tr-link danger" :disabled="busy" @click="cancelForm(l).open = true">{{ t('ابطال', 'Cancel') }}</button>
              <div v-else class="tr-buttons">
                <input v-model="cancelForm(l).date" dir="ltr" style="width: 7.5rem" :aria-label="t('تاریخ ابطال', 'Date cancelled')" />
                <VoiceInput v-model="cancelForm(l).reason" maxlength="500" :locale="locale" style="width: 12rem" :placeholder="t('علت ابطال', 'Reason')" :aria-label="t(`علت ابطال ${l.number}`, `Reason for cancelling ${l.number}`)" />
                <button type="button" class="tr-secondary danger" :disabled="busy" @click="cancel(l)">{{ t('ابطال شود', 'Cancel it') }}</button>
                <button type="button" class="tr-link" @click="cancelForm(l).open = false">{{ t('انصراف', 'Back') }}</button>
              </div>
            </template>
            <span v-else class="muted small">—</span>
          </td>
        </tr>
      </tbody>
    </table>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    <ChequePrintPanel v-if="printingId" :key="printingId" :instrument-id="printingId" :api-base="apiBase" :locale="locale" :token="token" @close="printingId = null" @printed="emit('changed')" />
  </div>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
