<script setup lang="ts">
/**
 * «شابلون اسناد خزانه داری» (owner's report no. 4, item 8; his template table, docs/domain/posting-rules.md): the company's accounts
 * for the fixed lines of treasury vouchers. The other lines take their account from the purpose group (گروه بابت), the cash desk or
 * the bank account. «چک‌های در جریان وصول» is one account for all banks, with the bank account's تفصیل (owner, 15 Nov 2026).
 * Saved by cashflow-svc, which checks each account against the chart again (active, takes entries).
 * Owner, 30 Nov 2026: «حساب جدید» adds a row with its own title (شرح, not repeated) and an account (the same account may be on other
 * rows); «ویرایش» and «حذف» work only while the account has no turnover (it is on no confirmed treasury voucher). «حذف» of a fixed row
 * leaves it «تعیین نشده».
 */
import { computed, onMounted, reactive, ref } from 'vue'
import { createApi, translate, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'

/** A fixed account, or a row the company added (account «Row», with its id and title); hasTurnover: on a confirmed voucher. */
interface Row { account: string; code: string | null; id?: string | null; title?: string | null; hasTurnover?: boolean }
interface LedgerAccount { code: string; name: string; isPostable: boolean; isActive: boolean }

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined }>(), { apiBase: '', locale: 'fa', token: undefined })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')

