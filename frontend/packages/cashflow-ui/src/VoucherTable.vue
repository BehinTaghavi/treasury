<script setup lang="ts">
/**
 * One treasury voucher (سند حسابداری) as the system proposes it, or as the treasurer confirmed it (owner's report no. 4, item 8; his
 * template table and answers of 15 Nov 2026: "one voucher for each receipt or operation, Treasurer confirms"). A line whose fixed
 * account is not set yet names the account to set in Basic Information → «شابلون اسناد خزانه داری».
 *
 * Owner, 29 Nov 2026: before confirming, the treasurer may change the lines that come from the purpose group («گروه بابت») and add
 * other debit and credit lines, as long as the voucher stays balanced; the treasury's own lines (bank, cash desk, …) stay locked.
 * «ویرایش سند» opens those lines; «تایید سند» then sends them with the confirmation, and the server checks them again.
 */
import { computed, reactive, ref } from 'vue'
import { formatAmount, parseAmount, type Locale } from '@treasury/ui-kit'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'

export interface VoucherLine {
  isDebit: boolean; accountCode: string | null; detailCode: string | null; amountRial: number; description: string
  missing: string | null; foreignAmount: number | null; currency: string | null
  /** From the purpose group: may be changed before the voucher is confirmed (owner, 29 Nov 2026). */
  editable?: boolean
}
/** A line the treasurer writes in place of the purpose-group lines. */
export interface EditedLine { isDebit: boolean; accountCode: string; detailCode: string | null; amountRial: number; description: string }
interface DetailChoice { code: string; name: string; isActive: boolean }
interface LedgerChoice { code: string; name: string; isPostable?: boolean; isActive?: boolean }
export interface Voucher {
  source: string; step: number; operation: string; date: string; lines: VoucherLine[]; totalDebit: number; totalCredit: number; isComplete: boolean
  confirmedBy: string | null; confirmedAt: string | null
}

const props = withDefaults(defineProps<{
  voucher: Voucher; locale?: Locale; accountName?: (code: string) => string | undefined; canConfirm?: boolean; busy?: boolean
  /** The chart of accounts, for the account box of an edited line; without it (and searchDetails) the voucher is not edited here. */
  ledger?: LedgerChoice[]
  searchDetails?: (text: string, keep?: string) => Promise<DetailChoice[]>
}>(), { locale: 'fa', accountName: undefined, canConfirm: false, busy: false, ledger: undefined, searchDetails: undefined })
const emit = defineEmits<{ confirm: [lines: EditedLine[] | null] }>()
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const money = (n: number) => formatAmount(n, props.locale)

/** Names of the template's fixed accounts, as on the Basic Information page. */
const fixedNames: Record<string, [string, string]> = {
  ChequesInCashDesk: ['اسناد نزد صندوق (اسناد دریافتنی)', 'Cheques in the cash desk'],
  ChequesInCollection: ['چک‌های در جریان وصول', 'Cheques in collection'],
  ProtestedCheques: ['اسناد واخواست شده (برگشتی)', 'Protested cheques'],
  ProtestedChequesInLegal: ['اسناد واخواست شده حقوقی شده', 'Protested cheques in legal action'],
  GuaranteeChequesInLegal: ['اسناد تضمینی حقوقی شده به نفع شرکت', 'Guarantee items in legal action'],
  GuaranteeChequesForCompany: ['چک انتظامی به نفع شرکت', 'Guarantee cheques for the company'],
  GuaranteeCounterpart: ['طرف حساب انتظامی', 'Guarantee counterpart'],
  BadDebts: ['مطالبات سوخت شده', 'Bad debts written off'],
  GuaranteeNotesForCompany: ['سفته انتظامی به نفع شرکت', 'Guarantee notes for the company'],
  NotesInCollection: ['سفته‌های در جریان وصول', 'Notes in collection'],
  // Owner's report no. 7: a transfer by cheque between two bank accounts of the company.
  FundsInTransit: ['وجوه در راه', 'Funds in transit'],
  // Owner's answers of 21 Nov 2026: the bank's fee of a transfer (Q77) and a post-dated issued cheque until its due date (Q81).
  BankFees: ['هزینه کارمزد خدمات بانکی', 'Bank service fees'],
  NotesPayable: ['اسناد پرداختنی', 'Notes payable'],
  GuaranteeChequesByCompany: ['چک انتظامی به عهده شرکت', 'Guarantee cheques issued by the company'],
  FxGainLoss: ['سود و زیان تسعیر نرخ ارز', 'Exchange gain or loss'],
  GuaranteeNotesByCompany: ['سفته انتظامی به عهده شرکت', 'Guarantee notes issued by the company'],
}
const missingName = (k: string) => (fixedNames[k] ? (props.locale === 'fa' ? fixedNames[k][0] : fixedNames[k][1]) : k)
const confirmed = computed(() => props.voucher.confirmedBy !== null)
const balanced = computed(() => props.voucher.totalDebit === props.voucher.totalCredit)

