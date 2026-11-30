<script setup lang="ts">
/**
 * The printed payment sheet («برگ پرداخت»), one A4 page for each kind: cheques, cash from a cash desk, or promissory notes the company
 * hands over (the reverse of the printed note receipt). The company's logo and name are at the top (owner's answer to QC1). It carries the
 * request it pays, what was paid with the total in figures and words, and the signatures: the receiver, the treasury and the authorised
 * signatories chosen by the sheet's signature rule.
 */
import { computed } from 'vue'
import { amountInWords, formatAmount, toPersianDigits, type Locale } from '@treasury/ui-kit'
import { attachmentNames, checkNames, formNames, maturityNames } from '@treasury/cashflow-ui/notes'
import { chequeKindNames, guaranteeReturnText, noteHandOverText, sheetNames, transferMethodNames, type PaymentSheet } from './payments'

const props = withDefaults(defineProps<{
  sheet: PaymentSheet; locale?: Locale; companyName?: string; companyNationalId?: string; logoUrl?: string | null; departmentName?: string; deskName?: string
  accountTitle?: (id: string | null) => string
}>(), { locale: 'fa', companyName: '', companyNationalId: '', logoUrl: null, departmentName: '', deskName: '', accountTitle: () => '' })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const digits = (s: string | number | null | undefined) => (s == null ? '' : fa.value ? toPersianDigits(String(s)) : String(s))
const money = (n: number) => formatAmount(n, props.locale)
const pick = (m: Record<string, [string, string]>, k: string) => (m[k] ? (fa.value ? m[k][0] : m[k][1]) : k)
const lines = computed(() => props.sheet.instruments ?? [])
const terms = computed(() => props.sheet.noteTerms)
const time = computed(() => new Date(props.sheet.recordedAt).toLocaleTimeString(fa.value ? 'fa-IR' : 'en-GB', { hour: '2-digit', minute: '2-digit' }))
const chequeKind = (k: string, due: string | null, issued: string) =>
  k === 'GuaranteeCheque' ? pick(chequeKindNames, 'Guarantee') : due && due !== issued ? pick(chequeKindNames, 'PostDated') : pick(chequeKindNames, 'Current')
const signers = computed(() => (props.sheet.signers.length ? props.sheet.signers : props.sheet.kind === 'Cash' || props.sheet.kind === 'Transfer' ? [] : [{ id: '', name: '', position: null }]))
const currency = computed(() => (props.sheet.currency === 'IRR' ? t('ریال', 'Rial') : props.sheet.currency))
const checked = (key: string) => lines.value.length > 0 && lines.value.every(n => (n.details?.checks as Record<string, boolean> | null | undefined)?.[key])
</script>

