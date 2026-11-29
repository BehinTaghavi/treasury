<script setup lang="ts">
/**
 * The receipts list at the bottom of every receipt screen (owner, 18 Nov 2026): on whichever form or cheque step the user is, it shows
 * the receipts of the fiscal year in use, newest first, with the latest status of each, in a scrolling box in the free space under the
 * form; and prints them. Owner's report of 28 Nov 2026, item 2: it is open without pressing a button, like the list under the
 * accounting system's voucher form, shows all the company's receipts (one kind can be chosen) and keeps itself up to date ("آن لاین"):
 * it reads them again after every save on the screen and every minute.
 */
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { chequeStateName, createApi, dueMark, formatAmount, groupChequeStatuses, searchKey, todayJalali, translate, type ChequeStatus, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { useLookups } from './lookups'
import { depositMethodName, depositMethods } from './depositMethods'

type Kind = 'Cash' | 'BankDeposit' | 'Instruments' | 'Notes'
/** Cheque and note receipts list their items and those items' latest status. */
const hasItems = (k: Kind) => k === 'Instruments' || k === 'Notes'
interface Receipt {
  id: string; kind: Kind; number: number; date: string; payerDetailCode: string; payerName: string; purposeGroupName: string; purpose: string
  accountKind: string | null; accountId: string | null; method: string | null; trackingNumber: string | null; payerSheba: string | null
  amount: number | null; currency: string | null; totalRial: number; instrumentCount: number; state: string; chequeStatuses: ChequeStatus[] | null
}

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number; refreshKey?: number }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined, refreshKey: 0 })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')
const money = (n: number) => formatAmount(n, props.locale)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const L = useLookups(api)

const year = computed(() => props.fiscalYear ?? Number(todayJalali().slice(0, 4)))
const kindNames: Record<Kind, [string, string]> = {
  Instruments: ['چک و سفته', 'cheques and notes'], Notes: ['سفته', 'promissory notes'], Cash: ['نقدی صندوق', 'cash'], BankDeposit: ['واریز مستقیم به حساب بانکی', 'direct bank deposits'],
}
/** '' = every kind of receipt (the default, item 2), or one kind. */
const scope = ref<'' | Kind>('')
const scopeChoices = computed<Choice[]>(() => (Object.keys(kindNames) as Kind[]).map(k => ({ value: k, label: t(`دریافت‌های ${kindNames[k][0]}`, `${kindNames[k][1]}`) })))
const title = computed(() => (scope.value
  ? t(`فهرست دریافت‌های ${kindNames[scope.value][0]} – سال مالی ${num(year.value)}`, `Receipts: ${kindNames[scope.value][1]} – fiscal year ${year.value}`)
  : t(`فهرست کلیه دریافت‌های شرکت – سال مالی ${num(year.value)}`, `All the company's receipts – fiscal year ${year.value}`)))

const loading = ref(false)
const error = ref('')
const receipts = ref<Receipt[]>([])
const search = ref('')
const method = ref('')
const methodChoices = computed<Choice[]>(() => depositMethods.map(m => ({ value: m.value, label: fa.value ? m.fa : m.en })))
let lookupsLoaded = false

async function load() {
  loading.value = true
  error.value = ''
  if (!lookupsLoaded) { await L.load(); lookupsLoaded = true }
  // The API answers newest first (date, then number).
  const r = await api.get<Receipt[]>(`/api/cashflow/receipts?year=${year.value}${scope.value ? `&kind=${scope.value}` : ''}`)
  loading.value = false
  if (r.ok) receipts.value = r.value
  else error.value = translate(r.code, props.locale)
}
watch(() => [props.refreshKey, year.value, scope.value], () => { void load() })
let timer: ReturnType<typeof setInterval> | undefined
onMounted(() => {
  void load()
  timer = setInterval(() => { if (!loading.value && document.visibilityState === 'visible') void load() }, 60_000)
})
onBeforeUnmount(() => clearInterval(timer))

function accountName(r: Receipt) {
  if (r.accountKind === 'CashDesk') return L.desks.value.find(d => d.id === r.accountId)?.name ?? ''
  const a = L.bankAccounts.value.find(x => x.id === r.accountId)
  return a ? L.accountTitle(a) : ''
}
/** The latest status as text: of a cheque receipt its cheques' statuses, otherwise recorded or cancelled. */
function statusText(r: Receipt) {
  if (r.state === 'Cancelled') return t('ابطال شده', 'Cancelled')
  if (!hasItems(r.kind)) return t('ثبت شده', 'Recorded')
  return groupChequeStatuses(r.chequeStatuses, props.locale)
    .map(g => `${r.instrumentCount > 1 ? t(`${num(g.count)} برگ: `, `${g.count} × `) : ''}${g.name}${g.due ? ` (${dueMark(props.locale)}${g.count > 1 ? ' ' + num(g.due) : ''})` : ''}`)
    .join(fa.value ? '، ' : ', ')
}
const shown = computed(() => {
  const key = searchKey(search.value)
  return receipts.value.filter(r => (!method.value || r.method === method.value)
    && (!key || searchKey(`${r.number} ${r.date} ${r.payerName} ${r.payerDetailCode} ${r.purpose} ${r.trackingNumber ?? ''} ${statusText(r)}`).includes(key)))
})
const total = computed(() => shown.value.filter(r => r.state !== 'Cancelled').reduce((s, r) => s + r.totalRial, 0))
const where = (r: Receipt) => (hasItems(r.kind) ? t(`${num(r.instrumentCount)} برگ`, `${r.instrumentCount} items`) : accountName(r))
const whereTitle = computed(() => (!scope.value ? t('صندوق / حساب / تعداد برگ', 'Cash desk / account / items')
  : hasItems(scope.value) ? t('تعداد برگ', 'Items') : scope.value === 'Cash' ? t('صندوق', 'Cash desk') : t('حساب بانکی', 'Bank account')))