// ---- editing the purpose-group lines (owner, 29 Nov 2026) ----
interface Row { isDebit: boolean; accountCode: string; detailCode: string; amount: string; description: string; details: DetailChoice[] }
const editing = ref(false)
const rows = reactive<Row[]>([])
const canEdit = computed(() => props.canConfirm && !confirmed.value && !!props.ledger && !!props.searchDetails && props.voucher.lines.some(l => l.editable))
const locked = computed(() => props.voucher.lines.filter(l => !l.editable))
const accountChoices = computed<Choice[]>(() => (props.ledger ?? []).filter(a => a.isPostable !== false && a.isActive !== false)
  .map(a => ({ value: a.code, label: a.name, hint: a.code })))
const detailChoices = (r: Row): Choice[] => r.details.map(d => ({ value: d.code, label: d.name, hint: d.code, muted: !d.isActive }))
const rowAmount = (r: Row) => parseAmount(r.amount) ?? 0
const editDebit = computed(() => locked.value.filter(l => l.isDebit).reduce((s, l) => s + l.amountRial, 0) + rows.filter(r => r.isDebit).reduce((s, r) => s + rowAmount(r), 0))
const editCredit = computed(() => locked.value.filter(l => !l.isDebit).reduce((s, l) => s + l.amountRial, 0) + rows.filter(r => !r.isDebit).reduce((s, r) => s + rowAmount(r), 0))
const editBalanced = computed(() => editDebit.value === editCredit.value)
const rowsFilled = computed(() => rows.length > 0 && rows.every(r => r.accountCode && rowAmount(r) > 0 && r.description.trim()))

async function startEdit() {
  rows.splice(0, rows.length, ...props.voucher.lines.filter(l => l.editable).map(l => ({
    isDebit: l.isDebit, accountCode: l.accountCode ?? '', detailCode: l.detailCode ?? '', amount: String(l.amountRial), description: l.description, details: [] as DetailChoice[],
  })))
  editing.value = true
  for (const r of rows) r.details = await props.searchDetails!('', r.detailCode || undefined)
}
function addRow(isDebit: boolean) {
  // A new line takes the difference that keeps the voucher balanced, as a start.
  const gap = Math.abs(editDebit.value - editCredit.value)
  rows.push({ isDebit, accountCode: '', detailCode: '', amount: gap ? String(gap) : '', description: rows[0]?.description ?? '', details: [] })
  void searchRow(rows[rows.length - 1]!, '')
}
let timer: ReturnType<typeof setTimeout> | undefined
function onDetailSearch(r: Row, text: string) {
  clearTimeout(timer)
  timer = setTimeout(() => void searchRow(r, text), 250)
}
async function searchRow(r: Row, text: string) { r.details = await props.searchDetails!(text, r.detailCode || undefined) }
function cancelEdit() { editing.value = false; rows.splice(0) }
function confirm() {
  if (!editing.value) return emit('confirm', null)
  emit('confirm', rows.map(r => ({ isDebit: r.isDebit, accountCode: r.accountCode, detailCode: r.detailCode || null, amountRial: rowAmount(r), description: r.description.trim() })))
}