const names: Record<string, { title: [string, string]; use: [string, string] }> = {
  ChequesInCashDesk: {
    title: ['اسناد نزد صندوق (اسناد دریافتنی)', 'Cheques in the cash desk (notes receivable)'],
    use: ['بدهکار هنگام دریافت چک، بستانکار هنگام واگذاری به بانک؛ تفصیل: پرداخت کننده', 'Debited when a cheque is received, credited when it goes to the bank; detail: the payer'],
  },
  ChequesInCollection: {
    title: ['چک‌های در جریان وصول', 'Cheques in collection'],
    use: ['یک حساب برای همهٔ بانک‌ها؛ تفصیل: تفصیل حساب بانکی', 'One account for all banks; detail: the bank account\'s detail'],
  },
  ProtestedCheques: {
    title: ['اسناد واخواست شده (چک برگشتی)', 'Protested (bounced) cheques'],
    use: ['بدهکار هنگام برگشت چک از بانک؛ تفصیل: پرداخت کننده', 'Debited when the bank returns a cheque; detail: the payer'],
  },
  // Owner's answer of 18 Nov 2026: the voucher of the legal action («اقدام حقوقی»).
  ProtestedChequesInLegal: {
    title: ['اسناد واخواست شده حقوقی شده', 'Protested cheques in legal action'],
    use: ['بدهکار هنگام اقدام حقوقی، در مقابل بستانکار «اسناد واخواست شده» (یا «اسناد نزد صندوق» برای چکی که هنوز نزد صندوق است)؛ تفصیل: پرداخت کننده',
      'Debited at the legal action, against a credit of «Protested cheques» (or «Cheques in the cash desk» for a cheque still there); detail: the payer'],
  },
  // Owner's answer of 18 Nov 2026 (Q42): the legal action on guarantee cheques and notes.
  GuaranteeChequesInLegal: {
    title: ['اسناد تضمینی حقوقی شده به نفع شرکت', 'Guarantee items in legal action'],
    use: ['بدهکار هنگام اقدام حقوقی چک یا سفتهٔ تضمینی، در مقابل بستانکار «چک انتظامی به نفع شرکت»؛ تفصیل: پرداخت کننده',
      'Debited at the legal action on a guarantee cheque or note, against a credit of «Guarantee cheques for the company»; detail: the payer'],
  },
  GuaranteeChequesForCompany: {
    title: ['چک انتظامی به نفع شرکت', 'Guarantee cheques for the company'],
    use: ['بدهکار هنگام دریافت چک تضمینی', 'Debited when a guarantee cheque is received'],
  },
  GuaranteeCounterpart: {
    title: ['طرف حساب انتظامی', 'Guarantee counterpart'],
    use: ['بستانکار هنگام دریافت چک تضمینی', 'Credited when a guarantee cheque is received'],
  },
  BadDebts: {
    title: ['مطالبات سوخت شده', 'Bad debts written off'],
    use: ['بدهکار هنگام ابطال چک دریافتی (به دستور مدیریت یا پیش از تعویض)، بستانکار هنگام دریافت چک تعویضی؛ تفصیل: پرداخت کننده',
      "Debited when a received cheque is cancelled (by management's order, or before it is replaced), credited when its replacement is received; detail: the payer"],
  },
  GuaranteeNotesForCompany: {
    title: ['سفته انتظامی به نفع شرکت', 'Guarantee notes for the company'],
    use: ['بدهکار هنگام دریافت سفتهٔ تضمینی یا امانی؛ بستانکار آن «طرف حساب انتظامی» است', 'Debited when a guarantee or trust note is received; credited to the guarantee counterpart'],
  },
  // Owner's report no. 7 (20 Nov 2026): a transfer between two bank accounts of the company by Sayad cheque.
  FundsInTransit: {
    title: ['وجوه در راه', 'Funds in transit'],
    use: ['نقل و انتقال با چک بین حساب‌های شرکت: بدهکار هنگام صدور چک، بستانکار هنگام دریافت آن', "A transfer by cheque between the company's own accounts: debited when the cheque is issued, credited when it is received"],
  },
  // Owner's answers of 21 Nov 2026: the bank's fee of a transfer (Q77) and a post-dated issued cheque until its due date (Q81).
  BankFees: {
    title: ['هزینه کارمزد خدمات بانکی', 'Bank service fees'],
    use: ['حساب عمومی هزینه‌های مالی (معین یا معین در معین): بدهکار هنگام ثبت کارمزد نقل و انتقال؛ بستانکار آن بانک انتقال دهنده است. اگر این حساب تفصیل‌دار باشد (مثلاً مرکز هزینهٔ امور مالی)، تفصیل آن هنگام ثبت کارمزد پرسیده می‌شود',
      'One general account of the financial expenses: debited with the fee of a transfer; credited to the source bank'],
  },
  NotesInCollection: {
    title: ['سفته‌های در جریان وصول', 'Notes in collection'],
    use: ['بدهکار هنگام واگذاری سفته به بانک، بستانکار هنگام وصول، واخواست یا عودت؛ تفصیل: تفصیل حساب بانکی', "Debited when a note goes to the bank, credited when collected, protested or returned; detail: the bank account's detail"],
  },
  // Payments (29 Nov 2026), owner's table «پرداخت چک مدت دار»، «پرداخت سفته عادی»، «پرداخت چک / سفته انتظامی».
  // Two uses (21 and 29 Nov 2026): a post-dated cheque until its due date, and the payment by a post-dated cheque or an ordinary note.
  NotesPayable: {
    title: ['اسناد پرداختنی', 'Notes payable'],
    use: ['چک مدت‌دار صادره تا سررسید: بستانکار هنگام صدور چک، بدهکار هنگام ثبت سررسید (بستانکار: بانک)؛ تفصیل: تفصیل حساب بانکی صادرکننده. همچنین بستانکار هنگام پرداخت با چک مدت‌دار یا سفتهٔ عادی، در مقابل بدهکار گروه بابت؛ تفصیل: ذینفع',
      "A post-dated issued cheque until its due date: credited when the cheque is issued, debited when its maturity is recorded (credit: the bank); detail: the issuing bank account's detail. Also credited when paying with a post-dated cheque or an ordinary note, against the purpose group; detail: the beneficiary"],
  },
  GuaranteeChequesByCompany: {
    title: ['چک انتظامی به عهده شرکت', 'Guarantee cheques issued by the company'],
    use: ['بستانکار هنگام صدور چک تضمینی، در مقابل بدهکار «طرف حساب انتظامی»؛ تفصیل: ذینفع', 'Credited when a guarantee cheque is issued, against the guarantee counterpart; detail: the beneficiary'],
  },
  // Owner, 1 Dec 2026 (answers to QV4–QV6): the exchange result of foreign-currency payments, without تفصیل.
  FxGainLoss: {
    title: ['سود و زیان تسعیر نرخ ارز', 'Exchange gain or loss'],
    use: ['پرداخت ارزی بانک یا صندوق: ارز با نرخ میانگین موزون حساب خارج می‌شود و تفاوت آن با نرخ روز به این حساب می‌رود؛ زیان بدهکار، سود بستانکار. بدون تفصیل',
      "A foreign-currency payment of a bank account or cash desk: the currency leaves at the account's weighted average and the difference from the day rate goes here; a loss is debited, a gain credited. No detail account"],
  },
  GuaranteeNotesByCompany: {
    title: ['سفته انتظامی به عهده شرکت', 'Guarantee notes issued by the company'],
    use: ['بستانکار هنگام صدور سفتهٔ تضمینی، در مقابل بدهکار «طرف حساب انتظامی»؛ تفصیل: ذینفع', 'Credited when a guarantee note is issued, against the guarantee counterpart; detail: the beneficiary'],
  },
}

