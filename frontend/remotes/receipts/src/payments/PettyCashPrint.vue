<script setup lang="ts">
/**
 * The printed «لیست پرداخت های تنخواه گردان» (new-version manual, reports): the statement's payments with their purpose groups, references,
 * accounts and amounts, the approved total, what was not approved («واخواهی») and the remaining petty cash, with the signatures of the
 * holder, the one who entered it and the one who recorded it. Company name and logo at the top (owner's answer to QC1).
 */
import { computed, onMounted, ref } from 'vue'
import { amountInWords, COMPANY_LOGO_PATH, COMPANY_PATH, formatAmount, toPersianDigits, type CompanyProfile, type Locale, type TreasuryApi } from '@treasury/ui-kit'
import type { PettyCashStatement } from './pettyCash'

const props = withDefaults(defineProps<{ api: TreasuryApi; apiBase?: string; statement: PettyCashStatement; locale?: Locale; accountName?: (code: string) => string | undefined }>(),
  { apiBase: '', locale: 'fa', accountName: undefined })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const digits = (s: string | number | null | undefined) => (s == null ? '' : fa.value ? toPersianDigits(String(s)) : String(s))
const money = (n: number) => formatAmount(n, props.locale)
const company = ref<CompanyProfile | null>(null)
const logo = computed(() => (company.value?.hasLogo ? `${props.apiBase}${COMPANY_LOGO_PATH}?v=${company.value.version}` : null))
onMounted(async () => { const r = await props.api.get<CompanyProfile>(COMPANY_PATH); if (r.ok) company.value = r.value })
</script>

<template>
  <div v-for="copy in ['screen', 'print']" :key="copy">
    <Teleport to="body" :disabled="copy === 'screen'">
      <div :class="copy === 'print' ? 'tr-print-root' : ''">
        <div class="tr-print-sheet" :dir="fa ? 'rtl' : 'ltr'">
          <div class="head">
            <div class="side"><img v-if="logo" :src="logo" alt="" class="logo" /><strong>{{ company?.name || t('نام شرکت: ..........', 'Company: ..........') }}</strong>
              <span>{{ t('واحد خزانه‌داری', 'Treasury') }}</span></div>
            <strong class="title">{{ t('لیست پرداخت‌های تنخواه گردان', 'Petty cash payments') }}</strong>
            <div class="side end"><span>{{ t('شماره سریال:', 'Serial no.:') }} <strong>{{ digits(statement.number) }}</strong></span>
              <span>{{ t('تاریخ:', 'Date:') }} <strong>{{ digits(statement.date) }}</strong></span></div>
          </div>
          <table>
            <tbody>
              <tr><th>{{ t('دارندهٔ تنخواه گردان', 'Holder') }}</th><td>{{ statement.holderName }} ({{ digits(statement.holderDetailCode) }})</td>
                <th>{{ t('میزان تنخواه گردان', 'Amount') }}</th><td class="amount">{{ money(statement.fundAmount) }}</td></tr>
            </tbody>
          </table>
          <table>
            <thead><tr><th>{{ t('ردیف', 'No.') }}</th><th>{{ t('تاریخ پرداخت', 'Date') }}</th><th>{{ t('گروه بابت', 'Group') }}</th><th>{{ t('عطف ۱', 'Ref. 1') }}</th>
              <th>{{ t('عطف ۲', 'Ref. 2') }}</th><th>{{ t('بابت', 'Purpose') }}</th><th>{{ t('حساب معین', 'Account') }}</th><th>{{ t('تفصیل ۱', 'Detail 1') }}</th>
              <th>{{ t('تفصیل ۲', 'Detail 2') }}</th><th>{{ t('مبلغ', 'Amount') }}</th><th>{{ t('تاییدیه', 'Approved') }}</th></tr></thead>
            <tbody>
              <tr v-for="(l, i) in statement.lines" :key="i">
                <td>{{ digits(i + 1) }}</td><td>{{ digits(l.paymentDate) }}</td><td>{{ l.purposeGroupName }}</td><td>{{ digits(l.reference1) }}</td><td>{{ digits(l.reference2) }}</td>
                <td>{{ l.purpose }}</td><td>{{ digits(l.ledgerAccountCode) }} {{ l.ledgerAccountCode ? accountName?.(l.ledgerAccountCode) ?? '' : '' }}</td>
                <td>{{ digits(l.detail1Code) }}</td><td>{{ digits(l.detail2Code) }}</td><td class="amount">{{ money(l.amount) }}</td><td>{{ l.approved ? '✓' : t('واخواهی', 'no') }}</td>
              </tr>
              <tr class="sum"><td colspan="9">{{ t('جمع پرداخت‌های تایید شده', 'Approved payments') }}</td><td class="amount">{{ money(statement.approvedTotal) }}</td><td /></tr>
              <tr><td colspan="9">{{ t('جمع کل مبلغ واخواهی', 'Not approved') }}</td><td class="amount">{{ money(statement.rejectedTotal) }}</td><td /></tr>
              <tr><td colspan="9">{{ t('باقیماندهٔ تنخواه گردان', 'Remaining petty cash') }}</td><td class="amount">{{ money(statement.remaining) }}</td><td /></tr>
              <tr><td colspan="11">{{ t('جمع تایید شده به حروف:', 'Approved in words:') }} <strong>{{ amountInWords(statement.approvedTotal) }} {{ t('ریال', 'Rial') }}</strong></td></tr>
            </tbody>
          </table>
          <table class="signatures">
            <thead><tr><th>{{ t('دارندهٔ تنخواه گردان', 'Holder') }}</th><th>{{ t('وارد کنندهٔ اطلاعات', 'Entered by') }}</th><th>{{ t('تایید کننده (رئیس حسابداری)', 'Approved by (chief accountant)') }}</th></tr></thead>
            <tbody><tr>
              <td><span>{{ statement.holderName }}</span><span>{{ t('امضا:', 'Signature:') }}</span></td>
              <td><span>{{ statement.recordedBy }}</span><span>{{ t('امضا:', 'Signature:') }}</span></td>
              <td><span>{{ statement.finalisedBy }}</span><span>{{ t('امضا:', 'Signature:') }}</span></td>
            </tr></tbody>
          </table>
          <div class="remarks">{{ t('توضیحات:', 'Remarks:') }} {{ statement.note }}</div>
        </div>
      </div>
    </Teleport>
  </div>