const at = computed(() => (props.voucher.confirmedAt ? new Date(props.voucher.confirmedAt).toLocaleString(props.locale === 'fa' ? 'fa-IR' : 'en-GB') : ''))
</script>

<template>
  <div class="tr-voucher">
    <div class="tr-buttons">
      <strong>{{ t('سند حسابداری', 'Voucher') }}: {{ voucher.operation }}</strong>
      <span class="num muted">{{ voucher.date }}</span>
      <span v-if="confirmed" class="tr-tag current">{{ t(`تایید شده توسط ${voucher.confirmedBy} – ${at}`, `Confirmed by ${voucher.confirmedBy} – ${at}`) }}</span>
      <span v-else class="tr-tag later">{{ t('پیش‌نویس (تایید نشده)', 'Draft (not confirmed)') }}</span>
      <button v-if="canEdit && !editing" type="button" class="tr-secondary" :disabled="busy" @click="startEdit">{{ t('ویرایش سند', 'Edit voucher') }}</button>
      <button v-if="editing" type="button" class="tr-secondary" :disabled="busy" @click="cancelEdit">{{ t('انصراف از ویرایش', 'Cancel editing') }}</button>
      <button v-if="canConfirm && !confirmed" type="button"
              :disabled="busy || (editing ? !editBalanced || !rowsFilled || locked.some(l => !l.accountCode) : !voucher.isComplete)" @click="confirm">
        {{ t('تایید سند', 'Confirm voucher') }}
      </button>
    </div>
    <div v-if="editing" class="tr-edit">
      <p class="muted small">
        {{ t('ردیف‌های گروه بابت را تغییر دهید یا ردیف بدهکار و بستانکار بیفزایید؛ ردیف‌های خزانه (بانک، صندوق و …) تغییر نمی‌کنند و سند باید تراز باشد.',
             'Change the purpose-group lines or add debit and credit lines; the treasury lines (bank, cash desk, …) stay as they are and the voucher must balance.') }}
      </p>
      <div v-for="(r, i) in rows" :key="i" class="tr-edit-row">
        <label>{{ t('طرف', 'Side') }}
          <select v-model="r.isDebit"><option :value="true">{{ t('بدهکار', 'Debit') }}</option><option :value="false">{{ t('بستانکار', 'Credit') }}</option></select>
        </label>
        <label class="req wide">{{ t('معین', 'Account') }}
          <SearchSelect v-model="r.accountCode" :options="accountChoices" required :aria-label="t('معین', 'Account')" :none-text="t('حسابی پیدا نشد', 'No account found')" />
        </label>
        <label class="wide">{{ t('تفصیل', 'Detail') }}
          <SearchSelect v-model="r.detailCode" :options="detailChoices(r)" remote :empty-label="t('— ندارد —', '— none —')" :aria-label="t('تفصیل', 'Detail')"
                        :none-text="t('تفصیلی پیدا نشد', 'No detail account found')" @search="text => onDetailSearch(r, text)" />
        </label>
        <label class="req">{{ t('مبلغ (ریال)', 'Amount (Rial)') }} <AmountInput v-model="r.amount" :decimals="0" /></label>
        <label class="req wide">{{ t('شرح', 'Description') }} <input v-model="r.description" /></label>
        <button type="button" class="tr-secondary" :disabled="rows.length === 1" @click="rows.splice(i, 1)">{{ t('حذف ردیف', 'Remove line') }}</button>
      </div>
      <div class="tr-buttons">
        <button type="button" class="tr-secondary" @click="addRow(true)">{{ t('+ ردیف بدهکار', '+ Debit line') }}</button>
        <button type="button" class="tr-secondary" @click="addRow(false)">{{ t('+ ردیف بستانکار', '+ Credit line') }}</button>
        <span class="num">{{ t('جمع بدهکار', 'Debits') }}: {{ money(editDebit) }}</span>
        <span class="num">{{ t('جمع بستانکار', 'Credits') }}: {{ money(editCredit) }}</span>
        <span v-if="!editBalanced" class="tr-missing">{{ t(`سند موازنه نیست (اختلاف ${money(Math.abs(editDebit - editCredit))})`, `Not balanced (difference ${money(Math.abs(editDebit - editCredit))})`) }}</span>
      </div>
    </div>
    <div class="tr-scroll">
      <table class="tr-table">
        <thead>
          <tr>
            <th>{{ t('معین', 'Account') }}</th><th>{{ t('تفصیل', 'Detail') }}</th><th>{{ t('شرح', 'Description') }}</th>
            <th>{{ t('بدهکار (ریال)', 'Debit (Rial)') }}</th><th>{{ t('بستانکار (ریال)', 'Credit (Rial)') }}</th><th>{{ t('ارزی', 'Currency') }}</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="(l, i) in voucher.lines" :key="i" :class="{ 'tr-replaced': editing && l.editable }">
            <td>
              <template v-if="l.accountCode"><span class="num">{{ l.accountCode }}</span> <span class="muted small">{{ accountName?.(l.accountCode) }}</span></template>
              <span v-else-if="l.missing" class="tr-missing">{{ t(`تعیین نشده: ${missingName(l.missing)}`, `Not set: ${missingName(l.missing)}`) }}</span>
              <span v-else class="tr-missing">{{ t('حساب معین تعیین نشده', 'No account') }}</span>
            </td>
            <td class="num">{{ l.detailCode }}</td>
            <td class="small">{{ l.description }}</td>
            <td class="num">{{ l.isDebit ? money(l.amountRial) : '' }}</td>
            <td class="num">{{ l.isDebit ? '' : money(l.amountRial) }}</td>
            <td class="num small">{{ l.foreignAmount !== null ? `${money(l.foreignAmount)} ${l.currency}` : '' }}</td>
          </tr>
        </tbody>
        <tfoot>
          <tr>
            <td colspan="3"><strong>{{ t('جمع', 'Total') }}</strong></td>
            <td class="num"><strong>{{ money(voucher.totalDebit) }}</strong></td>
            <td class="num"><strong>{{ money(voucher.totalCredit) }}</strong></td>
            <td />
          </tr>
        </tfoot>
      </table>
    </div>
    <p v-if="!voucher.isComplete && !confirmed && !editing" class="tr-msg warning small">
      {{ balanced
        ? t('حساب بعضی ردیف‌ها تعیین نشده است. آن‌ها را در اطلاعات پایه ← «شابلون اسناد خزانه داری» (یا در گروه بابت، صندوق یا حساب بانکی) تعیین کنید؛ سپس سند قابل تایید است.',
            'Some lines have no account. Set them in Basic Information → "Treasury voucher template" (or on the purpose group, cash desk or bank account); then the voucher can be confirmed.')
        : t('جمع بدهکار و بستانکار برابر نیست.', 'Debits and credits differ.') }}
    </p>
  </div>
</template>

<style scoped src="./forms.css"></style>
<style scoped>
.tr-voucher { border: 1px dashed #9fb3c8; border-radius: 8px; padding: .75rem; background: #fbfcfe; margin-top: .75rem; }
.tr-missing { color: #b42318; font-size: .85rem; }
.tr-edit { border-top: 1px dashed #9fb3c8; margin-top: .5rem; padding-top: .5rem; }
.tr-edit-row { display: flex; flex-wrap: wrap; gap: .5rem; align-items: flex-end; padding: .5rem 0; border-bottom: 1px solid #e3e8ef; }
.tr-edit-row label { display: flex; flex-direction: column; gap: .2rem; min-width: 8rem; flex: 1 1 8rem; }
.tr-edit-row label.wide { flex: 2 1 12rem; }
.tr-replaced td { text-decoration: line-through; color: #8a94a6; }
</style>