const rows = ref<Row[]>([])
const ledger = ref<LedgerAccount[]>([])
const edit = reactive<Record<string, string>>({})
const busy = ref(false)
const message = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)
const choices = computed<Choice[]>(() => ledger.value.filter(a => a.isPostable && a.isActive).map(a => ({ value: a.code, label: a.name, hint: a.code })))
const ledgerName = (code: string | null) => ledger.value.find(a => a.code === code)?.name ?? ''
const key = (row: Row) => row.id ?? row.account
const title = (row: Row) => row.title ?? (names[row.account] ? (fa.value ? names[row.account]!.title[0] : names[row.account]!.title[1]) : row.account)
const use = (row: Row) => row.id
  ? t('ردیفی که شرکت اضافه کرده است؛ تا قاعدهٔ آن تعیین نشده، در سندهای خودکار به کار نمی‌رود.', 'A row the company added; not used by automatic vouchers until its rule is set.')
  : names[row.account] ? (fa.value ? names[row.account]!.use[0] : names[row.account]!.use[1]) : ''
const fixedRows = computed(() => rows.value.filter(r => !r.id))
const addedRows = computed(() => rows.value.filter(r => r.id))
/** «حساب جدید» and «ویرایش» of an added row (owner, 30 Nov 2026). */
const rowForm = reactive({ open: false, id: '', title: '', code: '' })
const lockedText = t('این حساب گردش دارد (در سند خزانهٔ تایید شده آمده است)؛ ویرایش و حذف آن ممکن نیست.', 'This account has turnover (on a confirmed voucher); it cannot be edited or removed.')

function fail(code: string) { message.value = { kind: 'error', text: translate(code, props.locale) } }

async function load() {
  const [r, l] = await Promise.all([
    api.get<Row[]>('/api/cashflow/voucher-template'),
    api.get<LedgerAccount[]>('/api/reference/ledger/accounts?postableOnly=true'),
  ])
  if (r.ok) {
    rows.value = r.value
    for (const x of r.value) edit[key(x)] = x.code ?? ''
  } else fail(r.code)
  if (l.ok) ledger.value = l.value
}

async function run(call: () => Promise<{ ok: boolean; code?: string }>, done: string) {
  if (busy.value) return
  busy.value = true
  const r = await call()
  busy.value = false
  if (!r.ok) return fail((r as { code: string }).code)
  message.value = { kind: 'ok', text: done }
  rowForm.open = false
  await load()
}

/** A fixed row: set its account («ثبت»), or with none, «حذف» (it becomes «تعیین نشده»). */
const save = (row: Row) => run(() => api.put<string>(`/api/cashflow/voucher-template/${row.account}`, { code: edit[row.account] || null }),
  t(`«${title(row)}» ثبت شد.`, `"${title(row)}" saved.`))
function clearFixed(row: Row) {
  if (!window.confirm(t(`حساب «${title(row)}» از شابلون برداشته شود؟`, `Remove the account of "${title(row)}"?`))) return
  edit[row.account] = ''
  void run(() => api.put<string>(`/api/cashflow/voucher-template/${row.account}`, { code: null }), t(`حساب «${title(row)}» برداشته شد.`, `The account of "${title(row)}" was removed.`))
}

