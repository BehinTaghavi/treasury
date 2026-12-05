<script setup lang="ts">
/**
 * «گزارش‌ها» of the treasury, laid out like the accounting system's «گزارشات انتخابی» (docs/domain/treasury-report-filters.md and its
 * mock-up docs/domain/mockups/treasury-report-screen.html). First slice: the subject «چک و سفته‌های دریافتی» (S2) with panels A–D and F
 * and the ready reports of section 6 that use it. The other subjects the owner chose for the pilot (QR2: receipts, payment requests,
 * accounting vouchers) are shown as coming next. The report only reads (rule 1).
 * «چند روز جلوتر» (QR12) and «مبلغ بیش از …» (QR13) are each user's own numbers, remembered (ui-kit reports.ts).
 */
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue'
import { chequeActionName, chequeStateName, createApi, loadReportPrefs, saveReportPrefs, scaleAmount, toCsv, todayJalali, translate, amountUnitName,
  type Locale } from '@treasury/ui-kit'
import ReportResult from './ReportResult.vue'
import { conditionLines, dueChoiceNames, emptyForm, groupKey, groupNames, groupTitle, kindName, kindNames, readyReports, receivedStates, specialNames,
  stepActions, toRequest, type ReadyReport, type ReceivedForm, type ReportView } from './receivedReport'

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const name = (m: Record<string, [string, string]>, k: string) => (m[k] ? m[k][fa.value ? 0 : 1] : k)

const thisYear = Number(todayJalali().slice(0, 4))
const startYear = props.fiscalYear ?? thisYear
/** Owner, QR10: the last five fiscal years. */
const yearChoices = Array.from({ length: 5 }, (_, i) => Math.max(thisYear, startYear) - 4 + i)

const form = reactive<ReceivedForm>(emptyForm(startYear))
const prefs = reactive(loadReportPrefs())
watch(prefs, p => saveReportPrefs({ ...p }))

// ---- lists from Basic Information ----
interface Entry { id: string; name: string }
interface BankAccount { id: string; accountNumber: string; bankId: string; branchName: string | null; currencyCode: string; isActive: boolean }
const banks = ref<Entry[]>([])
const accounts = ref<BankAccount[]>([])
const currencies = ref<{ code?: string | null; name: string }[]>([])
const companyName = ref('')
const accountTitle = (id: string) => {
  const a = accounts.value.find(x => x.id === id)
  return a ? `${banks.value.find(b => b.id === a.bankId)?.name ?? ''} ${a.accountNumber}`.trim() : id
}
async function loadLists() {
  const [b, a, c, co] = await Promise.all([
    api.get<Entry[]>('/api/reference/banks'),
    api.get<BankAccount[]>('/api/accounts/bank-accounts?includeInactive=true'),
    api.get<{ code?: string | null; name: string }[]>('/api/reference/currencies'),
    api.get<{ name: string | null }>('/api/reference/company'),
  ])
  if (b.ok) banks.value = b.value
  if (a.ok) accounts.value = a.value
  if (c.ok) currencies.value = c.value
  if (co.ok) companyName.value = co.value.name ?? ''
}

// ---- subjects (panel 0) ----
const subjects: { id: string; title: [string, string]; hint: [string, string]; ready: boolean }[] = [
  { id: 'S2', title: ['چک و سفته‌های دریافتی', 'Received cheques and notes'], hint: ['هر ردیف یک چک یا سفته', 'One row per cheque or note'], ready: true },
  { id: 'S1', title: ['دریافت‌ها', 'Receipts'], hint: ['هر ردیف یک رسید', 'One row per receipt'], ready: false },
  { id: 'S6', title: ['درخواست‌های وجه', 'Payment requests'], hint: ['هر ردیف یک درخواست', 'One row per request'], ready: false },
  { id: 'S9', title: ['اسناد حسابداری خزانه', 'Treasury vouchers'], hint: ['هر ردیف یک ردیف سند', 'One row per voucher line'], ready: false },
]

// ---- ready reports ----
const ready = ref<ReadyReport | null>(null)
const reportTitle = computed(() => (ready.value ? name({ x: ready.value.title }, 'x') : t('گزارش چک و سفته‌های دریافتی', 'Received cheques and notes')))
function applyReady(r: ReadyReport) {
  Object.assign(form, emptyForm(startYear), { years: [...form.years], unit: form.unit, scale: form.scale })
  r.apply(form)
  ready.value = r
  void run()
}
function clearForm() {
  Object.assign(form, emptyForm(startYear))
  ready.value = null
  view.value = null
}