const kindName = (k: Kind) => (fa.value ? kindNames[k][0] : kindNames[k][1])
const bankOnly = computed(() => scope.value === 'BankDeposit')

// ---- print: the rows now shown, on a page of their own (a hidden frame, so no pop-up window is needed) ----
const esc = (s: unknown) => String(s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]!))
function printHtml() {
  const bank = bankOnly.value
  const all = !scope.value
  const head = [t('ردیف', '#'), ...(all ? [t('نوع دریافت', 'Kind')] : []), t('شماره رسید', 'Receipt no.'), t('تاریخ', 'Date'), t('پرداخت کننده', 'Payer'), t('بابت', 'Purpose'), whereTitle.value,
    ...(bank ? [t('نوع واریز', 'Kind of deposit'), t('پیگیری / شبا', 'Tracking / Sheba')] : []), t('مبلغ (ریال)', 'Amount (Rial)'), t('وضعیت', 'Status')]
  const body = shown.value.map((r, i) => [num(i + 1), ...(all ? [kindName(r.kind)] : []), num(r.number), r.date, `${r.payerName} (${r.payerDetailCode})`, r.purpose, where(r),
    ...(bank ? [depositMethodName(r.method, fa.value), [r.trackingNumber, r.payerSheba].filter(Boolean).join(' – ')] : []), money(r.totalRial), statusText(r)])
  const span = head.length - 2
  return `<!doctype html><html lang="${fa.value ? 'fa' : 'en'}" dir="${fa.value ? 'rtl' : 'ltr'}"><head><meta charset="utf-8"><title>${esc(title.value)}</title><style>
    @page { size: A4 landscape; margin: 12mm; }
    body { font-family: Vazirmatn, Tahoma, sans-serif; font-size: 10pt; color: #000; }
    h1 { font-size: 13pt; margin: 0 0 2mm; } p { margin: 0 0 3mm; color: #333; }
    table { width: 100%; border-collapse: collapse; } th, td { border: 1px solid #888; padding: 3px 6px; text-align: start; vertical-align: top; }
    th { background: #eee; } tfoot td { font-weight: bold; } tr { break-inside: avoid; }
  </style></head><body>
    <h1>${esc(title.value)}</h1>
    <p>${esc(t(`تاریخ چاپ: ${todayJalali()} – تعداد: ${num(shown.value.length)} – از جدید به قدیم`, `Printed ${todayJalali()} – ${shown.value.length} receipts – newest first`))}${
      search.value || method.value ? esc(t(' – با فیلتر', ' – filtered')) : ''}</p>
    <table><thead><tr>${head.map(h => `<th>${esc(h)}</th>`).join('')}</tr></thead>
    <tbody>${body.map(row => `<tr>${row.map(c => `<td>${esc(c)}</td>`).join('')}</tr>`).join('')}</tbody>
    <tfoot><tr><td colspan="${span}">${esc(t('جمع (بدون ابطال‌شده‌ها)', 'Total (without cancelled)'))}</td><td>${esc(money(total.value))}</td><td></td></tr></tfoot></table>
  </body></html>`
}
function print() {
  const frame = document.createElement('iframe')
  frame.setAttribute('aria-hidden', 'true')
  frame.style.cssText = 'position:fixed;inset-inline-end:0;bottom:0;width:0;height:0;border:0'
  document.body.appendChild(frame)
  const doc = frame.contentDocument!
  doc.open()
  doc.write(printHtml())
  doc.close()
  const w = frame.contentWindow!
  w.addEventListener('afterprint', () => frame.remove())
  setTimeout(() => { w.focus(); w.print() }, 150)
  setTimeout(() => frame.remove(), 60_000)
}
defineExpose({ printHtml, load })
</script>