function openRow(row: Row | null) {
  Object.assign(rowForm, { open: true, id: row?.id ?? '', title: row?.title ?? '', code: row?.code ?? '' })
  message.value = null
}
function saveRow() {
  const body = { title: rowForm.title, code: rowForm.code || null }
  const name = rowForm.title.trim()
  void run(() => (rowForm.id ? api.put<string>(`/api/cashflow/voucher-template/rows/${rowForm.id}`, body) : api.post<string>('/api/cashflow/voucher-template/rows', body)),
    t(`«${name}» ثبت شد.`, `"${name}" saved.`))
}
function removeRow(row: Row) {
  if (!window.confirm(t(`ردیف «${title(row)}» حذف شود؟`, `Delete the row "${title(row)}"?`))) return
  void run(() => api.post<string>(`/api/cashflow/voucher-template/rows/${row.id}/delete`, {}), t(`«${title(row)}» حذف شد.`, `"${title(row)}" deleted.`))
}

onMounted(load)
</script>

<template>
  <div>
    <h3>{{ t('شابلون اسناد خزانه داری', 'Treasury voucher template') }}</h3>
    <p class="muted">{{ t('حساب‌های ثابت اسناد دریافت، مراحل چک و نقل و انتقال بانکی. سایر ردیف‌های سند، حساب خود را از گروه بابت، صندوق یا حساب بانکی می‌گیرند. سندهای تایید شده با تغییر این حساب‌ها عوض نمی‌شوند. ویرایش و حذف فقط وقتی ممکن است که حساب گردش نداشته باشد (در هیچ سند تایید شده‌ای نیامده باشد).',
      'The fixed accounts of receipt, cheque-step and bank-transfer vouchers. The other lines take their account from the purpose group, cash desk or bank account. Confirmed vouchers do not change when these accounts change. An account is edited or removed only while it has no turnover (it is on no confirmed voucher).') }}</p>
    <button type="button" class="tr-new" :disabled="busy" @click="openRow(null)">{{ t('حساب جدید', 'New account') }}</button>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

    <form v-if="rowForm.open" class="tr-row-form" @submit.prevent="saveRow" @keydown.esc="rowForm.open = false">
      <strong>{{ rowForm.id ? t('ویرایش ردیف شابلون', 'Edit template row') : t('حساب جدید شابلون', 'New template account') }}</strong>
      <label><span>{{ t('شرح حساب', 'Title') }} <span class="star">*</span></span><input v-model="rowForm.title" maxlength="150" autocomplete="off" /></label>
      <label><span>{{ t('حساب معین', 'Ledger account') }} <span class="star">*</span></span>
        <SearchSelect v-model="rowForm.code" :options="choices" required :aria-label="t('حساب معین', 'Ledger account')"
                      :none-text="t('حساب معین پیدا نشد (کدینگ حساب‌ها را وارد کنید)', 'No account found (import the chart of accounts)')" />
      </label>
      <small class="muted">{{ t('یک حساب می‌تواند در چند ردیف باشد، حتی اگر گردش داشته باشد؛ شرح تکراری پذیرفته نمی‌شود.', 'An account may be on several rows, even with turnover; a title may not be repeated.') }}</small>
      <div class="tr-buttons">
        <button type="submit" :disabled="busy">{{ t('ثبت', 'Save') }}</button>
        <button type="button" class="tr-link" @click="rowForm.open = false">{{ t('انصراف', 'Cancel') }}</button>
      </div>
    </form>

    <div class="tr-scroll">
      <table class="tr-table">
        <thead>
          <tr><th>{{ t('حساب', 'Account') }}</th><th>{{ t('کاربرد', 'Used for') }}</th><th style="width: 22rem">{{ t('حساب معین', 'Ledger account') }}</th><th /></tr>
        </thead>
        <tbody>
          <tr v-for="row in fixedRows" :key="key(row)">
            <td><strong>{{ title(row) }}</strong>
              <div v-if="row.code" class="muted small">{{ row.code }} – {{ ledgerName(row.code) }}</div>
              <div v-else class="tr-missing small">{{ t('تعیین نشده', 'Not set') }}</div>
              <span v-if="row.hasTurnover" class="tr-tag" :title="lockedText">{{ t('گردش دارد', 'has turnover') }}</span>
            </td>
            <td class="small">{{ use(row) }}</td>
            <td>
              <SearchSelect v-model="edit[row.account]" :options="choices" :disabled="row.hasTurnover" :empty-label="t('— تعیین نشده —', '— not set —')" :aria-label="title(row)"
                            :none-text="t('حساب معین پیدا نشد (کدینگ حساب‌ها را وارد کنید)', 'No account found (import the chart of accounts)')" />
            </td>
            <td class="tr-actions">
              <button type="button" :disabled="busy || row.hasTurnover || (edit[row.account] ?? '') === (row.code ?? '')" :title="row.hasTurnover ? lockedText : ''" @click="save(row)">{{ t('ثبت', 'Save') }}</button>
              <button v-if="row.code" type="button" class="tr-link danger" :disabled="busy || row.hasTurnover" :title="row.hasTurnover ? lockedText : ''" @click="clearFixed(row)">{{ t('حذف', 'Remove') }}</button>
            </td>
          </tr>
          <tr v-if="addedRows.length"><th colspan="4" class="tr-group">{{ t('حساب‌هایی که شرکت اضافه کرده است', 'Accounts the company added') }}</th></tr>
          <tr v-for="row in addedRows" :key="key(row)">
            <td><strong>{{ title(row) }}</strong>
              <span v-if="row.hasTurnover" class="tr-tag" :title="lockedText">{{ t('گردش دارد', 'has turnover') }}</span>
            </td>
            <td class="small">{{ use(row) }}</td>
            <td><span dir="ltr">{{ row.code }}</span> <span class="muted small">{{ ledgerName(row.code) }}</span></td>
            <td class="tr-actions">
              <button type="button" class="tr-link" :disabled="busy || row.hasTurnover" :title="row.hasTurnover ? lockedText : ''" @click="openRow(row)">{{ t('ویرایش', 'Edit') }}</button>
              <button type="button" class="tr-link danger" :disabled="busy || row.hasTurnover" :title="row.hasTurnover ? lockedText : ''" @click="removeRow(row)">{{ t('حذف', 'Delete') }}</button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  </div>