// ---- running the report ----
const view = ref<ReportView | null>(null)
const ran = ref<{ form: ReceivedForm; dueSoon: number } | null>(null)
const busy = ref(false)
const message = ref<string | null>(null)
const toggle = (list: string[], v: string) => { const i = list.indexOf(v); if (i < 0) list.push(v); else list.splice(i, 1) }
const toggleYear = (y: number) => { const i = form.years.indexOf(y); if (i < 0) form.years.push(y); else if (form.years.length > 1) form.years.splice(i, 1); form.years.sort() }

async function run() {
  message.value = null
  const request = toRequest(form, prefs.dueSoonReceivable)
  if (!request.ok) { message.value = translate(request.code, props.locale); return }
  busy.value = true
  const r = await api.post<ReportView>('/api/cashflow/reports/received-instruments', request.body)
  busy.value = false
  if (!r.ok) { message.value = translate(r.code, props.locale); return }
  view.value = r.value
  ran.value = { form: JSON.parse(JSON.stringify(form)) as ReceivedForm, dueSoon: prefs.dueSoonReceivable }
  await nextTick()
  document.getElementById('rp-result')?.scrollIntoView({ behavior: 'smooth', block: 'start' })
}
const conditions = computed(() => (ran.value ? conditionLines(ran.value.form, ran.value.dueSoon, props.locale, accountTitle) : []))

// ---- print / PDF and Excel (owner, QR7: for every user) ----
const printing = ref(false)
async function print() {
  printing.value = true
  await nextTick()
  window.print()
}
onMounted(() => window.addEventListener('afterprint', () => { printing.value = false }))

function excel() {
  const v = view.value
  const f = ran.value?.form
  if (!v || !f) return
  const unit = amountUnitName(f.unit, f.scale, props.locale)
  const head = [t('ردیف', '#'), t('گروه', 'Group'), t('نوع', 'Kind'), t('شماره', 'Number'), t('بانک', 'Bank'), t('شعبه', 'Branch'), t('شهر', 'City'),
    t('شناسه صیاد', 'Sayad ID'), t('کد تفصیل', 'Payer code'), t('پرداخت کننده', 'Payer'), t('تاریخ دریافت', 'Received'), t('سررسید', 'Due'),
    t('مهلت (روز)', 'Days to due'), t('مبلغ', 'Amount'), t('ارز', 'Currency'), `${t('معادل', 'Equivalent in')} ${unit}`, t('وضعیت', 'Status'),
    t('وضعیت امروز', 'Status today'), t('بابت', 'Purpose'), t('سال مالی', 'Fiscal year')]
  const group = (r: ReportView['rows'][number]) =>
    f.layout === 'aging' ? r.aging : f.layout === 'grouped' ? groupTitle(groupKey(r, f.groupBy), f.groupBy, props.locale) : ''
  const rows = v.rows.map((r, i) => [i + 1, group(r), kindName(r.kind, props.locale), r.number, r.bankName, r.branch, r.city, r.sayadId, r.payerDetailCode,
    r.payer, r.receivedOn, r.dueDate, r.daysToDue, r.amount, r.currency, scaleAmount(r.amountInRial, f.unit, f.scale), chequeStateName(r.state, props.locale),
    chequeStateName(r.currentState, props.locale), r.purpose, r.originFiscalYear])
  const csv = toCsv(head, rows, [companyName.value, reportTitle.value, `${t('وضعیت در تاریخ', 'Status as of')}: ${v.reportDate}`, ...conditions.value])
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }))
  link.download = `received-cheques-${v.reportDate.replace(/\//g, '')}.csv`
  link.click()
  URL.revokeObjectURL(link.href)
}

onMounted(loadLists)
</script>