</template>

<style scoped>
.tr-print-sheet { box-sizing: border-box; width: 210mm; max-width: 100%; margin: 1rem auto; padding: 11mm 12mm; background: #fff; color: #111; border: 1px solid #cbd2d9;
  font-family: Vazirmatn, Tahoma, sans-serif; font-size: 9pt; line-height: 1.4; display: flex; flex-direction: column; gap: 2.2mm; }
.head { display: flex; align-items: flex-end; justify-content: space-between; gap: 4mm; padding-bottom: 2mm; border-bottom: 2px solid #111; }
.side { display: flex; flex-direction: column; gap: .5mm; flex: 1; }
.side.end { align-items: flex-end; }
.logo { max-height: 14mm; max-width: 40mm; object-fit: contain; align-self: flex-start; }
.title { flex: 1; text-align: center; font-size: 14pt; }
table { width: 100%; border-collapse: collapse; }
th, td { border: 1px solid #333; padding: .8mm 1.4mm; text-align: start; vertical-align: middle; }
th { background: #eef1f5; font-weight: 600; }
.amount { text-align: end; font-variant-numeric: tabular-nums; white-space: nowrap; }
tr.sum td { background: #eef1f5; font-weight: 600; }
.signatures { table-layout: fixed; }
.signatures td { height: 18mm; vertical-align: top; }
.signatures td span { display: block; margin-top: 1.4mm; }
.remarks { min-height: 10mm; border: 1px solid #333; padding: 1.6mm 2mm; }
</style>

<!-- Not scoped: these rules reach <body> while the browser prints (the same rules as PaymentPrint). -->
<style>
.tr-print-root { display: none; }
@media print {
  html, body { background: #fff !important; }
  body > *:not(.tr-print-root) { display: none !important; }
  .tr-print-root { display: block; }
  .tr-print-root .tr-print-sheet { width: auto; max-width: none; min-height: 0; margin: 0; padding: 0; border: 0; }
  @page { size: A4; margin: 11mm 12mm; }
}
</style>