<template>
  <div class="tr-print-sheet" :dir="fa ? 'rtl' : 'ltr'">
    <div class="head">
      <div class="side">
        <img v-if="logoUrl" :src="logoUrl" alt="" class="logo" />
        <strong>{{ companyName || t('نام شرکت: ..............................', 'Company: ..............................') }}</strong>
        <span>{{ t('واحد خزانه‌داری', 'Treasury') }}</span>
      </div>
      <strong class="title">{{ pick(sheetNames, sheet.kind) }}</strong>
      <div class="side end">
        <span>{{ t('شماره برگ پرداخت:', 'Sheet no.:') }} <strong>{{ digits(sheet.number) }}</strong></span>
        <span>{{ t('تاریخ پرداخت:', 'Date:') }} <strong>{{ digits(sheet.date) }}</strong></span>
        <span>{{ t('ساعت:', 'Time:') }} {{ time }}</span>
      </div>
    </div>

    <table>
      <tbody>
        <tr><th>{{ t('شماره و تاریخ درخواست وجه', 'Request no. and date') }}</th><td>{{ digits(sheet.requestNumber) }} – {{ digits(sheet.requestDate) }}</td>
          <th>{{ t('درخواست کننده / واحد', 'Requester / department') }}</th><td>{{ sheet.requesterName }}<template v-if="departmentName"> – {{ departmentName }}</template></td></tr>
        <tr><th>{{ t('ذینفع', 'Beneficiary') }}</th><td>{{ sheet.beneficiaryName }} ({{ digits(sheet.beneficiaryDetailCode) }})</td>
          <th>{{ t('گروه بابت', 'Purpose group') }}</th><td>{{ sheet.purposeGroupName }}</td></tr>
        <tr><th>{{ t('بابت', 'Purpose') }}</th><td>{{ sheet.purpose }}</td>
          <th>{{ t('عطف ۱ / عطف ۲', 'References') }}</th><td>{{ digits(sheet.reference1) }}<template v-if="sheet.reference2"> / {{ digits(sheet.reference2) }}</template></td></tr>
      </tbody>
    </table>

    <template v-if="sheet.kind === 'Cash'">
      <h4>{{ t('پرداخت نقدی', 'Cash paid') }}</h4>
      <table>
        <tbody>
          <tr><th>{{ t('پرداخت نقدی از محل (صندوق)', 'Paid from (cash desk)') }}</th><td>{{ deskName }}</td>
            <th>{{ t('مبلغ', 'Amount') }}</th><td class="amount">{{ money(sheet.total) }} {{ currency }}</td></tr>
          <tr><td colspan="4">{{ t('مبلغ به حروف:', 'In words:') }} <strong>{{ amountInWords(sheet.total) }} {{ currency }}</strong></td></tr>
        </tbody>
      </table>
    </template>

    <template v-else-if="sheet.kind === 'Transfer'">
      <h4>{{ sheet.transferMethod === 'CardToCard' ? t('کارت به کارت', 'Card to card') : t('نقل و انتقال وجه', 'Bank transfer') }}</h4>
      <table>
        <tbody>
          <tr><th>{{ t('پرداخت از حساب بانکی', 'Paid from (bank account)') }}</th><td>{{ accountTitle(sheet.bankAccountId ?? null) }}</td>
            <th>{{ t('روش انتقال', 'Method') }}</th><td>{{ pick(transferMethodNames, sheet.transferMethod ?? '') }}</td></tr>
          <tr><th>{{ sheet.transferMethod === 'CardToCard' ? t('به کارت', 'To card') : t('به شبا / حساب', 'To Sheba / account') }}</th><td dir="ltr">{{ sheet.destinationAccount }}</td>
            <th>{{ t('کد پیگیری بانک', 'Tracking no.') }}</th><td dir="ltr">{{ sheet.trackingNumber }}</td></tr>
          <tr v-if="sheet.sourceCardNumber"><th>{{ t('از کارت شرکت', "From the company's card") }}</th><td dir="ltr" colspan="3">{{ sheet.sourceCardNumber }}</td></tr>
          <tr><th>{{ t('مبلغ', 'Amount') }}</th><td class="amount" colspan="3">{{ money(sheet.total) }} {{ currency }}</td></tr>
          <tr><td colspan="4">{{ t('مبلغ به حروف:', 'In words:') }} <strong>{{ amountInWords(sheet.total) }} {{ currency }}</strong></td></tr>
        </tbody>
      </table>
    </template>

    <template v-else-if="sheet.kind === 'Cheques'">
      <h4>{{ t('چک‌های صادره', 'Cheques issued') }}</h4>
      <table>
        <thead>
          <tr><th class="narrow">{{ t('ردیف', 'No.') }}</th><th>{{ t('حساب بانکی', 'Bank account') }}</th><th>{{ t('شماره چک', 'Cheque no.') }}</th>
            <th>{{ t('نوع چک', 'Kind') }}</th><th>{{ t('سررسید', 'Due') }}</th><th>{{ t('مبلغ', 'Amount') }}</th></tr>
        </thead>
        <tbody>
          <tr v-for="(c, i) in lines" :key="c.id">
            <td>{{ digits(i + 1) }}</td><td>{{ accountTitle(c.bankAccountId) }}</td><td>{{ digits(c.number) }}</td>
            <td>{{ chequeKind(c.kind, c.dueDate, c.issueDate) }}</td><td>{{ digits(c.dueDate) }}</td><td class="amount">{{ money(c.amount) }}</td>
          </tr>
          <tr class="sum"><td colspan="5">{{ t('جمع', 'Total') }} ({{ digits(lines.length) }} {{ t('فقره', 'cheques') }})</td><td class="amount">{{ money(sheet.total) }}</td></tr>
          <tr><td colspan="6">{{ t('جمع به حروف:', 'In words:') }} <strong>{{ amountInWords(sheet.total) }} {{ currency }}</strong></td></tr>
        </tbody>
      </table>
    </template>

    <template v-else>
      <h4>{{ t('مشخصات اشخاص', 'Persons') }}</h4>
      <table>
        <thead><tr><th>{{ t('عنوان', 'Role') }}</th><th>{{ t('نام شخص / شرکت', 'Name') }}</th><th>{{ t('حساب تفصیلی', 'Detail account') }}</th>
          <th>{{ t('کد ملی / شناسه ملی', 'National code / ID') }}</th><th>{{ t('شماره تماس', 'Phone') }}</th></tr></thead>
        <tbody>
          <tr><td>{{ t('صادرکننده و متعهد سفته', 'Issuer and obligor') }}</td><td>{{ companyName || t('شرکت', 'The company') }}</td><td /><td>{{ digits(companyNationalId) }}</td><td /></tr>
          <tr><td>{{ t('ذینفع سفته', 'Beneficiary') }}</td><td>{{ sheet.beneficiaryName }}</td><td>{{ digits(sheet.beneficiaryDetailCode) }}</td><td /><td /></tr>
          <tr><td>{{ t('تحویل‌گیرنده', 'Received by') }}</td><td>{{ terms?.receivedBy }}</td><td /><td>{{ digits(terms?.receiverNationalCode) }}</td><td>{{ digits(terms?.receiverPhone) }}</td></tr>
          <tr><td>{{ t('تحویل‌دهنده', 'Handed over by') }}</td><td>{{ t('خزانه‌داری', 'Treasury') }} – {{ sheet.recordedBy }}</td><td /><td /><td /></tr>
        </tbody>
      </table>
      <h4>{{ t('مشخصات سفته‌های صادره', 'Notes issued') }}</h4>
      <div v-if="terms" class="ticks">
        <span>{{ t('نوع سند:', 'Document:') }}</span>
        <span v-for="k in Object.keys(formNames)" :key="k" class="tick"><i :class="{ on: terms.form === k }" />{{ pick(formNames, k) }}</span>
        <span class="gap">{{ t('نوع سررسید:', 'Due:') }}</span>
        <span v-for="k in Object.keys(maturityNames)" :key="k" class="tick"><i :class="{ on: terms.maturity === k }" />{{ pick(maturityNames, k) }}</span>
      </div>
      <table>
        <thead><tr><th class="narrow">{{ t('ردیف', 'No.') }}</th><th>{{ t('شماره / شناسه سفته', 'Note number') }}</th><th>{{ t('تاریخ صدور', 'Issue date') }}</th>
          <th>{{ t('تاریخ سررسید', 'Due date') }}</th><th>{{ t('مبلغ تعهد (ریال)', 'Amount (Rial)') }}</th></tr></thead>
        <tbody>
          <tr v-for="(n, i) in lines" :key="n.id">
            <td>{{ digits(i + 1) }}</td><td>{{ digits(n.number) }}</td><td>{{ digits(n.issueDate) }}</td>
            <td>{{ n.dueDate ? digits(n.dueDate) : t('عندالمطالبه', 'On demand') }}</td><td class="amount">{{ money(n.amount) }}</td>
          </tr>
          <tr class="sum"><td colspan="4">{{ t('جمع مبلغ تعهد به عدد', 'Total in figures') }} ({{ digits(lines.length) }} {{ t('فقره', 'notes') }})</td><td class="amount">{{ money(sheet.total) }}</td></tr>
          <tr><td colspan="5">{{ t('جمع مبلغ تعهد به حروف:', 'Total in words:') }} <strong>{{ amountInWords(sheet.total) }} {{ t('ریال', 'Rial') }}</strong></td></tr>
        </tbody>
      </table>
      <table v-if="terms">
        <tbody>
          <tr><th>{{ t('موضوع تعهد (سفتهٔ تضمینی)', 'What the guarantee secures') }}</th><td>{{ terms.commitmentSubject }}</td>
            <th>{{ t('شرایط استرداد سفته به شرکت', 'Terms of return') }}</th><td>{{ terms.returnTerms }}</td></tr>
          <tr><th>{{ t('پیوست‌ها', 'Attachments') }}</th>
            <td colspan="3"><span v-for="[k, f, e] in attachmentNames" :key="k" class="tick"><i :class="{ on: terms.attachments[k] }" />{{ t(f, e) }}</span></td></tr>
        </tbody>
      </table>
      <div class="ticks">
        <strong>{{ t('کنترل مشخصات روی هر سفته (مادهٔ ۳۰۸ قانون تجارت):', 'Checked on each note (art. 308):') }}</strong>
        <span v-for="[k, f, e] in checkNames" :key="k" class="tick"><i :class="{ on: checked(k) }" />{{ t(f, e) }}</span>
      </div>
      <p class="confirm">{{ t(noteHandOverText[0], noteHandOverText[1]) }}<template v-if="sheet.requestMethod === 'GuaranteeNote'"> {{ t(guaranteeReturnText[0], guaranteeReturnText[1]) }}</template></p>
    </template>

    <template v-if="sheet.collective?.length">
      <h4>{{ t('پرداخت‌های جمعی به ذینفعان اصلی', 'Collective payments to the main beneficiaries') }}</h4>
      <table>
        <thead><tr><th>{{ t('ذینفع اصلی', 'Main beneficiary') }}</th><th>{{ t('تفصیل', 'Detail') }}</th><th>{{ t('گروه بابت', 'Group') }}</th><th>{{ t('بابت', 'Purpose') }}</th>
          <th>{{ t('مبلغ', 'Amount') }}</th></tr></thead>
        <tbody><tr v-for="(c, i) in sheet.collective" :key="i"><td>{{ c.name }}</td><td>{{ digits(c.detailCode) }}</td><td>{{ c.purposeGroupName }}</td><td>{{ c.purpose }}</td>
          <td class="amount">{{ money(c.amount) }}</td></tr></tbody>
      </table>
    </template>
    <template v-if="sheet.adjustments?.length">
      <h4>{{ t('کسورات و اضافات', 'Deductions and additions') }}</h4>
      <table>
        <thead><tr><th>{{ t('شرح', 'Description') }}</th><th>{{ t('حساب', 'Account') }}</th><th>{{ t('تفصیل', 'Detail') }}</th><th>{{ t('بدهکار', 'Debit') }}</th><th>{{ t('بستانکار', 'Credit') }}</th></tr></thead>
        <tbody><tr v-for="(a, i) in sheet.adjustments" :key="i"><td>{{ a.description }}</td><td>{{ digits(a.accountCode) }}</td><td>{{ digits(a.detailCode) }}</td>
          <td class="amount">{{ a.isDebit ? money(a.amount) : '' }}</td><td class="amount">{{ a.isDebit ? '' : money(a.amount) }}</td></tr></tbody>
      </table>
    </template>

    <table class="signatures">
      <thead>
        <tr>
          <th>{{ sheet.kind === 'Cash' ? t('دریافت‌کنندهٔ وجه', 'Received by') : t('تحویل‌گیرنده', 'Received by') }}</th>
          <th>{{ t('پرداخت‌کننده (خزانه)', 'Paid by (treasury)') }}</th>
          <th v-for="s in signers" :key="s.id">{{ t('امضاکنندهٔ مجاز', 'Authorised signatory') }}<template v-if="s.position"> – {{ s.position }}</template></th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><span>{{ t('نام:', 'Name:') }} {{ terms?.receivedBy }}</span><span>{{ t('امضا:', 'Signature:') }}</span><span>{{ t('تاریخ:', 'Date:') }}</span></td>
          <td><span>{{ t('نام:', 'Name:') }} {{ sheet.recordedBy }}</span><span>{{ t('امضا:', 'Signature:') }}</span><span>{{ t('تاریخ:', 'Date:') }}</span></td>
          <td v-for="s in signers" :key="s.id"><span>{{ t('نام:', 'Name:') }} {{ s.name }}</span><span>{{ t('امضا:', 'Signature:') }}</span><span>{{ t('تاریخ:', 'Date:') }}</span></td>
        </tr>
      </tbody>
    </table>
    <div class="remarks">{{ t('توضیحات:', 'Remarks:') }} {{ sheet.note }}</div>
  </div>
