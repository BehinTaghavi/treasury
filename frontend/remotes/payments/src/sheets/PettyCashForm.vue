<script setup lang="ts">
/**
 * «ثبت پرداخت های تنخواه گردان» (new-version manual «دستورالعمل فرم ثبت پرداخت های تنخواه گردان»): no payment request precedes a petty
 * cash payment; the holder pays within the allowed purpose groups and the payment ceiling, and when the payments reach the settlement
 * limit the treasurer enters them here: one row per payment (date, purpose group, references, purpose, account, تفصیل ۱ and ۲, amount,
 * «تاییدیه»). A row not approved is «واخواهی»: kept, not booked. The statement is saved as a draft while papers come in and continued
 * later; «ثبت قطعی» makes it final. Then its voucher is confirmed and the top-up request («ترمیم تنخواه گردان») is issued to the holder,
 * by the petty cash's own method (cash, cheque or bank card). Owner's report no. 2, item 14: the approved payments never exceed the petty
 * cash; a payment above the ceiling is shown in red.
 */
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue'
import { amountInWords, createApi, f2Target, formatAmount, formatJalaliDateTime, normaliseJalali, parseAmount, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import QuickAdd from '@treasury/ui-kit/QuickAdd.vue'
import PartyForm from '@treasury/ui-kit/PartyForm.vue'
import RequesterForm from '@treasury/ui-kit/RequesterForm.vue'
import { useLookups, type Detail } from '@treasury/cashflow-ui/lookups'
import VoucherTable, { type Voucher } from '@treasury/cashflow-ui/VoucherTable.vue'
import PettyCashPrint from './PettyCashPrint.vue'
import type { PettyCashStatement } from './pettyCash'

interface Fund {
  id: string; holderDetailCode: string; holderName: string | null; ledgerAccountCode: string; amount: number; settleLimit: number; payCeiling: number
  allowedPurposeGroupIds: string[]; recovery: string; isActive: boolean
}
interface Line {
  key: number; paymentDate: string; groupId: string; ref1: string; ref2: string; purpose: string; account: string; detail1: string; detail2: string
  amount: string; approved: boolean; found: Detail[]
}
interface Requester { id: string; number: number; fullName: string; isActive: boolean; personDetailCode: string | null }
interface Beneficiary { id: string; detailCode: string; legalName: string; isActive: boolean }

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const L = useLookups(api)
const year = computed(() => props.fiscalYear ?? Number(todayJalali().slice(0, 4)))
const recoveryNames: Record<string, [string, string]> = { Cash: ['نقدی', 'Cash'], Cheque: ['چک', 'Cheque'], BankCard: ['کارت بانک', 'Bank card'] }

// ---- the petty cash and its statements ----
const funds = ref<Fund[]>([])
const fundId = ref('')
const fund = computed(() => funds.value.find(f => f.id === fundId.value) ?? null)
const fundChoices = computed<Choice[]>(() => funds.value.filter(f => f.isActive).map(f => ({ value: f.id, label: f.holderName ?? f.holderDetailCode, hint: f.holderDetailCode })))
const statements = ref<PettyCashStatement[]>([])
const current = ref<PettyCashStatement | null>(null)
const recorded = computed(() => current.value?.state === 'Recorded')
const groupChoices = computed<Choice[]>(() => L.groups.value
  .filter(g => g.direction === 'Payment' && g.isActive && (!fund.value || fund.value.allowedPurposeGroupIds.length === 0 || fund.value.allowedPurposeGroupIds.includes(g.id)))
  .map(g => ({ value: g.id, label: g.name, hint: g.ledgerAccountCode ?? '' })))
const group = (id: string) => L.groups.value.find(g => g.id === id)
const refTitle = (id: string | null | undefined) => L.references.value.find(r => r.id === id)?.name ?? ''

// ---- the rows ----
let nextKey = 1
const blank = (): Line => ({ key: nextKey++, paymentDate: todayJalali(), groupId: '', ref1: '', ref2: '', purpose: '', account: '', detail1: '', detail2: '', amount: '', approved: true, found: [] })
const date = ref(todayJalali())
const note = ref('')
const lines = ref<Line[]>([blank()])
function nextLine() {
  const last = lines.value[lines.value.length - 1]
  lines.value.push(last ? { ...blank(), paymentDate: last.paymentDate, groupId: last.groupId } : blank())
}
const amountOf = (l: Line) => parseAmount(l.amount) ?? 0
const total = computed(() => lines.value.reduce((s, l) => s + amountOf(l), 0))
const approvedTotal = computed(() => lines.value.filter(l => l.approved).reduce((s, l) => s + amountOf(l), 0))
const remaining = computed(() => (fund.value?.amount ?? 0) - approvedTotal.value)
const above = (l: Line) => !!fund.value && amountOf(l) > fund.value.payCeiling
const detailChoices = (l: Line): Choice[] => l.found.map(d => ({ value: d.code, label: d.name, hint: d.code, muted: !d.isActive }))
/**
 * Owner's answer to QE16 (29 Nov 2026): the detail is optional, but when the payment's account is an expense account — one whose تفصیل ۱
 * is of a cost-centre type in the chart of accounts — its list offers cost centres («مرکز هزینه») only.
 */
const costCentreTypes = computed(() => new Set(L.detailTypes.value.filter(d => d.role === 'CostCentre').map(d => d.type)))
const accountOf = (l: Line) => l.account.trim() || group(l.groupId)?.ledgerAccountCode || ''
const isExpense = (l: Line) => (L.ledger.value.find(a => a.code === accountOf(l))?.detail1Types ?? []).some(x => costCentreTypes.value.has(x))
const timers: Record<number, ReturnType<typeof setTimeout>> = {}
function onDetailSearch(l: Line, text: string) {
  clearTimeout(timers[l.key])
  timers[l.key] = setTimeout(async () => { l.found = await L.searchDetails(text, l.detail1 || undefined, isExpense(l) ? 'CostCentre' : undefined) }, 250)
}

function fromStatement(s: PettyCashStatement) {
  current.value = s
  date.value = s.date
  note.value = s.note ?? ''
  lines.value = s.lines.map(l => ({
    key: nextKey++, paymentDate: l.paymentDate, groupId: l.purposeGroupId, ref1: l.reference1 ?? '', ref2: l.reference2 ?? '', purpose: l.purpose,
    account: l.ledgerAccountCode === group(l.purposeGroupId)?.ledgerAccountCode ? '' : l.ledgerAccountCode ?? '', detail1: l.detail1Code ?? '', detail2: l.detail2Code ?? '',
    amount: String(l.amount), approved: l.approved, found: l.detail1Code ? [{ code: l.detail1Code, name: l.detail1Code, type: null, isActive: true }] : [],
  }))
}
function startNew() { current.value = null; date.value = todayJalali(); note.value = ''; lines.value = [blank()]; voucher.value = null }
async function open(s: PettyCashStatement) {
  fundId.value = s.fundId
  await nextTick()
  fromStatement(s)
  await loadVoucher()
}

function body(): { body: Record<string, unknown> } | { error: string } {
  if (!fund.value) return { error: 'PettyCash.FundNotFound' }
  if (!normaliseJalali(date.value)) return { error: 'FiscalDate.Invalid' }
  for (const l of lines.value) {
    if (!normaliseJalali(l.paymentDate)) return { error: 'FiscalDate.Invalid' }
    if (!l.groupId) return { error: 'PettyCash.PurposeGroupRequired' }
    if (!l.purpose.trim()) return { error: 'PettyCash.PurposeRequired' }
    if (parseAmount(l.amount) === null) return { error: 'PettyCash.PaymentAmountInvalid' }
  }
  const text = (s: string) => s.trim() || null
  return {
    body: {
      id: current.value?.id ?? null, version: current.value?.version ?? null, fundId: fund.value.id, date: normaliseJalali(date.value), note: text(note.value),
      lines: lines.value.map(l => ({
        paymentDate: normaliseJalali(l.paymentDate), purposeGroupId: l.groupId, purpose: l.purpose.trim(), amount: parseAmount(l.amount), ledgerAccountCode: text(l.account),
        detail1Code: l.detail1 || null, detail2Code: text(l.detail2), reference1: text(l.ref1), reference2: text(l.ref2), approved: l.approved,
      })),
    },
  }
}

// ---- voucher (preview while a draft, the statement's own once recorded) ----
const voucher = ref<Voucher | null>(null)
const previewHint = ref('')
let timer: ReturnType<typeof setTimeout> | undefined
let run = 0
watch([lines, date, fundId], () => { if (!recorded.value) { clearTimeout(timer); timer = setTimeout(refreshPreview, 400) } }, { deep: true })
async function refreshPreview() {
  const mine = ++run
  // A recorded statement shows its own voucher (loadVoucher); a preview timer started while it was a draft is dropped.
  if (recorded.value) return
  const req = body()
  if ('error' in req) { voucher.value = null; previewHint.value = translate(req.error, props.locale); return }
  const r = await api.post<Voucher>('/api/cashflow/petty-cash/voucher-preview', req.body)
  if (mine !== run) return
  voucher.value = r.ok ? r.value : null
  previewHint.value = r.ok ? '' : translate(r.code, props.locale)
}
async function loadVoucher() {
  if (!current.value || current.value.state !== 'Recorded') return refreshPreview()
  run++
  const r = await api.get<Voucher>(`/api/cashflow/petty-cash/${current.value.id}/voucher`)
  voucher.value = r.ok ? r.value : null
}

// ---- save, record, confirm, top up ----
const busy = ref(false)
const message = ref<{ kind: 'error' | 'ok'; text: string } | null>(null)
const show = (kind: 'error' | 'ok', text: string) => { message.value = { kind, text } }
async function reload(id: string) {
  const r = await api.get<PettyCashStatement>(`/api/cashflow/petty-cash/${id}`)
  if (r.ok) fromStatement(r.value)
  await Promise.all([loadStatements(), loadVoucher()])
}
async function save(thenRecord = false) {
  message.value = null
  const req = body()
  if ('error' in req) return show('error', translate(req.error, props.locale))
  busy.value = true
  try {
    const r = await api.post<string>('/api/cashflow/petty-cash', req.body)
    if (!r.ok) return show('error', translate(r.code, props.locale))
    await reload(r.value)
    if (thenRecord && current.value) {
      const rec = await api.post<string>(`/api/cashflow/petty-cash/${current.value.id}/record`, { version: current.value.version })
      if (!rec.ok) return show('error', translate(rec.code, props.locale))
      await reload(current.value.id)
      return show('ok', t(`صورت پرداخت شمارهٔ ${num(current.value!.number)} به‌طور قطعی ثبت شد. سند را تایید و درخواست وجه ترمیم را صادر کنید.`,
        `Statement no. ${current.value!.number} recorded. Confirm its voucher and issue the top-up request.`))
    }
    show('ok', t(`پیش‌نویس صورت پرداخت شمارهٔ ${num(current.value?.number ?? 0)} ذخیره شد؛ بعداً می‌توانید آن را ادامه دهید.`,
      `Draft statement no. ${current.value?.number ?? ''} saved; you can continue it later.`))
  } finally {
    busy.value = false
  }
}
/**
 * «خروج از ثبت قطعی» (owner's answer to QE14, option ب): back to a draft with the reason, while the voucher is not confirmed and the top-up
 * request not issued. The right is the chief accountant's; it is checked once Keycloak login exists.
 */
const reopening = ref(false)
const reopenReason = ref('')
const canReopen = computed(() => !!current.value && recorded.value && !current.value.voucherConfirmed && !current.value.replenishmentRequestId)
async function reopen() {
  if (!current.value) return
  busy.value = true
  const r = await api.post<string>(`/api/cashflow/petty-cash/${current.value.id}/reopen`, { version: current.value.version, reason: reopenReason.value })
  busy.value = false
  if (!r.ok) return show('error', translate(r.code, props.locale))
  reopening.value = false
  reopenReason.value = ''
  await reload(current.value.id)
  show('ok', t('صورت از ثبت قطعی خارج شد و دوباره پیش‌نویس است؛ پس از اصلاح، «ثبت قطعی» را بزنید.', 'The statement is a draft again; correct it and record it.'))
}

async function confirmVoucher() {
  if (!current.value) return
  busy.value = true
  const r = await api.post<string>(`/api/cashflow/petty-cash/${current.value.id}/voucher/confirm`, {})
  busy.value = false
  if (!r.ok) return show('error', translate(r.code, props.locale))
  await reload(current.value.id)
  show('ok', t('سند تایید شد.', 'Voucher confirmed.'))
}

const requesters = ref<Requester[]>([])
const beneficiaries = ref<Beneficiary[]>([])
const topUp = reactive({ requesterId: '', beneficiaryId: '', groupId: '', priority: '1' })
const requesterChoices = computed<Choice[]>(() => requesters.value.filter(r => r.isActive).map(r => ({ value: r.id, label: r.fullName, hint: r.personDetailCode ?? String(r.number) })))
const beneficiaryChoices = computed<Choice[]>(() => beneficiaries.value.filter(b => b.isActive).map(b => ({ value: b.id, label: b.legalName, hint: b.detailCode })))
const topUpGroupChoices = computed<Choice[]>(() => L.groups.value.filter(g => g.direction === 'Payment' && g.isActive).map(g => ({ value: g.id, label: g.name, hint: g.ledgerAccountCode ?? '' })))
watch(fund, f => {
  // The holder's beneficiary record and a payment group that books the petty cash's own account («ترمیم تنخواه گردان»).
  topUp.beneficiaryId = beneficiaries.value.find(b => b.detailCode === f?.holderDetailCode)?.id ?? ''
  topUp.groupId = L.groups.value.find(g => g.direction === 'Payment' && g.isActive && g.ledgerAccountCode === f?.ledgerAccountCode)?.id ?? ''
  if (!current.value || current.value.fundId !== f?.id) startNew()
})
/**
 * «درخواست کنندهٔ جدید» and «ذینفع جدید» of the top-up request (owner, 30 Nov 2026: F2 «با همان مکانیزم» as on «درخواست وجه»): the
 * form of Basic Information opened over this one; F2 opens the one of the field the cursor is in.
 */
const adding = ref<'' | 'beneficiary' | 'requester'>('')
function onTopUpKey(e: KeyboardEvent) {
  const f2 = f2Target(e)
  if (f2) { e.preventDefault(); adding.value = f2 as 'beneficiary' | 'requester' }
}
async function added(id: string) {
  const what = adding.value
  adding.value = ''
  const [rq, bf] = await Promise.all([api.get<Requester[]>('/api/reference/requesters'), api.get<Beneficiary[]>('/api/reference/beneficiaries')])
  if (rq.ok) requesters.value = rq.value
  if (bf.ok) beneficiaries.value = bf.value
  if (what === 'requester') topUp.requesterId = id
  else topUp.beneficiaryId = id
  show('ok', what === 'requester' ? t('درخواست کنندهٔ جدید ثبت و انتخاب شد.', 'The new requester is saved and chosen.') : t('ذینفع جدید ثبت و انتخاب شد.', 'The new beneficiary is saved and chosen.'))
}

async function requestTopUp() {
  if (!current.value) return
  if (!topUp.requesterId || !topUp.beneficiaryId || !topUp.groupId) return show('error', translate('PettyCash.ReplenishmentIncomplete', props.locale))
  busy.value = true
  const r = await api.post<string>(`/api/cashflow/petty-cash/${current.value.id}/replenishment`, {
    requesterId: topUp.requesterId, beneficiaryId: topUp.beneficiaryId, purposeGroupId: topUp.groupId, priority: Number(topUp.priority),
  })
  busy.value = false
  if (!r.ok) return show('error', translate(r.code, props.locale))
  await reload(current.value.id)
  show('ok', t(`درخواست وجه شمارهٔ ${num(current.value!.replenishmentRequestNumber ?? 0)} برای ترمیم تنخواه صادر شد و منتظر تایید است.`,
    `Payment request no. ${current.value!.replenishmentRequestNumber ?? ''} issued to top up the petty cash; it waits for approval.`))
}

const printing = ref(false)
async function print() { printing.value = true; await nextTick(); window.print() }

async function loadStatements() {
  const r = await api.get<PettyCashStatement[]>(`/api/cashflow/petty-cash?year=${year.value}`)
  if (r.ok) statements.value = r.value
}
const drafts = computed(() => statements.value.filter(s => s.fundId === fundId.value && s.state === 'Draft'))
onMounted(async () => {
  const [f, rq, bf] = await Promise.all([
    api.get<Fund[]>('/api/accounts/petty-cash?includeInactive=true'), api.get<Requester[]>('/api/reference/requesters'),
    api.get<Beneficiary[]>('/api/reference/beneficiaries'), L.load(), loadStatements(),
  ])
  if (f.ok) funds.value = f.value
  if (rq.ok) requesters.value = rq.value
  if (bf.ok) beneficiaries.value = bf.value
})
</script>

<template>
  <div class="tr-form">
    <fieldset>
      <legend>{{ t('تنخواه گردان', 'Petty cash') }}</legend>
      <label class="wide req">{{ t('دارندهٔ تنخواه گردان', 'Holder') }}
        <SearchSelect v-model="fundId" :options="fundChoices" required :aria-label="t('دارندهٔ تنخواه گردان', 'Holder')"
                      :none-text="t('تنخواه گردانی در اطلاعات پایه تعریف نشده است', 'No petty cash in Basic Information')" />
      </label>
      <template v-if="fund">
        <label>{{ t('میزان تنخواه گردان', 'Amount') }} <span class="tr-box num">{{ money(fund.amount) }}</span></label>
        <label>{{ t('حد واریز', 'Settlement limit') }} <span class="tr-box num">{{ money(fund.settleLimit) }}</span></label>
        <label>{{ t('سقف پرداخت', 'Payment ceiling') }} <span class="tr-box num">{{ money(fund.payCeiling) }}</span></label>
        <label>{{ t('تفصیل ۱ (دارنده)', 'Detail 1 (holder)') }} <span class="tr-box num">{{ fund.holderDetailCode }}</span></label>
        <label>{{ t('معین تنخواه', 'Ledger account') }} <span class="tr-box num">{{ fund.ledgerAccountCode }} {{ L.accountName(fund.ledgerAccountCode) ?? '' }}</span></label>
        <label>{{ t('نحوهٔ ترمیم', 'Top-up by') }} <span class="tr-box">{{ fa ? recoveryNames[fund.recovery]?.[0] : recoveryNames[fund.recovery]?.[1] }}</span></label>
        <div v-if="drafts.length" class="tr-group wide3">
          <span>{{ t('پیش‌نویس‌های این تنخواه (برای ادامه انتخاب کنید)', 'Drafts of this petty cash (choose one to continue)') }}</span>
          <div class="tr-buttons">
            <button v-for="d in drafts" :key="d.id" type="button" class="tr-secondary" @click="open(d)">{{ t(`صورت ${num(d.number)} – ${d.date}`, `No. ${d.number} – ${d.date}`) }}</button>
            <button v-if="current" type="button" class="tr-link" @click="startNew">{{ t('صورت جدید', 'New statement') }}</button>
          </div>
        </div>
      </template>
    </fieldset>

    <template v-if="fund">
      <fieldset>
        <legend>{{ t('صورت پرداخت‌های تنخواه گردان', 'Statement') }}</legend>
        <label>{{ t('شماره سریال', 'Serial no.') }} <span class="tr-box">{{ current ? num(current.number) : t('خودکار – پس از ذخیره', 'Given when saved') }}</span></label>
        <label class="req">{{ t('تاریخ', 'Date') }} <input v-model="date" dir="ltr" :disabled="recorded" placeholder="1405/09/08" /></label>
        <label>{{ t('وضعیت', 'State') }} <span :class="['tr-box', recorded ? 'ok' : '']">{{ recorded ? t('ثبت قطعی', 'Recorded') : current ? t('پیش‌نویس', 'Draft') : t('جدید', 'New') }}</span></label>
        <!-- Owner's answer to QE13: the approver's role is the chief accountant («رئیس حسابداری»); the permission comes with the Keycloak login. -->
        <label>{{ t('وارد کننده / تایید کننده (رئیس حسابداری)', 'Entered by / approved by (chief accountant)') }} <span class="tr-box">{{ current?.recordedBy ?? '—' }} / {{ current?.finalisedBy ?? '—' }}</span></label>
      </fieldset>

      <fieldset class="tr-block">
        <legend>{{ t('پرداخت‌های انجام‌شده از محل تنخواه', 'Payments made from the petty cash') }}</legend>
        <div class="tr-scroll">
          <table class="tr-table">
            <thead>
              <tr><th>{{ t('ردیف', 'No.') }}</th><th>{{ t('تاریخ پرداخت', 'Date') }}</th><th>{{ t('گروه بابت', 'Purpose group') }}</th><th>{{ t('عطف ۱', 'Ref. 1') }}</th>
                <th>{{ t('عطف ۲', 'Ref. 2') }}</th><th>{{ t('بابت', 'Purpose') }}</th><th>{{ t('حساب معین', 'Account') }}</th><th>{{ t('تفصیل ۱ (مرکز)', 'Detail 1 (centre)') }}</th>
                <th>{{ t('تفصیل ۲', 'Detail 2') }}</th><th>{{ t('مبلغ (ریال)', 'Amount (Rial)') }}</th><th>{{ t('تاییدیه', 'Approved') }}</th><th /></tr>
            </thead>
            <tbody>
              <tr v-for="(l, i) in lines" :key="l.key" :class="{ above: above(l), rejected: !l.approved }">
                <td class="num">{{ num(i + 1) }}</td>
                <td class="req"><input v-model="l.paymentDate" dir="ltr" :disabled="recorded" :aria-label="t(`تاریخ پرداخت ردیف ${num(i + 1)}`, `Date of payment ${i + 1}`)" /></td>
                <td style="min-width: 11rem" class="req">
                  <SearchSelect v-model="l.groupId" :options="groupChoices" :disabled="recorded" required :aria-label="t(`گروه بابت ردیف ${num(i + 1)}`, `Purpose group of payment ${i + 1}`)"
                                :none-text="t('گروه بابت مجازی برای این تنخواه نیست', 'No allowed purpose group')" />
                </td>
                <td><input v-model="l.ref1" :disabled="recorded || !group(l.groupId)?.reference1Id" :placeholder="refTitle(group(l.groupId)?.reference1Id)" :aria-label="t('عطف ۱', 'Reference 1')" /></td>
                <td><input v-model="l.ref2" :disabled="recorded || !group(l.groupId)?.reference2Id" :placeholder="refTitle(group(l.groupId)?.reference2Id)" :aria-label="t('عطف ۲', 'Reference 2')" /></td>
                <td class="req" style="min-width: 12rem"><VoiceInput v-model="l.purpose" :disabled="recorded" maxlength="300" :locale="locale" :aria-label="t(`بابت ردیف ${num(i + 1)}`, `Purpose of payment ${i + 1}`)" /></td>
                <td><input v-model="l.account" dir="ltr" :disabled="recorded" :placeholder="group(l.groupId)?.ledgerAccountCode ?? ''" style="min-width: 5rem"
                           :aria-label="t('حساب معین (خالی: حساب گروه بابت)', 'Account (empty: the group\'s)')" /></td>
                <td style="min-width: 12rem">
                  <SearchSelect :model-value="l.detail1" :options="detailChoices(l)" remote :disabled="recorded" :empty-label="t('— ندارد —', '— none —')"
                                :aria-label="t(`تفصیل ۱ ردیف ${num(i + 1)}`, `Detail 1 of payment ${i + 1}`)"
                                :none-text="isExpense(l) ? t('مرکز هزینه‌ای پیدا نشد', 'No cost centre found') : t('تفصیلی پیدا نشد', 'Not found')"
                                @update:model-value="l.detail1 = $event" @search="onDetailSearch(l, $event)" />
                  <small v-if="isExpense(l)" class="muted small">{{ t('حساب هزینه: مرکز هزینه (اختیاری)', 'Expense account: cost centre (optional)') }}</small>
                </td>
                <td><input v-model="l.detail2" dir="ltr" :disabled="recorded" style="min-width: 5rem" :aria-label="t('تفصیل ۲', 'Detail 2')" /></td>
                <td class="req"><AmountInput v-model="l.amount" :decimals="0" :disabled="recorded" :aria-label="t(`مبلغ ردیف ${num(i + 1)}`, `Amount of payment ${i + 1}`)" /></td>
                <td><input v-model="l.approved" type="checkbox" :disabled="recorded" :aria-label="t(`تاییدیه ردیف ${num(i + 1)}`, `Approved ${i + 1}`)" /></td>
                <td><button v-if="!recorded" type="button" class="tr-link danger" @click="lines.splice(i, 1); if (!lines.length) lines.push(blank())">{{ t('حذف', 'Remove') }}</button></td>
              </tr>
            </tbody>
          </table>
        </div>
        <p v-if="lines.some(above)" class="tr-msg error small">{{ t(`پرداخت‌های قرمز از سقف پرداخت (${money(fund.payCeiling)} ریال) بیشترند.`,
          `Payments in red are above the payment ceiling (${money(fund.payCeiling)} Rial).`) }}</p>
        <div v-if="!recorded" class="tr-buttons" style="margin-top: .6rem">
          <button type="button" class="tr-secondary" @click="nextLine">{{ t('+ پرداخت بعدی', '+ Next payment') }}</button>
          <span class="muted small">{{ t('تیک «تاییدیه» را برای پرداختی که پذیرفته نمی‌شود بردارید (واخواهی): در سند و ترمیم نمی‌آید.',
            'Untick «approved» for a payment that is not accepted (واخواهی): it is neither booked nor topped up.') }}</span>
        </div>
        <div class="tr-totals">
          <span><span class="muted">{{ t('جمع پرداخت‌ها:', 'Total:') }}</span> <strong class="num">{{ money(total) }}</strong></span>
          <span><span class="muted">{{ t('جمع پرداخت‌های تایید شده:', 'Approved:') }}</span> <strong class="num">{{ money(approvedTotal) }}</strong></span>
          <span><span class="muted">{{ t('جمع واخواهی:', 'Not approved:') }}</span> <strong class="num">{{ money(total - approvedTotal) }}</strong></span>
          <span><span class="muted">{{ t('مانده تنخواه گردان:', 'Remaining:') }}</span> <strong :class="['num', { 'tr-red': remaining < 0 }]">{{ money(remaining) }}</strong></span>
          <span class="wide3"><span class="muted">{{ t('جمع تایید شده به حروف:', 'Approved in words:') }}</span> <strong>{{ amountInWords(approvedTotal) }} {{ t('ریال', 'Rial') }}</strong></span>
          <span v-if="approvedTotal >= fund.settleLimit" class="wide3 tr-tag later">{{ t('جمع پرداخت‌ها به حد واریز رسیده است؛ صورت را ثبت قطعی و ترمیم کنید.',
            'The payments reached the settlement limit: record the statement and top the petty cash up.') }}</span>
        </div>
        <label style="margin-top: .6rem">{{ t('توضیحات', 'Remarks') }} <VoiceInput v-model="note" multiline rows="2" maxlength="300" :disabled="recorded" :locale="locale" /></label>
      </fieldset>

      <div class="tr-buttons">
        <template v-if="!recorded">
          <button type="button" :disabled="busy" @click="save()">{{ t('ذخیرهٔ پیش‌نویس', 'Save draft') }}</button>
          <button type="button" class="tr-secondary" :disabled="busy" @click="save(true)">{{ t('ثبت قطعی', 'Record') }}</button>
        </template>
        <button v-if="current" type="button" class="tr-secondary" @click="print">{{ t('چاپ صورت پرداخت‌ها', 'Print statement') }}</button>
        <button v-if="canReopen && !reopening" type="button" class="tr-link danger" :disabled="busy" @click="reopening = true">
          {{ t('خروج از ثبت قطعی (رئیس حسابداری)', 'Reopen (chief accountant)') }}</button>
        <template v-if="canReopen && reopening">
          <VoiceInput v-model="reopenReason" maxlength="300" :locale="locale" style="min-width: 14rem" :placeholder="t('علت خروج از ثبت قطعی', 'Reason for reopening')"
                 :aria-label="t('علت خروج از ثبت قطعی', 'Reason for reopening')" />
          <button type="button" class="tr-secondary" :disabled="busy" @click="reopen">{{ t('خارج شود', 'Reopen') }}</button>
          <button type="button" class="tr-link" @click="reopening = false">{{ t('انصراف', 'Back') }}</button>
        </template>
      </div>
      <p v-if="current?.reopenings?.length" class="muted small">{{ t('خروج از ثبت قطعی:', 'Reopened:') }}
        <template v-for="(r, i) in current.reopenings" :key="i">{{ i ? '؛ ' : ' ' }}{{ formatJalaliDateTime(r.at, locale) }} – {{ r.by }} – {{ r.reason }}</template></p>
      <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

      <VoucherTable v-if="voucher" :voucher="voucher" :locale="locale" :account-name="L.accountName" :can-confirm="recorded" :busy="busy" @confirm="confirmVoucher" />
      <p v-else class="muted small">{{ t('سند حسابداری این صورت پس از تکمیل فرم اینجا نمایش داده می‌شود.', 'The voucher of this statement is shown here once the form is filled in.') }}
        <template v-if="previewHint"> ({{ previewHint }})</template></p>

      <fieldset v-if="recorded && current" class="tr-topup" @keydown="onTopUpKey">
        <legend>{{ t('درخواست وجه ترمیم تنخواه گردان', 'Top-up payment request') }}</legend>
        <template v-if="current.replenishmentRequestId">
          <p class="wide3 tr-msg ok">{{ t(`درخواست وجه شمارهٔ ${num(current.replenishmentRequestNumber ?? 0)} به مبلغ ${money(current.approvedTotal)} ریال صادر شده است و در «درخواست وجه» تایید و سپس پرداخت می‌شود.`,
            `Payment request no. ${current.replenishmentRequestNumber} for ${money(current.approvedTotal)} Rial was issued; it is approved in «Payment requests» and then paid.`) }}</p>
        </template>
        <template v-else>
          <div class="tr-new-field" data-f2="requester">
            <label class="req">{{ t('درخواست کننده', 'Requester') }}
              <SearchSelect v-model="topUp.requesterId" :options="requesterChoices" required :aria-label="t('درخواست کننده', 'Requester')"
                            :none-text="t('پیدا نشد؛ با «درخواست کنندهٔ جدید» یا کلید F2 تعریف کنید', 'Not found; add it with New requester or F2')" /></label>
            <button type="button" class="tr-link" @click="adding = 'requester'">{{ t('درخواست کنندهٔ جدید (F2)', 'New requester (F2)') }}</button>
          </div>
          <div class="tr-new-field" data-f2="beneficiary">
            <label class="req">{{ t('ذینفع (دارندهٔ تنخواه)', 'Beneficiary (holder)') }}
              <SearchSelect v-model="topUp.beneficiaryId" :options="beneficiaryChoices" required :aria-label="t('ذینفع', 'Beneficiary')"
                            :none-text="t('پیدا نشد؛ با «ذینفع جدید» یا کلید F2 تعریف کنید', 'Not found; add it with New beneficiary or F2')" /></label>
            <button type="button" class="tr-link" @click="adding = 'beneficiary'">{{ t('ذینفع جدید (F2)', 'New beneficiary (F2)') }}</button>
          </div>
          <label class="req">{{ t('گروه بابت (ترمیم تنخواه گردان)', 'Purpose group (top-up)') }}
            <SearchSelect v-model="topUp.groupId" :options="topUpGroupChoices" required :aria-label="t('گروه بابت ترمیم', 'Top-up purpose group')" /></label>
          <label>{{ t('اولویت', 'Priority') }} <select v-model="topUp.priority"><option value="1">1</option><option value="2">2</option><option value="3">3</option></select></label>
          <label class="wide">{{ t('بابت', 'Purpose') }} <span class="tr-box">{{ t('ترمیم تنخواه گردان', 'Top-up') }} {{ fund.holderName }} – {{ t('صورت پرداخت شماره', 'statement no.') }} {{ num(current.number) }} {{ t('مورخ', 'of') }} {{ current.date }}</span></label>
          <label>{{ t('مبلغ و نحوهٔ پرداخت', 'Amount and method') }} <span class="tr-box num">{{ money(current.approvedTotal) }} – {{ fa ? recoveryNames[fund.recovery]?.[0] : recoveryNames[fund.recovery]?.[1] }}</span></label>
          <div class="tr-buttons wide3"><button type="button" :disabled="busy" @click="requestTopUp">{{ t('صدور درخواست وجه ترمیم', 'Issue the top-up request') }}</button></div>
        </template>
      </fieldset>
      <QuickAdd v-if="adding === 'requester'" :title="t('تعریف درخواست کنندهٔ جدید', 'New requester')"
                :note="t('همان فرم اطلاعات پایه ← «درخواست کنندگان وجوه»؛ در آنجا هم ثبت می‌شود.', 'The form of Basic Information → Requesters of funds; saved there too.')" @close="adding = ''">
        <RequesterForm :api-base="apiBase" :locale="locale" :token="token" @saved="added" @cancel="adding = ''" />
      </QuickAdd>
      <QuickAdd v-if="adding === 'beneficiary'" :title="t('تعریف ذینفع جدید', 'New beneficiary')"
                :note="t('همان فرم اطلاعات پایه ← «ذینفعان»؛ در آنجا هم ثبت می‌شود.', 'The form of Basic Information → Beneficiaries; saved there too.')" @close="adding = ''">
        <PartyForm :api-base="apiBase" :locale="locale" :token="token" :groups="{ isBeneficiary: true }" @saved="added" @cancel="adding = ''" />
      </QuickAdd>
    </template>

    <fieldset class="tr-block">
      <legend>{{ t(`صورت‌های پرداخت تنخواه سال ${num(year)}`, `Petty cash statements of ${year}`) }}</legend>
      <div class="tr-scroll">
        <table class="tr-table">
          <thead><tr><th>{{ t('شماره', 'No.') }}</th><th>{{ t('تاریخ', 'Date') }}</th><th>{{ t('دارنده', 'Holder') }}</th><th>{{ t('تعداد', 'Payments') }}</th>
            <th>{{ t('تایید شده', 'Approved') }}</th><th>{{ t('واخواهی', 'Not approved') }}</th><th>{{ t('وضعیت', 'State') }}</th><th>{{ t('سند', 'Voucher') }}</th><th>{{ t('درخواست ترمیم', 'Top-up') }}</th></tr></thead>
          <tbody>
            <tr v-for="s in statements" :key="s.id" :class="['clickable', { selected: current?.id === s.id }]" @click="open(s)">
              <td class="num">{{ num(s.number) }}</td><td class="num">{{ s.date }}</td><td>{{ s.holderName }}</td><td class="num">{{ num(s.lines.length) }}</td>
              <td class="num">{{ money(s.approvedTotal) }}</td><td class="num">{{ money(s.rejectedTotal) }}</td>
              <td><span :class="['tr-tag', s.state === 'Recorded' ? 'current' : 'later']">{{ s.state === 'Recorded' ? t('ثبت قطعی', 'Recorded') : t('پیش‌نویس', 'Draft') }}</span></td>
              <td>{{ s.voucherConfirmed ? t('تایید شده', 'Confirmed') : '—' }}</td>
              <td class="num">{{ s.replenishmentRequestNumber ? num(s.replenishmentRequestNumber) : '—' }}</td>
            </tr>
            <tr v-if="!statements.length"><td colspan="9" class="muted">{{ t('صورت پرداختی ثبت نشده است.', 'No statement yet.') }}</td></tr>
          </tbody>
        </table>
      </div>
    </fieldset>
    <PettyCashPrint v-if="printing && current" :api="api" :api-base="apiBase" :statement="current" :locale="locale" :account-name="L.accountName" />
  </div>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
<style scoped>
tr.above td { background: #fdecea; }
tr.above td:first-child { border-inline-start: 3px solid #b42318; }
tr.rejected td { color: #9aa5b1; }
.tr-red { color: #b42318; }
.tr-box.ok { background: #e6f4ea; color: #1e5631; }
.tr-topup { margin-top: .75rem; }
.tr-new-field { display: flex; flex-direction: column; gap: .15rem; min-width: 0; }
.tr-new-field .tr-link { align-self: flex-start; font-size: .8rem; padding: 0 .2rem; }
</style>