</template>

<style scoped>
h3 { margin: 0 0 .5rem; }
.muted { color: #7b8794; }
.small { font-size: .8rem; }
.tr-missing { color: #b42318; }
.tr-msg { padding: .5rem .75rem; border-radius: 6px; margin: .5rem 0; }
.tr-msg.error { background: #fdecea; color: #8a1c1c; }
.tr-msg.ok { background: #e6f4ea; color: #1e5631; }
.tr-table { width: 100%; border-collapse: collapse; margin-top: .75rem; }
.tr-table th, .tr-table td { padding: .45rem .5rem; border-bottom: 1px solid #e4e7eb; text-align: start; vertical-align: middle; }
button { padding: .45rem .9rem; border-radius: 6px; border: 1px solid #1d4ed8; background: #2563eb; color: #fff; font: inherit; cursor: pointer; }
button:disabled { opacity: .5; cursor: default; }
.tr-link { background: transparent; color: #1d4ed8; border-color: transparent; padding: .3rem .5rem; }
.tr-link.danger { color: #b42318; }
.tr-actions { white-space: nowrap; }
.tr-tag { display: inline-block; margin-top: .2rem; padding: 0 .4rem; border-radius: 4px; background: #fdf2e6; color: #8a4b0c; font-size: .75rem; }
.tr-group { background: #f5f7fa; font-size: .85rem; }
.tr-scroll { overflow-x: auto; }
.tr-scroll table { min-width: 40rem; }
.star { color: #d64545; font-weight: 700; }
.tr-row-form { display: grid; grid-template-columns: repeat(auto-fill, minmax(14rem, 1fr)); gap: .6rem; align-items: end; margin: .75rem 0; padding: .75rem; border: 1px solid #d9e2ec; border-radius: 8px; background: #f8fafc; }
.tr-row-form > strong, .tr-row-form > small, .tr-row-form > .tr-buttons { grid-column: 1 / -1; }
.tr-row-form label { display: flex; flex-direction: column; gap: .25rem; font-size: .85rem; }
.tr-row-form input { padding: .45rem .5rem; border: 1px solid #cbd2d9; border-radius: 6px; font: inherit; }
.tr-buttons { display: flex; gap: .5rem; }
.tr-new { margin-bottom: .25rem; }
</style>