</template>

<style scoped>
.tr-print-sheet { box-sizing: border-box; width: 210mm; max-width: 100%; min-height: 297mm; margin: 1rem auto; padding: 11mm 12mm; background: #fff; color: #111;
  border: 1px solid #cbd2d9; font-family: Vazirmatn, Tahoma, sans-serif; font-size: 9.5pt; line-height: 1.4; display: flex; flex-direction: column; gap: 2.2mm; }
.head { display: flex; align-items: flex-end; justify-content: space-between; gap: 4mm; padding-bottom: 2mm; border-bottom: 2px solid #111; }
.side { display: flex; flex-direction: column; gap: .5mm; flex: 1; }
.side.end { align-items: flex-end; }
.logo { max-height: 14mm; max-width: 40mm; object-fit: contain; align-self: flex-start; }
.title { flex: 1; text-align: center; font-size: 15pt; }
h4 { margin: 0; font-size: 9.5pt; }
table { width: 100%; border-collapse: collapse; }
th, td { border: 1px solid #333; padding: .8mm 1.6mm; text-align: start; vertical-align: middle; }
th { background: #eef1f5; font-weight: 600; }
tbody th { width: 22%; }
th.narrow { width: 8%; }
.amount { text-align: end; font-variant-numeric: tabular-nums; }
tr.sum td { background: #eef1f5; font-weight: 600; }
.ticks { display: flex; flex-wrap: wrap; gap: 1mm 3.5mm; align-items: center; }
.ticks .gap { margin-inline-start: 6mm; }
.tick { display: inline-flex; align-items: center; gap: 1.3mm; margin-inline-end: 2.5mm; white-space: nowrap; }
.tick i { display: inline-block; width: 2.9mm; height: 2.9mm; border: 1px solid #111; }
.tick i.on { background: #111; }
.confirm { margin: 0; padding: 1.6mm 2mm; border: 1px solid #333; }
.signatures { table-layout: fixed; }
.signatures td { height: 20mm; vertical-align: top; }
.signatures td span { display: block; margin-top: 1.4mm; }
.remarks { flex: 1; min-height: 12mm; border: 1px solid #333; padding: 1.6mm 2mm; }
</style>