<template>
  <section class="tr-panel">
    <div class="tr-buttons">
      <strong>{{ title }}</strong>
      <span class="muted small">{{ t(`${num(shown.length)} رسید – از جدید به قدیم`, `${shown.length} receipts – newest first`) }}</span>
    </div>
    <div>
      <div class="tr-buttons tr-filters">
        <label style="width: 16rem">{{ t('نوع دریافت', 'Kind of receipt') }}
          <SearchSelect v-model="scope" :options="scopeChoices" :empty-label="t('همه دریافت‌ها', 'All receipts')" :aria-label="t('نوع دریافت', 'Kind of receipt')" />
        </label>
        <label style="flex: 1; min-width: 14rem">{{ t('جستجو (شماره، تاریخ، پرداخت کننده، بابت، وضعیت)', 'Search (number, date, payer, purpose, status)') }} <input v-model="search" /></label>
        <label v-if="bankOnly" style="width: 20rem">{{ t('نوع واریز', 'Kind of deposit') }}
          <SearchSelect v-model="method" :options="methodChoices" :empty-label="t('همه', 'All')" :aria-label="t('نوع واریز', 'Kind of deposit')" />
        </label>
        <button type="button" class="tr-secondary" :disabled="loading" @click="load">{{ t('به‌روزرسانی', 'Refresh') }}</button>
        <button type="button" :disabled="!shown.length" @click="print">{{ t('چاپ', 'Print') }}</button>
      </div>
      <p v-if="error" class="tr-msg error" role="status">{{ error }}</p>
      <div class="tr-box">
        <table class="tr-table">
          <thead>
            <tr>
              <th v-if="!scope">{{ t('نوع دریافت', 'Kind') }}</th><th>{{ t('شماره', 'No.') }}</th><th>{{ t('تاریخ', 'Date') }}</th><th>{{ t('پرداخت کننده', 'Payer') }}</th><th>{{ t('بابت', 'Purpose') }}</th>
              <th>{{ whereTitle }}</th><th v-if="bankOnly">{{ t('نوع واریز', 'Kind of deposit') }}</th>
              <th>{{ t('مبلغ (ریال)', 'Amount (Rial)') }}</th><th>{{ t('وضعیت', 'Latest status') }}</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="r in shown" :key="r.id" :class="{ cancelled: r.state === 'Cancelled' }">
              <td v-if="!scope" class="small">{{ kindName(r.kind) }}</td>
              <td class="num">{{ num(r.number) }}</td>
              <td class="num">{{ r.date }}</td>
              <td>{{ r.payerName }} <span class="muted small">{{ r.payerDetailCode }}</span></td>
              <td>{{ r.purpose }} <span class="muted small">{{ r.purposeGroupName }}</span></td>
              <td>{{ where(r) }}</td>
              <td v-if="bankOnly">{{ depositMethodName(r.method, fa) }}
                <div v-if="r.trackingNumber || r.payerSheba" class="muted small num">{{ [r.trackingNumber, r.payerSheba].filter(Boolean).join(' – ') }}</div>
              </td>
              <td class="num">{{ money(r.totalRial) }}<span v-if="r.amount !== null && r.currency !== 'IRR'" class="muted small"> ({{ money(r.amount) }} {{ r.currency }})</span></td>
              <td>
                <span v-if="r.state === 'Cancelled'" class="tr-tag cancelled">{{ t('ابطال شده', 'Cancelled') }}</span>
                <template v-else-if="hasItems(r.kind)">
                  <div v-for="g in groupChequeStatuses(r.chequeStatuses, locale)" :key="g.state">
                    <span v-if="r.instrumentCount > 1" class="muted small">{{ t(`${num(g.count)} برگ:`, `${g.count} ×`) }}</span> {{ chequeStateName(g.state, locale) }}
                    <span v-if="g.due" class="tr-tag due">{{ dueMark(locale) }}<template v-if="g.count > 1"> ({{ num(g.due) }})</template></span>
                  </div>
                </template>
                <template v-else>{{ t('ثبت شده', 'Recorded') }}</template>
              </td>
            </tr>
            <tr v-if="!shown.length"><td :colspan="7 + (bankOnly ? 1 : 0) + (scope ? 0 : 1)" class="muted">{{ loading ? t('در حال خواندن…', 'Loading…') : t('رسیدی در این سال مالی ثبت نشده است.', 'No receipts in this fiscal year.') }}</td></tr>
          </tbody>
          <tfoot v-if="shown.length">
            <tr><td :colspan="5 + (bankOnly ? 1 : 0) + (scope ? 0 : 1)"><strong>{{ t('جمع (بدون ابطال‌شده‌ها)', 'Total (without cancelled)') }}</strong></td><td class="num"><strong>{{ money(total) }}</strong></td><td /></tr>
          </tfoot>
        </table>
      </div>
    </div>
  </section>
</template>

<style scoped src="./receipts.css"></style>
<style scoped>
.tr-panel { margin-top: 1.5rem; padding-top: .75rem; border-top: 1px dashed #cbd2d9; }
.tr-filters { align-items: end; margin-top: .5rem; }
/* The list scrolls inside the free space under the form; the header and the total stay in view. */
.tr-box { max-height: 26rem; overflow: auto; border: 1px solid #e4e7eb; border-radius: 8px; margin-top: .5rem; }
.tr-box .tr-table { margin-top: 0; }
.tr-box thead th { position: sticky; top: 0; background: #f5f7fa; z-index: 1; }
.tr-box tfoot td { position: sticky; bottom: 0; background: #f5f7fa; }
</style>