<template>
  <div class="rp">
    <!-- Ready reports (section 6 of the design) -->
    <section class="rp-box">
      <h3>{{ t('گزارش‌های آماده', 'Ready reports') }}</h3>
      <div class="rp-chips">
        <button v-for="r in readyReports" :key="r.id" type="button" :class="['rp-chip', { on: ready?.id === r.id }]" @click="applyReady(r)">
          {{ name({ x: r.title }, 'x') }}
        </button>
      </div>
      <p class="rp-hint">{{ t('هر گزارش آماده شرط‌ها را پر می‌کند؛ می‌توانید شرط‌ها را تغییر دهید و دوباره «نمایش گزارش» را بزنید. گزارش‌های ذخیره‌شده («گزارش‌های من / مشترک») در مرحلهٔ بعد می‌آیند.',
        'A ready report fills in the conditions; change them and press «Show report» again. Saved reports («my / shared reports») come in the next step.') }}</p>
    </section>

    <!-- Panel 0: subject -->
    <section class="rp-box">
      <h3>{{ t('موضوع گزارش', 'Subject') }}</h3>
      <div class="rp-subjects">
        <label v-for="s in subjects" :key="s.id" :class="['rp-subject', { on: s.ready, later: !s.ready }]">
          <input type="radio" name="rp-subject" :value="s.id" :checked="s.ready" :disabled="!s.ready" />
          <span><b>{{ name({ x: s.title }, 'x') }}</b><small>{{ s.ready ? name({ x: s.hint }, 'x') : t('در مرحلهٔ بعد', 'Next step') }}</small></span>
        </label>
      </div>
    </section>

    <div class="rp-panels">
      <!-- Panel A -->
      <fieldset class="rp-panel pA">
        <legend>{{ t('تاریخ و شماره', 'Dates and numbers') }}</legend>
        <label>{{ t('وضعیت در تاریخ', 'Status as of') }}
          <input v-model="form.asOf" inputmode="numeric" :placeholder="t('خالی = امروز', 'empty = today')" />
          <small class="rp-hint">{{ t('وضعیت هر چک در آن روز، از روی مراحلش', 'Each cheque\'s status on that day, from its steps') }}</small>
        </label>
        <label>{{ t('نوع تاریخ', 'Date range on') }}
          <select v-model="form.dateBasis">
            <option value="None">{{ t('بدون محدودهٔ تاریخی', 'No date range') }}</option>
            <option value="Received">{{ t('تاریخ دریافت', 'Date received') }}</option>
            <option value="Due">{{ t('تاریخ سررسید', 'Due date') }}</option>
            <option value="Step">{{ t('تاریخ مرحله', 'Date of a step') }}</option>
          </select>
        </label>
        <label v-if="form.dateBasis === 'Step'">{{ t('مرحله', 'Step') }}
          <select v-model="form.stepAction"><option v-for="a in stepActions" :key="a" :value="a">{{ chequeActionName(a, locale) }}</option></select>
        </label>
        <div v-if="form.dateBasis !== 'None'" class="rp-pair">
          <label>{{ t('از تاریخ', 'From') }}<input v-model="form.from" inputmode="numeric" placeholder="1405/01/01" /></label>
          <label>{{ t('تا تاریخ', 'To') }}<input v-model="form.to" inputmode="numeric" placeholder="1405/12/29" /></label>
        </div>
        <div class="rp-pair">
          <label>{{ t('شمارهٔ چک از', 'Number from') }}<input v-model="form.numberFrom" inputmode="numeric" /></label>
          <label>{{ t('تا', 'to') }}<input v-model="form.numberTo" inputmode="numeric" /></label>
        </div>
        <label>{{ t('شرح شامل یکی از این کلمات', 'Text contains any of these words') }}
          <input v-model="form.words" :placeholder="t('بابت، نام پرداخت کننده، شماره', 'purpose, payer, number')" />
        </label>
      </fieldset>

      <!-- Panel B -->
      <fieldset class="rp-panel pB">
        <legend>{{ t('طرف حساب', 'Payer') }}</legend>
        <label>{{ t('فقط این تفصیل‌ها', 'Only these detail codes') }}<input v-model="form.payersOnly" dir="ltr" placeholder="2001، 3010؟؟، 450-455" /></label>
        <label>{{ t('به‌جز این تفصیل‌ها', 'Except these detail codes') }}<input v-model="form.payersExcept" dir="ltr" /></label>
        <p class="rp-hint">{{ t('هر کد، زیرمجموعه‌هایش را هم شامل می‌شود. چند کد را با ویرگول یا فاصله جدا کنید؛ «؟» یعنی یک رقم دلخواه؛ بازه را مثل ۴۵۰-۴۵۵ بنویسید.',
          'A code includes its sub-codes. Separate codes with commas or spaces; «?» stands for one digit; write a range as 450-455.') }}</p>
      </fieldset>

      <!-- Panel C -->
      <fieldset class="rp-panel pC">
        <legend>{{ t('بانک و مبلغ', 'Bank and amount') }}</legend>
        <label>{{ t('بانک صادرکننده', 'Drawee bank') }}
          <input v-model="form.bank" list="rp-banks" :placeholder="t('همه', 'All')" />
          <datalist id="rp-banks"><option v-for="b in banks" :key="b.id" :value="b.name" /></datalist>
        </label>
        <div class="rp-pair">
          <label>{{ t('شهر', 'City') }}<input v-model="form.city" /></label>
          <label>{{ t('خارج از مرکز', 'Out of town') }}
            <select v-model="form.outOfTown"><option value="">{{ t('همه', 'All') }}</option><option value="true">{{ t('بله', 'Yes') }}</option><option value="false">{{ t('خیر', 'No') }}</option></select>
          </label>
        </div>
        <label>{{ t('حساب واگذاری', 'Deposited to account') }}
          <select v-model="form.collectionAccountId">
            <option value="">{{ t('همه', 'All') }}</option>
            <option v-for="a in accounts" :key="a.id" :value="a.id">{{ accountTitle(a.id) }}</option>
          </select>
        </label>
        <label>{{ t('ارز', 'Currency') }}
          <select v-model="form.currency">
            <option value="">{{ t('همه (مبلغ به معادل ریالی)', 'All (amount in Rial equivalent)') }}</option>
            <option value="IRR">{{ t('ریال', 'Rial') }}</option>
            <option v-for="c in currencies.filter(x => x.code && x.code !== 'IRR')" :key="c.code!" :value="c.code!">{{ c.name }} ({{ c.code }})</option>
          </select>
        </label>
        <div class="rp-pair">
          <label>{{ t('مبلغ از', 'Amount from') }}<input v-model="form.minAmount" inputmode="decimal" /></label>
          <label>{{ t('تا', 'to') }}<input v-model="form.maxAmount" inputmode="decimal" /></label>
        </div>
      </fieldset>

      <!-- Panel D -->
      <fieldset class="rp-panel pD">
        <legend>{{ t('چک و سفته', 'Cheques and notes') }}</legend>
        <div class="rp-group">
          <span>{{ t('نوع سند', 'Kind') }}</span>
          <div class="rp-ticks">
            <label v-for="(_, k) in kindNames" :key="k"><input type="checkbox" :checked="form.kinds.includes(k)" @change="toggle(form.kinds, k)" />{{ kindName(k, locale) }}</label>
          </div>
          <div class="rp-ticks">
            <label><input v-model="form.postDated" type="radio" value="" />{{ t('روز و مدت‌دار', 'All') }}</label>
            <label><input v-model="form.postDated" type="radio" value="false" />{{ t('فقط روز', 'Current') }}</label>
            <label><input v-model="form.postDated" type="radio" value="true" />{{ t('فقط مدت‌دار', 'Post-dated') }}</label>
          </div>
        </div>
        <div class="rp-group">
          <span>{{ t('آخرین وضعیت', 'Latest status') }}</span>
          <div class="rp-ticks">
            <label v-for="s in receivedStates" :key="s"><input type="checkbox" :checked="form.states.includes(s)" @change="toggle(form.states, s)" />{{ chequeStateName(s, locale) }}</label>
          </div>
        </div>
        <div class="rp-group">
          <span>{{ t('سررسید', 'Due date') }}</span>
          <div class="rp-ticks">
            <label v-for="(_, c) in dueChoiceNames" :key="c"><input type="checkbox" :checked="form.dueChoices.includes(c)" @change="toggle(form.dueChoices, c)" />{{ name(dueChoiceNames, c) }}</label>
          </div>
          <div class="rp-pair">
            <label>{{ t('سررسید از', 'Due from') }}<input v-model="form.dueFrom" inputmode="numeric" /></label>
            <label>{{ t('تا', 'to') }}<input v-model="form.dueTo" inputmode="numeric" /></label>
          </div>
        </div>
        <div class="rp-group">
          <span>{{ t('حالت‌های ویژه', 'Special states') }}</span>
          <div class="rp-ticks">
            <label v-for="(_, s) in specialNames" :key="s"><input type="checkbox" :checked="form.special.includes(s)" @change="toggle(form.special, s)" />{{ name(specialNames, s) }}</label>
          </div>
        </div>
        <div class="rp-pair">
          <label>{{ t('ثبت صیادی', 'Sayad registration') }}
            <select v-model="form.sayadRegistered"><option value="">{{ t('همه', 'All') }}</option><option value="true">{{ t('انجام شده', 'Done') }}</option><option value="false">{{ t('انجام نشده', 'Not done') }}</option></select>
          </label>
          <label>{{ t('شناسهٔ صیاد', 'Sayad ID') }}<input v-model="form.sayadId" inputmode="numeric" dir="ltr" /></label>
        </div>
      </fieldset>

      <!-- Panel F -->
      <fieldset class="rp-panel pF">
        <legend>{{ t('سال مالی و خروجی', 'Fiscal years and output') }}</legend>
        <div class="rp-group">
          <span>{{ t('سال‌های مالی (پنج سال آخر)', 'Fiscal years (last five)') }}</span>
          <div class="rp-ticks">
            <label v-for="y in yearChoices" :key="y"><input type="checkbox" :checked="form.years.includes(y)" @change="toggleYear(y)" />{{ num(y) }}</label>
          </div>
        </div>
        <label>{{ t('شکل خروجی', 'Layout') }}
          <select v-model="form.layout">
            <option value="list">{{ t('فهرست ریز', 'Detailed list') }}</option>
            <option value="grouped">{{ t('خلاصه با گروه‌بندی', 'Grouped with sub-totals') }}</option>
            <option value="aging">{{ t('سررسیدی / سنی', 'Aging') }}</option>
          </select>
        </label>
        <label v-if="form.layout === 'grouped'">{{ t('گروه‌بندی بر اساس', 'Group by') }}
          <select v-model="form.groupBy"><option v-for="(n, k) in groupNames" :key="k" :value="k">{{ fa ? n[0] : n[1] }}</option></select>
        </label>
        <div class="rp-pair">
          <label>{{ t('مبالغ به', 'Amounts in') }}
            <select v-model="form.unit"><option value="rial">{{ t('ریال', 'Rial') }}</option><option value="toman">{{ t('تومان', 'Toman') }}</option></select>
          </label>
          <label>{{ t('واحد', 'Scale') }}
            <select v-model.number="form.scale"><option :value="1">{{ t('کامل', 'Full') }}</option><option :value="1000">{{ t('هزار', 'Thousands') }}</option><option :value="1000000">{{ t('میلیون', 'Millions') }}</option></select>
          </label>
        </div>
        <div class="rp-group rp-ahead">
          <span>{{ t('«چند روز جلوتر» (برای هر کاربر به خاطر سپرده می‌شود)', '«Days ahead» (remembered for each user)') }}</span>
          <div class="rp-pair">
            <label>{{ t('دریافتنی‌ها', 'Receivables') }}<input v-model.number="prefs.dueSoonReceivable" type="number" min="0" max="366" /></label>
            <label>{{ t('پرداختنی‌ها', 'Payables') }}<input v-model.number="prefs.dueSoonPayable" type="number" min="0" max="366" /></label>
          </div>
        </div>
      </fieldset>
    </div>

    <div class="rp-actions">
      <button type="button" :disabled="busy" @click="run">{{ busy ? t('در حال تهیه…', 'Working…') : t('نمایش گزارش', 'Show report') }}</button>
      <button type="button" class="tr-secondary" @click="clearForm">{{ t('پاک کردن شرط‌ها', 'Clear conditions') }}</button>
      <button type="button" class="tr-secondary" :disabled="!view" @click="print">{{ t('چاپ / PDF', 'Print / PDF') }}</button>
      <button type="button" class="tr-secondary" :disabled="!view" @click="excel">{{ t('Excel', 'Excel') }}</button>
    </div>
    <p v-if="message" class="tr-msg error" role="alert">{{ message }}</p>

    <div v-if="view && ran" id="rp-result">
      <ReportResult :view="view" :title="reportTitle" :conditions="conditions" :company-name="companyName" :locale="locale"
        :layout="ran.form.layout" :group-by="ran.form.groupBy" :unit="ran.form.unit" :scale="ran.form.scale" />
      <!-- The only thing the browser prints: a copy under <body>, so the shell's menu is left out. -->
      <Teleport v-if="printing" to="body">
        <div class="rp-print-root">
          <ReportResult :view="view" :title="reportTitle" :conditions="conditions" :company-name="companyName" :locale="locale"
            :layout="ran.form.layout" :group-by="ran.form.groupBy" :unit="ran.form.unit" :scale="ran.form.scale" />
        </div>
      </Teleport>
    </div>
  </div>
</template>

<style src="./reports.css"></style>
