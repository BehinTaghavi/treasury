<script setup lang="ts">
/**
 * The payment request form (new-version manual «ب-صدور درخواست وجه»), in two parts (owner, 29 Nov 2026):
 * 1. The requester fills in everything except «نحوه پرداخت» — requester, beneficiary and amount, purpose, remarks («توضیحات») and
 *    the scans — and presses «ثبت درخواست وجه». The request then waits in the treasurer's list «تعیین نحوه پرداخت».
 * 2. Below it, under «این قسمت توسط خزانه‌دار تکمیل می‌شود», the treasurer completes «نحوه پرداخت» and presses «ثبت نحوه پرداخت»; the
 *    request goes to the list of requests pending approval. In a small company the treasurer fills in both parts of a new form and
 *    presses «ثبت نحوه پرداخت» once.
 * Fields marked * in the manual are required (red frame). The requester's department and cost centre come from Basic Information; the
 * amount is also written in words; the receiving account (transfer) or card number (card to card) appears only for its payment method.
 * Opened with `editId` (or moved to with the arrows), it corrects a request that is not yet approved; a request returned to the requester
 * (QD4) shows the reason and is registered again with «ثبت دوباره درخواست وجه». A beneficiary not yet defined is added from here with
 * «ذینفع جدید» or F2 (QD3); «درخواست کنندهٔ جدید» or F2 in the requester's field (owner, 30 Nov 2026). Ctrl+Enter presses the button of the part being typed in.
 * Owner, 19 Nov 2026: with the payment method «ثبت انتقال (خرج چک)» the received cheque is chosen in place of «پرداخت از حساب بانکی» —
 * only cheques whose latest status is «ثبت صیادی شد» are offered — and its number, due date and the name of who gave it to the company
 * are shown; the amount of the request is the amount of the cheque.
 * Owner, 21 Nov 2026 (answer to Q82): with the payment method «نقل و انتقال بین بانک‌های شرکت» the request names two bank accounts of
 * the company — «حساب مبدأ (انتقال دهنده)» and «حساب مقصد (انتقال گیرنده)», both required — instead of a beneficiary and a purpose
 * group; the references and «ذینفعان اصلی دارد» are hidden with them.
 * Owner's answer to QJ1 (30 Nov 2026): both kinds are chosen by the treasurer in «نحوه پرداخت»; a transfer between the company's own
 * accounts is registered only by the treasurer, both parts at once («ثبت نحوه پرداخت» on a new form), keeps its kind and is not returned.
 * Owner's report no. 3 on the cloud treasury (30 Nov 2026):
 * - item 2: «خودم» at the end of the beneficiary row — the requester is also the beneficiary: the entry of the requester's own تفصیل is
 *   chosen, or, when there is none yet, the beneficiary form opens filled with it;
 * - items 4 and 5: «بانک به کارت» and «صندوق به کارت» under «کارت به کارت»; each card method pays the beneficiary's card (from Basic
 *   Information), card to card from one of the company's cards, bank to card from a bank account, cash desk to card from a cash desk;
 *   a transfer says how it is sent (Paya, Satna, Pol or an internal transfer of the same bank);
 * - item 3: when the beneficiary has no Sheba or card for the chosen method, F4 opens the beneficiary's form at its bank details;
 * - item 7: the bar at the top shows the request's number, date and state in every state («شماره ... پس از ثبت» on a new form).
 */
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue'
import { addJalaliDays, amountInWords, cardNumberHint, createApi, toPersianDigits, f2Target, formatAmount, normaliseJalali, parseAmount, searchKey, toLatinDigits, todayJalali, translate, type Locale, appendDictation } from '@treasury/ui-kit'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'
import ComboInput from '@treasury/ui-kit/ComboInput.vue'
import ShebaInput from '@treasury/ui-kit/ShebaInput.vue'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import RecordNav from '@treasury/ui-kit/RecordNav.vue'
import { CARD_METHODS, DESK_METHODS, methods, NO_ID, NORMAL_PRIORITY, OWN_TRANSFER, priorityNames, priorityText, stateNames, transferKinds, useLookups, type Purpose, type TransferableCheque } from './lookups'
import { ACCEPT, openFile, sizeText, uploadFile, type RequestFile } from './files'
import DateInput from '@treasury/ui-kit/DateInput.vue'
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'
import VoiceButton from '@treasury/ui-kit/VoiceButton.vue'
import QuickAdd from '@treasury/ui-kit/QuickAdd.vue'
import PartyForm from '@treasury/ui-kit/PartyForm.vue'
import RequesterForm from '@treasury/ui-kit/RequesterForm.vue'

interface View {
  id: string; number: number; date: string; requesterId: string; beneficiaryId: string; purposeGroupId: string; purpose: string
  reference1: string | null; reference2: string | null; amount: number; currency: string; method: string | null; priority: number
  transferAccount: string | null; cardNumber: string | null; payFromId: string | null; dueDate: string | null; departmentId: string | null
  hasMainBeneficiaries: boolean; attachments: number; note: string | null; version: number; files: RequestFile[] | null
  cheque: { instrumentId: string; number: string; dueDate: string | null; payerName: string; bankName: string | null } | null
  transferToAccountId: string | null; state: string; returnReason: string | null; transferKind?: string | null; sourceCard?: string | null
}

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; editId?: string | null; fiscalYear?: number
  focusPayment?: boolean }>(),
  { apiBase: '', locale: 'fa', token: undefined, editId: null, fiscalYear: undefined, focusPayment: false })
const emit = defineEmits<{ saved: [id: string]; closed: [] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const digits = (text: string) => (fa.value ? toPersianDigits(text) : text)
const L = useLookups(api)

/** A new form has no payment method: the treasurer chooses it in «نحوه پرداخت» (owner, 29 Nov 2026). */
const empty = () => ({
  date: todayJalali(), requesterId: '', beneficiaryId: '', hasMainBeneficiaries: false, priority: NORMAL_PRIORITY, amount: '', currency: 'IRR',
  purposeGroupId: '', purpose: '', ref1: '', ref2: '', method: '', transferAccount: '', cardNumber: '', payFromId: '',
  dueDate: '', departmentId: '', attachments: '0', note: '', chequeId: '', transferToId: '', transferKind: '', sourceCard: '', self: false,
})
const form = reactive(empty())
const editing = ref<{ number: number; date: string; version: number; state: string; returnReason: string | null } | null>(null)
/** The request on the form: `editId`, or the one the arrows moved to (owner's report of 28 Nov 2026, item 1). */
const currentId = ref<string | null>(props.editId)
/** Corrections are made until the request is approved (also while it waits for the treasurer or is returned); others are only shown. */
const correctable = (state: string) => state === 'Registered' || state === 'PendingApproval' || state === 'Returned'
const readOnly = computed(() => !!editing.value && !correctable(editing.value.state))
const returned = computed(() => editing.value?.state === 'Returned')
/** The request on the form is a transfer between the company's own accounts (registered as one; it keeps its kind, QJ1). */
const ownRequest = ref(false)
/**
 * «ذینفع جدید» (QD3) and «درخواست کنندهٔ جدید» (owner, 30 Nov 2026): the form of Basic Information opened over the request. F2 opens
 * the one of the field the cursor is in, the beneficiary's elsewhere on the form.
 */
const adding = ref<'' | 'beneficiary' | 'requester' | 'self' | 'bank'>('')
async function added(id: string) {
  const what = adding.value
  adding.value = ''
  await L.load()
  if (what === 'bank') {
    // F4 (report no. 3, item 3): the beneficiary's Sheba or card is now in Basic Information; the request takes it.
    fillFromBeneficiary(true)
    show('ok', t('اطلاعات بانکی ذینفع در اطلاعات پایه تکمیل شد.', "The beneficiary's bank details are completed in Basic Information."), 'payment')
  } else if (what === 'requester') {
    form.requesterId = id
    show('ok', t('درخواست کنندهٔ جدید ثبت و در درخواست انتخاب شد.', 'The new requester is saved and chosen on the request.'))
  } else {
    form.beneficiaryId = id
    form.self = what === 'self'
    show('ok', t('ذینفع جدید ثبت و در درخواست انتخاب شد.', 'The new beneficiary is saved and chosen on the request.'))
  }
}
/** The beneficiary entry for F4: the chosen beneficiary as Basic Information keeps it. */
const beneficiaryEntry = ref<Record<string, unknown> | null>(null)
async function openBankDetails() {
  if (!form.beneficiaryId || readOnly.value) return
  const r = await api.get<Record<string, unknown>[]>('/api/reference/beneficiaries?includeInactive=true')
  beneficiaryEntry.value = r.ok ? r.value.find(b => b.id === form.beneficiaryId) ?? null : null
  if (beneficiaryEntry.value) adding.value = 'bank'
}

/**
 * Report no. 3, item 2: «خودم» — the requester is the beneficiary. The entry of «ذینفعان» with the requester's own تفصیل is chosen; when
 * there is none, the beneficiary form opens filled with that تفصیل and the requester's name. Unticking it empties the beneficiary.
 */
async function toggleSelf(on: boolean) {
  form.self = on
  if (!on) { form.beneficiaryId = ''; return }
  const r = requester.value
  if (!r?.personDetailCode) {
    form.self = false
    return show('error', t('ابتدا درخواست کننده را انتخاب کنید؛ درخواست کننده‌ای بدون حساب تفصیل را نمی‌توان ذینفع کرد.', 'Choose the requester first; a requester without a detail account cannot be the beneficiary.'))
  }
  const own = L.beneficiaries.value.find(b => b.detailCode === r.personDetailCode && b.isActive)
  if (own) form.beneficiaryId = own.id
  else adding.value = 'self'
}
watch(() => form.requesterId, () => { if (form.self) void toggleSelf(true) })
/** The requester's part as loaded, to know whether «ثبت نحوه پرداخت» must save a correction first. */
let loadedRequest = ''
const paymentSection = ref<HTMLElement | null>(null)
/** Scans (report no. 4, item 12): already stored ones when correcting, chosen ones waiting to be sent with a new request. */
const storedFiles = ref<RequestFile[]>([])
const queued = ref<File[]>([])
function chooseFiles(e: Event) {
  const input = e.target as HTMLInputElement
  const chosen = Array.from(input.files ?? [])
  input.value = ''
  if (editing.value && currentId.value) void sendFiles(currentId.value, chosen)
  else queued.value.push(...chosen)
}
/** Sends scans one by one; each one changes the request's version. Returns the reasons of the refused ones. */
async function sendFiles(id: string, files: File[]): Promise<string[]> {
  const refused: string[] = []
  for (const f of files) {
    const version = editing.value?.version ?? 1
    const reason = await uploadFile(props.apiBase, props.token, id, version, f, props.locale)
    if (reason) refused.push(`${f.name}: ${reason}`)
    if (editing.value) await load(id)
    else if (!reason) currentVersion++
  }
  if (refused.length) show('error', refused.join('؛ '))
  return refused
}
let currentVersion = 1
/** A new request: its id is known only once it is saved; versions then count up from 1 with each scan. */
async function sendFilesForNew(id: string): Promise<string[]> {
  const refused: string[] = []
  for (const f of queued.value) {
    const reason = await uploadFile(props.apiBase, props.token, id, currentVersion, f, props.locale)
    if (reason) refused.push(`${f.name}: ${reason}`)
    else currentVersion++
  }
  return refused
}
async function removeStored(f: RequestFile) {
  if (!editing.value || !currentId.value) return
  const r = await api.post<string>(`/api/requests/payment-requests/${currentId.value}/files/${f.id}/delete`, { version: editing.value.version })
  if (!r.ok) return show('error', translate(r.code, props.locale))
  await load(currentId.value)
}
const purposes = ref<Purpose[]>([])
const transferKindChoices = computed<Choice[]>(() => transferKinds.map(k => ({ value: k.value, label: fa.value ? k.fa : k.en })))
const isCard = computed(() => CARD_METHODS.includes(form.method))
/** Card to card is paid from one of the company's cards: «account|card» of the bank accounts' cards in the request's currency. */
const companyCardChoices = computed<Choice[]>(() => L.bankAccounts.value
  .filter(a => a.isActive && a.currencyCode === form.currency)
  .flatMap(a => (a.cards ?? []).map(c => ({ value: `${a.id}|${c.number}`, label: cardText(c.number), hint: L.accountTitle(a) }))))
const companyCard = computed({
  get: () => (form.payFromId && form.sourceCard ? `${form.payFromId}|${form.sourceCard}` : ''),
  set: (v: string) => { const [id, card] = v ? v.split('|') : ['', '']; form.payFromId = id ?? ''; form.sourceCard = card ?? '' },
})
const cardText = (c: string | null | undefined) => (c ? c.replace(/(.{4})(?!$)/g, '$1-') : '')
/** What the method needs of the beneficiary and Basic Information lacks (F4 completes it, report no. 3, item 3). */
const missingBank = computed(() => {
  if (!form.beneficiaryId || isOwn.value) return ''
  const b = beneficiary.value
  if (isCard.value && !b?.cardNumber && !form.cardNumber.trim()) return t('شمارهٔ کارت ذینفع در اطلاعات پایه ثبت نشده است.', "The beneficiary's card number is not in Basic Information.")
  if (form.method === 'Transfer' && form.transferKind !== 'Internal' && !b?.sheba && !form.transferAccount.trim()) return t('شمارهٔ شبای ذینفع در اطلاعات پایه ثبت نشده است.', "The beneficiary's Sheba is not in Basic Information.")
  return ''
})
/** The beneficiary's Sheba (transfer) or card (card methods) is filled in from Basic Information; `force` replaces what is typed. */
function fillFromBeneficiary(force = false) {
  const b = beneficiary.value
  if (!b) return
  if (form.method === 'Transfer' && form.transferKind !== 'Internal' && b.sheba && (force || !form.transferAccount)) form.transferAccount = b.sheba
  if (isCard.value && b.cardNumber && (force || !form.cardNumber)) form.cardNumber = b.cardNumber
}
const stateName = (s: string) => (stateNames[s] ? (fa.value ? stateNames[s][0] : stateNames[s][1]) : s)

const requester = computed(() => L.requesters.value.find(r => r.id === form.requesterId))
const beneficiary = computed(() => L.beneficiaries.value.find(b => b.id === form.beneficiaryId))
const group = computed(() => L.groups.value.find(g => g.id === form.purposeGroupId))
const refTitle = (id: string | null | undefined) => L.references.value.find(r => r.id === id)?.name
const departmentName = (id: string | null | undefined) => L.departments.value.find(d => d.id === id)?.name ?? ''

const requesterChoices = computed<Choice[]>(() => L.requesters.value.filter(r => r.isActive || r.id === form.requesterId).map(r => ({ value: r.id, label: r.fullName, hint: r.personDetailCode ?? String(r.number) })))
const beneficiaryChoices = computed<Choice[]>(() => L.beneficiaries.value.filter(b => b.isActive || b.id === form.beneficiaryId).map(b => ({ value: b.id, label: b.legalName, hint: b.detailCode })))
const groupChoices = computed<Choice[]>(() => L.groups.value.filter(g => g.direction === 'Payment' && (g.isActive || g.id === form.purposeGroupId)).map(g => ({ value: g.id, label: g.name, hint: String(g.number) })))
const currencyChoices = computed<Choice[]>(() => L.currencies.value.filter(c => c.code).map(c => ({ value: c.code!, label: c.name, hint: c.code! })))
/**
 * Answer to QJ1: a new form offers every method; a request written for a beneficiary is never turned into a transfer between the
 * company's own accounts, and such a transfer keeps its kind.
 */
const methodChoices = computed<Choice[]>(() => methods
  .filter(m => (!editing.value ? true : ownRequest.value ? m.value === OWN_TRANSFER : m.value !== OWN_TRANSFER))
  .map(m => ({ value: m.value, label: fa.value ? m.fa : m.en })))
const priorityChoices = computed<Choice[]>(() => Object.keys(priorityNames).map(v => ({ value: v, label: priorityText(Number(v), fa.value) })))
const departmentChoices = computed<Choice[]>(() => L.departments.value.filter(d => d.isActive).map(d => ({ value: d.id, label: d.name })))
/** Cash and cash desk to card are paid from a cash desk, everything else from a bank account, in the request's currency. */
const payFromChoices = computed<Choice[]>(() => DESK_METHODS.includes(form.method)
  ? L.desks.value.filter(d => d.isActive && d.currencyCode === form.currency).map(d => ({ value: d.id, label: d.name }))
  : L.bankAccounts.value.filter(a => a.isActive && a.currencyCode === form.currency).map(a => ({ value: a.id, label: L.accountTitle(a) })))

// ---- «نقل و انتقال بین بانک‌های شرکت» (answer to Q82): two bank accounts of the company instead of a beneficiary ----
const isOwn = computed(() => form.method === OWN_TRANSFER || ownRequest.value)
/** On a new form an own-account transfer is registered only with both parts at once (QJ1): «ثبت درخواست وجه» alone is not offered. */
const ownNew = computed(() => isOwn.value && !editing.value)
/** The receiving account: another bank account of the company in the request's currency. */
const transferToChoices = computed<Choice[]>(() => L.bankAccounts.value
  .filter(a => (a.isActive || a.id === form.transferToId) && a.currencyCode === form.currency && a.id !== form.payFromId)
  .map(a => ({ value: a.id, label: L.accountTitle(a), muted: !a.isActive })))
watch(() => [form.method, form.currency, form.payFromId], () => {
  if (form.transferToId && (!isOwn.value || !transferToChoices.value.some(c => c.value === form.transferToId))) form.transferToId = ''
})

// ---- «ثبت انتقال (خرج چک)»: the received cheques that are «ثبت صیادی شد» ----
const isTransfer = computed(() => form.method === 'ChequeTransfer')
const cheques = ref<TransferableCheque[]>([])
const chequesLoaded = ref(false)
async function loadCheques() {
  const r = await api.get<TransferableCheque[]>('/api/cashflow/instruments/received?state=SayadRegistered')
  // A cheque of a transfer between the company's own bank accounts (owner's report no. 7) is not handed on to a beneficiary: it goes
  // to its destination bank. cashflow-svc does not offer «ثبت انتقال» on it; it is left out here by its mark too.
  if (r.ok) cheques.value = r.value.filter(c => c.kind.endsWith('Cheque') && c.allowedActions.includes('Endorse') && !c.details?.transferId)
  else show('error', translate(r.code, props.locale), 'payment')
  chequesLoaded.value = true
}
const cheque = computed(() => cheques.value.find(c => c.id === form.chequeId))
/** The cheque number first (it is what the list box shows once chosen), then bank, giver, amount and due date. */
const chequeChoices = computed<Choice[]>(() => cheques.value.map(c => ({
  value: c.id, hint: c.number ?? '',
  label: `${c.bankName ?? ''} – ${c.counterparty} – ${formatAmount(c.amount, props.locale)}${c.currency === 'IRR' ? '' : ' ' + c.currency} – ${t('سررسید', 'due')} ${c.dueDate ?? ''}`,
})))
watch(isTransfer, on => { if (on && !chequesLoaded.value) void loadCheques() }, { immediate: true })
// "The amount of the cheque is the amount of the request": the amount and currency follow the chosen cheque.
watch(cheque, c => { if (c && isTransfer.value) Object.assign(form, { amount: String(c.amount), currency: c.currency }) })

const amount = computed(() => parseAmount(form.amount))
const currencyName = computed(() => L.currencies.value.find(c => c.code === form.currency)?.name ?? form.currency)
const words = computed(() => (amount.value ? `${amountInWords(amount.value)} ${currencyName.value}` : ''))

watch(() => form.purposeGroupId, async id => {
  purposes.value = []
  if (!id) return
  const r = await api.get<Purpose[]>(`/api/reference/purposes?groupId=${id}`)
  if (r.ok) purposes.value = r.value
})
// Transfer: the beneficiary's Sheba is offered (manual: «انتقال به حساب بانکی»); a card method: the beneficiary's card (report no. 3,
// item 5: «شماره حساب ذینفع هم باید شماره کارت او باشد»). The account paid from must fit the new method.
watch(() => [form.method, form.beneficiaryId, form.transferKind], () => fillFromBeneficiary())
watch(() => form.method, m => { if (m !== 'CardToCard') form.sourceCard = '' })
watch(() => [form.method, form.currency], () => { if (form.payFromId && !payFromChoices.value.some(c => c.value === form.payFromId)) form.payFromId = '' })

const saving = ref(false)
/** Shown under the button that was pressed: the requester's part or «نحوه پرداخت». */
const message = ref<{ kind: 'error' | 'ok'; text: string; at: 'request' | 'payment' } | null>(null)
const show = (kind: 'error' | 'ok', text: string, at: 'request' | 'payment' = 'request') => { message.value = { kind, text, at } }

async function load(id: string) {
  const r = await api.get<View>(`/api/requests/payment-requests/${id}`)
  if (!r.ok) return show('error', translate(r.code, props.locale))
  const v = r.value
  // A request for a transfer between the company's accounts has no beneficiary and no purpose group of Basic Information.
  const own = v.transferToAccountId != null || v.method === OWN_TRANSFER
  ownRequest.value = own
  Object.assign(form, {
    date: v.date, requesterId: v.requesterId, beneficiaryId: own ? '' : v.beneficiaryId, hasMainBeneficiaries: v.hasMainBeneficiaries, priority: String(v.priority),
    amount: String(v.amount), currency: v.currency, purposeGroupId: own ? '' : v.purposeGroupId, purpose: v.purpose, ref1: v.reference1 ?? '', ref2: v.reference2 ?? '',
    method: v.method ?? '', transferAccount: v.transferAccount ?? '', cardNumber: v.cardNumber ?? '', payFromId: v.payFromId ?? '', dueDate: v.dueDate ?? '',
    departmentId: v.departmentId ?? '', attachments: String(v.attachments), note: v.note ?? '', chequeId: v.cheque?.instrumentId ?? '',
    transferToId: v.transferToAccountId ?? '', transferKind: v.transferKind ?? '', sourceCard: v.sourceCard ?? '', self: false,
  })
  editing.value = { number: v.number, date: v.date, version: v.version, state: v.state, returnReason: v.returnReason }
  storedFiles.value = v.files ?? []
  loadedRequest = JSON.stringify(requestInput(true))
}

/** A purpose typed here that the group does not list yet is added to it (decision of 13 Nov 2026). */
async function addPurposeIfNew(at: 'request' | 'payment'): Promise<boolean> {
  const name = form.purpose.trim()
  if (!name || !form.purposeGroupId || isOwn.value || purposes.value.some(p => searchKey(p.name) === searchKey(name))) return true
  const r = await api.post<string>('/api/reference/purposes', { groupId: form.purposeGroupId, name })
  if (!r.ok && r.code === 'Purpose.NameTaken') return true
  if (!r.ok) { show('error', translate(r.code, props.locale), at); return false }
  purposes.value.push({ id: r.value, groupId: form.purposeGroupId, name, isActive: true })
  return true
}

/** The requester's part as the API takes it; null (with the reason shown) when something required is missing. */
function requestInput(quiet = false, at: 'request' | 'payment' = 'request') {
  const fail = (code: string) => { if (!quiet) show('error', translate(code, props.locale), at); return null }
  const own = isOwn.value
  const date = normaliseJalali(form.date)
  if (!date) return fail('FiscalDate.Invalid')
  if (!form.requesterId) return fail('PaymentRequest.RequesterRequired')
  if (!own && !form.beneficiaryId) return fail('PaymentRequest.BeneficiaryRequired')
  if (!amount.value) return fail('PaymentRequest.AmountRequired')
  if (!own && !form.purposeGroupId) return fail('PaymentRequest.PurposeGroupRequired')
  if (!form.purpose.trim()) return fail('PaymentRequest.PurposeRequired')
  return {
    date, requesterId: form.requesterId, beneficiaryId: own ? NO_ID : form.beneficiaryId, purposeGroupId: own ? NO_ID : form.purposeGroupId,
    purpose: form.purpose.trim(), amount: amount.value, currency: form.currency, priority: Number(form.priority),
    reference1: own ? null : form.ref1 || null, reference2: own ? null : form.ref2 || null, departmentId: form.departmentId || null,
    hasMainBeneficiaries: !own && form.hasMainBeneficiaries, attachments: Number(toLatinDigits(form.attachments) || 0), note: form.note.trim() || null,
  }
}

/** «نحوه پرداخت» as the API takes it; null (with the reason shown) when it is not complete. */
function paymentInput() {
  const fail = (code: string) => { show('error', translate(code, props.locale), 'payment'); return null }
  if (!form.method) return fail('PaymentRequest.MethodRequired')
  if (form.dueDate && !normaliseJalali(form.dueDate)) return fail('FiscalDate.Invalid')
  const own = form.method === OWN_TRANSFER
  if (own && !form.payFromId) return fail('PaymentRequest.TransferFromRequired')
  if (own && !form.transferToId) return fail('PaymentRequest.TransferToRequired')
  if (isTransfer.value && !form.chequeId) return fail('PaymentRequest.ChequeRequired')
  if (form.method === 'Transfer' && !form.transferKind) return fail('PaymentRequest.TransferKindRequired')
  const toCard = isCard.value
  return {
    method: form.method, transferAccount: form.method === 'Transfer' ? toLatinDigits(form.transferAccount.trim()) || null : null,
    cardNumber: toCard ? toLatinDigits(form.cardNumber.trim()) || null : null,
    payFromId: isTransfer.value ? null : form.payFromId || null, dueDate: !isTransfer.value && !toCard && form.dueDate ? normaliseJalali(form.dueDate) : null,
    chequeId: isTransfer.value ? form.chequeId : null, transferToAccountId: own ? form.transferToId : null,
    transferKind: form.method === 'Transfer' ? form.transferKind : null, sourceCard: form.method === 'CardToCard' ? form.sourceCard || null : null,
  }
}

/** A new request is saved, its scans sent, the result shown and the form emptied for the next one (requester and date stay). */
async function registerNew(input: object, payment: object | null) {
  const at = payment ? 'payment' : 'request'
  const r = await api.post<string>('/api/requests/payment-requests', { input, payment })
  if (!r.ok) return show('error', translate(r.code, props.locale), at)
  currentVersion = 1
  const sent = queued.value.length ? await sendFilesForNew(r.value) : []
  const v = await api.get<View>(`/api/requests/payment-requests/${r.value}`)
  const no = v.ok ? num(v.value.number) : ''
  // Owner's report of 28 Nov 2026, item 12: say where the request is now, so it is looked for in the right list.
  const saved = payment
    ? t(`درخواست وجه شمارهٔ ${no} با نحوهٔ پرداخت ثبت شد و به فهرست «در حال تایید» رفت.`, `Payment request no. ${no} saved with its payment method; it is now pending approval.`)
    : t(`درخواست وجه شمارهٔ ${no} ثبت شد و در فهرست «تعیین نحوه پرداخت» در اختیار خزانه‌دار قرار گرفت.`, `Payment request no. ${no} saved; it waits for the treasurer to set the payment method.`)
  if (sent.length) show('error', `${saved} ${t('الصاق نشد', 'Not attached')}: ${sent.join('؛ ')}`, at)
  else show('ok', saved + (v.ok && v.value.files?.length ? t(` ${num(v.value.files.length)} تصویر ضمیمه الصاق شد.`, ` ${v.value.files.length} scan(s) attached.`) : ''), at)
  queued.value = []
  Object.assign(form, { ...empty(), requesterId: form.requesterId, date: form.date })
  chequesLoaded.value = false
  await loadDateDefaults()
  await loadRecords()
  emit('saved', r.value)
}

/** «ثبت درخواست وجه» (or «ذخیرهٔ اصلاح» / «ثبت دوباره درخواست وجه»): the requester's part only. */
async function saveRequest() {
  if (readOnly.value) return
  message.value = null
  // Answer to QJ1: a new transfer between the company's own accounts is registered with «ثبت نحوه پرداخت» (both parts at once).
  if (ownNew.value) return show('error', translate('PaymentRequest.OwnTransferOnlyAtRegistration', props.locale))
  const input = requestInput()
  if (!input) return
  saving.value = true
  try {
    if (!(await addPurposeIfNew('request'))) return
    if (!editing.value || !currentId.value) return await registerNew(input, null)
    const r = await api.put<string>(`/api/requests/payment-requests/${currentId.value}`, { input, version: editing.value.version })
    if (!r.ok) return show('error', translate(r.code, props.locale))
    show('ok', returned.value
      ? t(`درخواست شمارهٔ ${num(editing.value.number)} اصلاح و دوباره ثبت شد و در فهرست «تعیین نحوه پرداخت» در اختیار خزانه‌دار قرار گرفت.`,
        `Request no. ${editing.value.number} corrected and registered again; it waits for the treasurer.`)
      : t(`درخواست شمارهٔ ${num(editing.value.number)} اصلاح شد.`, `Request no. ${editing.value.number} corrected.`))
    await load(r.value)
    emit('saved', r.value)
  } finally {
    saving.value = false
  }
}

/**
 * «ثبت نحوه پرداخت»: on a new form both parts are registered together (a small company, owner 29 Nov 2026; always for a transfer between
 * the company's own accounts, QJ1); on a registered request a correction of the requester's part is saved first, then the payment method.
 * The request then waits for approval.
 */
async function savePayment() {
  if (readOnly.value) return
  message.value = null
  const input = requestInput(false, 'payment')
  const payment = input && paymentInput()
  if (!input || !payment) return
  saving.value = true
  try {
    if (!(await addPurposeIfNew('payment'))) return
    if (!editing.value || !currentId.value) return await registerNew(input, payment)
    const id = currentId.value
    // A returned request is registered again first (its correction), then its payment method is set.
    if (returned.value || JSON.stringify(input) !== loadedRequest) {
      const c = await api.put<string>(`/api/requests/payment-requests/${id}`, { input, version: editing.value.version })
      if (!c.ok) return show('error', translate(c.code, props.locale), 'payment')
      await load(id)
    }
    const r = await api.post<string>(`/api/requests/payment-requests/${id}/payment-method`, { payment, version: editing.value!.version })
    if (!r.ok) return show('error', translate(r.code, props.locale), 'payment')
    show('ok', t(`نحوهٔ پرداخت درخواست شمارهٔ ${num(editing.value!.number)} ثبت شد و درخواست به فهرست «در حال تایید» رفت.`,
      `The payment method of request no. ${editing.value!.number} is saved; the request is now pending approval.`), 'payment')
    await load(id)
    emit('saved', id)
  } finally {
    saving.value = false
  }
}

function onKey(e: KeyboardEvent) {
  if (e.key === 'F4') { e.preventDefault(); void openBankDetails(); return }
  const f2 = f2Target(e, isOwn.value ? null : 'beneficiary')
  if (e.key === 'F2') { e.preventDefault(); if (!readOnly.value && f2) adding.value = f2 as 'beneficiary' | 'requester'; return }
  if (e.key !== 'Enter' || !e.ctrlKey) return
  e.preventDefault()
  if (ownNew.value || paymentSection.value?.contains(e.target as Node)) void savePayment()
  else void saveRequest()
}

/**
 * Owner's report of 28 Nov 2026, item 8: a new request starts at the date of the latest request (today when the year has none) and
 * may be moved forward up to today, not back; the calendar greys out the other days and the server checks it.
 */
const dates = ref<{ today: string; lastDate: string | null } | null>(null)
async function loadDateDefaults() {
  const r = await api.get<{ today: string; lastDate: string | null }>('/api/requests/payment-requests/date-defaults')
  if (!r.ok) return
  dates.value = r.value
  if (!editing.value) form.date = r.value.lastDate ?? r.value.today
}
const minDate = computed(() => (editing.value ? null : dates.value?.lastDate ?? null))
const maxDate = computed(() => dates.value?.today ?? null)

/**
 * Owner's report no. 2 on the cloud treasury (29 Nov 2026), item 1: a current cheque is due today or tomorrow, a post-dated cheque
 * after tomorrow. The calendar greys out the other days; the server checks it (PaymentRequest.CurrentChequeDueDate / PostDatedChequeDueDate).
 */
const serverToday = computed(() => dates.value?.today ?? todayJalali())
const dueMin = computed(() => (form.method === 'CurrentCheque' ? serverToday.value
  : form.method === 'PostDatedCheque' ? addJalaliDays(serverToday.value, 2) : null))
const dueMax = computed(() => (form.method === 'CurrentCheque' ? addJalaliDays(serverToday.value, 1) : null))
const dueHint = computed(() => (form.method === 'CurrentCheque' ? t('امروز یا فردا', 'today or tomorrow')
  : form.method === 'PostDatedCheque' ? t(`از ${dueMin.value ?? ''} به بعد`, `from ${dueMin.value ?? ''} on`) : ''))

/**
 * Owner's report of 28 Nov 2026, item 1: arrows at the top move through the year's requests in number order. A request not yet
 * approved opens for correction; an approved, paid or cancelled one is only shown. «جدید» goes back to an empty form.
 */
const records = ref<{ id: string; number: number }[]>([])
const position = computed(() => { const i = records.value.findIndex(r => r.id === currentId.value); return i < 0 ? null : i })
const navLabel = computed(() => (editing.value && position.value !== null
  ? t(`درخواست شمارهٔ ${editing.value.number.toLocaleString('fa-IR')} (${(position.value + 1).toLocaleString('fa-IR')} از ${records.value.length.toLocaleString('fa-IR')})`,
    `Request no. ${editing.value.number} (${position.value + 1} of ${records.value.length})`) : ''))
async function loadRecords() {
  const year = props.fiscalYear ?? Number((dates.value?.today ?? todayJalali()).slice(0, 4))
  const r = await api.get<{ id: string; number: number }[]>(`/api/requests/payment-requests?year=${year}`)
  records.value = r.ok ? r.value.map(x => ({ id: x.id, number: x.number })).sort((a, b) => a.number - b.number) : []
}
async function goTo(i: number) {
  const rec = records.value[i]
  if (!rec) return
  message.value = null
  queued.value = []
  currentId.value = rec.id
  await load(rec.id)
}
async function startNew() {
  message.value = null
  currentId.value = null
  editing.value = null
  ownRequest.value = false
  storedFiles.value = []
  queued.value = []
  loadedRequest = ''
  Object.assign(form, { ...empty(), requesterId: form.requesterId })
  await loadDateDefaults()
}
defineExpose({ loadRecords })

onMounted(async () => {
  await L.load()
  if (props.editId) await load(props.editId)
  await loadDateDefaults()
  await loadRecords()
  if (props.focusPayment) {
    await nextTick()
    paymentSection.value?.scrollIntoView({ block: 'start', behavior: 'smooth' })
  }
})
</script>

<template>
  <form class="tr-form" @keydown="onKey" @submit.prevent="saveRequest">
    <!-- Report no. 3 on the cloud treasury, item 7: number, date and state of the request, in every state, at the top (stays in view). -->
    <div class="tr-head" role="status">
      <template v-if="editing">
        <span>{{ t('درخواست وجه شمارهٔ', 'Payment request no.') }} <strong class="num">{{ num(editing.number) }}</strong></span>
        <span>{{ t('تاریخ', 'Date') }} <strong class="num" dir="ltr">{{ digits(editing.date) }}</strong></span>
        <span :class="['tr-state', editing.state]">{{ stateName(editing.state) }}</span>
      </template>
      <template v-else>
        <span>{{ t('درخواست وجه جدید', 'New payment request') }} <small>{{ t('(شماره پس از ثبت داده می‌شود)', '(numbered when saved)') }}</small></span>
        <span>{{ t('تاریخ', 'Date') }} <strong class="num" dir="ltr">{{ digits(form.date) }}</strong></span>
        <span class="tr-state New">{{ t('در دست تکمیل', 'Being filled in') }}</span>
      </template>
    </div>
    <RecordNav :position="position" :count="records.length" :label="navLabel" :locale="locale" @go="goTo" @new="startNew" />
    <p v-if="readOnly && editing" class="tr-msg error">{{ t(`درخواست شمارهٔ ${num(editing.number)} در وضعیت «${stateName(editing.state)}» است و فقط نمایش داده می‌شود؛ برای اصلاح، ابتدا تایید آن را در فهرست بردارید.`,
      `Request no. ${editing.number} is ${stateName(editing.state)} and is shown read-only; to correct it, withdraw its approval in the list first.`) }}</p>
    <p v-else-if="editing" class="tr-msg ok">{{ t(`اصلاح درخواست شمارهٔ ${num(editing.number)}`, `Correcting request no. ${editing.number}`) }} – {{ stateName(editing.state) }}</p>
    <p v-if="returned" class="tr-msg warning" role="alert">
      {{ t('خزانه‌دار این درخواست را عودت داده است. علت:', 'The treasurer returned this request. Reason:') }} <strong>{{ editing?.returnReason }}</strong>
      {{ t('پس از اصلاح، «ثبت دوباره درخواست وجه» را بزنید.', 'Correct it and press "Register the request again".') }}
    </p>
    <fieldset :disabled="readOnly">
      <legend>{{ t('درخواست کننده', 'Requester') }}</legend>
      <div class="wide tr-with-button" data-f2="requester">
        <label>{{ t('نام درخواست کننده', 'Requester') }}
          <SearchSelect v-model="form.requesterId" :options="requesterChoices" required :aria-label="t('درخواست کننده', 'Requester')"
                        :none-text="t('درخواست کننده‌ای پیدا نشد؛ با «درخواست کنندهٔ جدید» یا کلید F2 تعریف کنید', 'Not found; add it with New requester or F2')" />
        </label>
        <button type="button" class="tr-secondary" :title="t('تعریف درخواست کننده‌ای که هنوز در اطلاعات پایه نیست (کلید F2 در همین فیلد)', 'Define a requester not yet in Basic Information (F2 in this field)')"
                @click="adding = 'requester'">{{ t('درخواست کنندهٔ جدید (F2)', 'New requester (F2)') }}</button>
      </div>
      <label>{{ t('واحد درخواست کننده', 'Department') }} <input class="ro" :value="departmentName(requester?.departmentId)" readonly /></label>
      <label>{{ t('مرکز هزینه', 'Cost centre') }} <input class="ro" :value="requester?.costCenterCode ?? ''" readonly dir="ltr" /></label>
      <label class="req">{{ t('تاریخ درخواست', 'Date') }} <DateInput v-model="form.date" placeholder="1405/08/24" :min="minDate" :max="maxDate" :locale="locale" /></label>
      <label>{{ t('اولویت', 'Priority') }}
        <SearchSelect v-model="form.priority" :options="priorityChoices" required :aria-label="t('اولویت', 'Priority')" />
      </label>
    </fieldset>

    <fieldset :disabled="readOnly">
      <legend>{{ isOwn ? t('مبلغ', 'Amount') : t('ذینفع و مبلغ', 'Beneficiary and amount') }}</legend>
      <template v-if="!isOwn">
        <div class="wide tr-with-button" data-f2="beneficiary">
          <label>{{ t('ذینفع', 'Beneficiary') }}
            <SearchSelect v-model="form.beneficiaryId" :options="beneficiaryChoices" required :aria-label="t('ذینفع', 'Beneficiary')"
                          :none-text="t('ذینفعی پیدا نشد؛ با «ذینفع جدید» یا کلید F2 تعریف کنید', 'Not found; add it with New beneficiary or F2')" />
          </label>
          <button type="button" class="tr-secondary" :title="t('تعریف ذینفعی که هنوز در اطلاعات پایه نیست (کلید F2)', 'Define a beneficiary not yet in Basic Information (F2)')"
                  @click="adding = 'beneficiary'">{{ t('ذینفع جدید (F2)', 'New beneficiary (F2)') }}</button>
          <!-- Report no. 3, item 2: «خودم» at the end of the beneficiary row. -->
          <label class="tr-check tr-self" :title="t('درخواست کننده خودش ذینفع است', 'The requester is the beneficiary')">
            <input type="checkbox" :checked="form.self" @change="toggleSelf(($event.target as HTMLInputElement).checked)" /> {{ t('خودم', 'Myself') }}
          </label>
        </div>
        <label class="tr-check"><input v-model="form.hasMainBeneficiaries" type="checkbox" /> {{ t('پرداخت جمعی دارد (ذینفعان اصلی دارد)', 'Paid on to main beneficiaries') }}</label>
      </template>
      <!-- «ثبت انتقال (خرج چک)»: the amount and currency are the cheque's (owner, 19 Nov 2026). -->
      <label v-if="isTransfer" class="req">{{ t('مبلغ (برابر مبلغ چک)', 'Amount (the cheque\'s)') }}
        <input class="ro" :value="amount ? formatAmount(amount, locale) : ''" readonly dir="ltr" :placeholder="t('چک را در «نحوهٔ پرداخت» انتخاب کنید', 'Choose the cheque below')" />
        <small v-if="words" class="muted">{{ words }}</small>
      </label>
      <label v-else class="req">{{ t('مبلغ', 'Amount') }} <AmountInput v-model="form.amount" :decimals="form.currency === 'IRR' ? 0 : 2" :unit="currencyName" /></label>
      <label v-if="isTransfer">{{ t('ارز', 'Currency') }} <input class="ro" :value="currencyName" readonly /></label>
      <label v-else>{{ t('ارز', 'Currency') }}
        <SearchSelect v-model="form.currency" :options="currencyChoices" required :aria-label="t('ارز', 'Currency')" />
      </label>
    </fieldset>

    <fieldset :disabled="readOnly">
      <legend>{{ t('بابت', 'Purpose') }}</legend>
      <!-- A transfer between the company's accounts has no purpose group; its purpose is written as it is. -->
      <label v-if="isOwn" class="wide req">{{ t('بابت (شرح نقل و انتقال)', 'Purpose of the transfer') }}
        <VoiceInput v-model="form.purpose" maxlength="150" :placeholder="t('مثلاً: تأمین موجودی حساب …', 'e.g. to fund account …')" :locale="locale" />
      </label>
      <label v-if="!isOwn">{{ t('گروه بابت', 'Purpose group') }}
        <SearchSelect v-model="form.purposeGroupId" :options="groupChoices" required :aria-label="t('گروه بابت', 'Purpose group')"
                      :none-text="t('گروه بابت پرداختی تعریف نشده است', 'No payment purpose group')" />
      </label>
      <label v-if="!isOwn" class="wide req">{{ t('بابت', 'Purpose') }}
        <!-- The accounting system's microphone beside «بابت» (owner, 29 Nov 2026): what is said is added to the purpose. -->
        <span class="tr-voice-row">
          <ComboInput v-model="form.purpose" :options="purposes.filter(x => x.isActive).map(x => x.name)" required :maxlength="150" :aria-label="t('بابت', 'Purpose')"
                      :placeholder="t('از فهرست انتخاب کنید، آن را تغییر دهید یا بنویسید', 'Choose from the list, change it, or type')"
                      :none-text="form.purposeGroupId ? t('این گروه هنوز بابتی ندارد؛ بابت را بنویسید', 'No purpose in this group yet; type one') : t('ابتدا گروه بابت را انتخاب کنید', 'Choose the purpose group first')"
                      :new-hint="form.purposeGroupId ? t('بابت تازه: با ثبت درخواست به فهرست بابت‌های این گروه اضافه می‌شود.', 'New purpose: saving the request adds it to this group\'s list.') : ''" />
          <VoiceButton :locale="locale" @text="s => (form.purpose = appendDictation(form.purpose, s))" />
        </span>
      </label>
      <label v-if="!isOwn && group?.reference1Id">{{ refTitle(group.reference1Id) ?? t('عطف ۱', 'Reference 1') }} <input v-model="form.ref1" /></label>
      <label v-if="!isOwn && group?.reference2Id">{{ refTitle(group.reference2Id) ?? t('عطف ۲', 'Reference 2') }} <input v-model="form.ref2" /></label>
      <!-- Owner's report no. 4, item 11: titled «واحد سازمانی درخواست کننده». -->
      <label v-if="departmentChoices.length">{{ t('واحد سازمانی درخواست کننده', 'Requesting department') }}
        <SearchSelect v-model="form.departmentId" :options="departmentChoices" :empty-label="t('— ندارد —', '— none —')" :aria-label="t('واحد سازمانی درخواست کننده', 'Requesting department')" />
      </label>
    </fieldset>

    <!-- Owner, 29 Nov 2026: the requester writes his remarks («ملاحظات و توضیحات») here. -->
    <fieldset :disabled="readOnly">
      <legend>{{ t('ملاحظات و توضیحات', 'Remarks') }}</legend>
      <label class="full">{{ t('توضیحات', 'Note') }} <VoiceInput v-model="form.note" maxlength="500" :locale="locale" /></label>
      <label>{{ t('تعداد ضمائم', 'Attachments') }} <input v-model="form.attachments" inputmode="numeric" dir="ltr" /></label>
    </fieldset>

    <fieldset :disabled="readOnly">
      <legend>{{ t('تصویر اسکن ضمائم', 'Scanned attachments') }}</legend>
      <label class="full">{{ t('افزودن فایل (PDF، JPG یا PNG، حداکثر ۵ مگابایت)', 'Add files (PDF, JPG or PNG, up to 5 MB)') }}
        <input type="file" :accept="ACCEPT" multiple @change="chooseFiles" />
      </label>
      <ul v-if="storedFiles.length || queued.length" class="tr-files full">
        <li v-for="f in storedFiles" :key="f.id">
          <button type="button" class="tr-link" @click="openFile(apiBase, token, currentId!, f.id)">{{ f.fileName }}</button>
          <span class="muted small">{{ sizeText(f.size, fa) }}</span>
          <button v-if="!readOnly" type="button" class="tr-link danger" @click="removeStored(f)">{{ t('حذف', 'Remove') }}</button>
        </li>
        <li v-for="(f, i) in queued" :key="'q' + i">
          {{ f.name }} <span class="muted small">{{ sizeText(f.size, fa) }} – {{ t('پس از ثبت الصاق می‌شود', 'sent when the request is saved') }}</span>
          <button type="button" class="tr-link danger" @click="queued.splice(i, 1)">{{ t('حذف', 'Remove') }}</button>
        </li>
      </ul>
    </fieldset>

    <!-- «دگمه ثبت درخواست وجه در بالای نوار نحوه پرداخت» (owner, 29 Nov 2026). -->
    <p v-if="ownNew" class="tr-own-note">
      {{ t('نقل و انتقال بین دو حساب بانکی خود شرکت را خزانه‌دار یک‌جا ثبت می‌کند: حساب مبدأ و مقصد را در «نحوهٔ پرداخت» انتخاب کنید و «ثبت نحوه پرداخت» را بزنید. پس از تایید، خزانه‌داری آن را در «پرداخت‌ها» با انتقال الکترونیکی یا چک صیادی انجام می‌دهد.',
        "A transfer between two of the company's own bank accounts is registered by the treasurer in one go: choose the source and the destination account under \"How to pay\" and press \"Save payment method\". Once approved, treasury carries it out under Payments by an electronic transfer or a Sayad cheque.") }}
    </p>
    <div class="tr-buttons">
      <button v-if="!readOnly && !ownNew" type="submit" :disabled="saving">{{ returned ? t('ثبت دوباره درخواست وجه (Ctrl+Enter)', 'Register the request again (Ctrl+Enter)')
        : editing ? t('ذخیرهٔ اصلاح (Ctrl+Enter)', 'Save correction (Ctrl+Enter)') : t('ثبت درخواست وجه (Ctrl+Enter)', 'Save payment request (Ctrl+Enter)') }}</button>
      <button v-if="editId" type="button" class="tr-secondary" @click="emit('closed')">{{ t('بازگشت به فهرست', 'Back to the list') }}</button>
    </div>
    <p v-if="message?.at === 'request'" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

    <section ref="paymentSection" class="tr-payment" :aria-label="t('نحوهٔ پرداخت', 'How to pay')">
      <p class="tr-treasurer">{{ t('این قسمت توسط خزانه‌دار تکمیل می‌شود.', 'This part is completed by the treasurer.') }}</p>
      <h3 class="tr-bar">{{ t('نحوهٔ پرداخت', 'How to pay') }}</h3>
      <fieldset :disabled="readOnly">
        <label class="wide">{{ t('نوع پرداخت', 'Payment method') }}
          <SearchSelect v-model="form.method" :options="methodChoices" :empty-label="t('— انتخاب کنید —', '— choose —')" :aria-label="t('نوع پرداخت', 'Payment method')" />
        </label>
        <!-- Report no. 3, item 5: how the transfer is sent; Paya, Satna and Pol go to a Sheba, an internal transfer to an account of the same bank. -->
        <label v-if="form.method === 'Transfer'" class="req">{{ t('نوع انتقال', 'Kind of transfer') }}
          <SearchSelect v-model="form.transferKind" :options="transferKindChoices" required :aria-label="t('نوع انتقال', 'Kind of transfer')" />
        </label>
        <label v-if="form.method === 'Transfer' && form.transferKind === 'Internal'" class="wide req">{{ t('انتقال به شماره حساب (همان بانک)', 'To account number (same bank)') }}
          <input v-model="form.transferAccount" dir="ltr" maxlength="34" />
        </label>
        <label v-else-if="form.method === 'Transfer'" class="wide req">{{ t('انتقال به حساب بانکی (شبا)', 'Transfer to account (Sheba)') }}
          <!-- Owner's report no. 6, item 16: «IR» is fixed in the box; the 24 digits are typed after it. -->
          <ShebaInput v-model="form.transferAccount" :locale="locale" :aria-label="t('شماره شبا', 'Sheba')" />
        </label>
        <!-- Report no. 3, item 5: card to card from one of the company's cards; bank to card from a bank account; cash desk to card from a cash desk. -->
        <label v-if="form.method === 'CardToCard'" class="wide">{{ t('پرداخت از کارت بانکی شرکت', "Pay from the company's card") }}
          <SearchSelect v-model="companyCard" :options="companyCardChoices" :empty-label="t('— هنگام پرداخت تعیین می‌شود —', '— decided at payment —')"
                        :aria-label="t('کارت بانکی شرکت', 'Company card')" :none-text="t('برای حساب‌های بانکی شرکت کارتی ثبت نشده است (اطلاعات پایه ← حساب‌های بانکی)', 'No company card on the bank accounts (Basic Information → Bank accounts)')" />
        </label>
        <label v-if="isCard" class="req">{{ t('انتقال به شماره کارت ذینفع', "To the beneficiary's card") }}
          <input v-model="form.cardNumber" dir="ltr" maxlength="19" inputmode="numeric" />
          <small v-if="cardNumberHint(form.cardNumber, locale)" :class="cardNumberHint(form.cardNumber, locale)!.bad ? 'tr-card-bad' : 'muted'">{{ cardNumberHint(form.cardNumber, locale)!.text }}</small>
        </label>
        <!-- Report no. 3, item 3: the bank details are completed when the payment needs them; F4 opens the beneficiary's form there. -->
        <p v-if="missingBank && !readOnly" class="tr-msg warning full" role="alert">
          {{ missingBank }}
          <button type="button" class="tr-link" @click="openBankDetails">{{ t('تکمیل اطلاعات بانکی ذینفع (F4)', "Complete the beneficiary's bank details (F4)") }}</button>
        </p>
        <!-- Owner, 19 Nov 2026: «ثبت انتقال (خرج چک)» shows the cheque's number, due date and who gave it, in place of «پرداخت از حساب بانکی». -->
        <template v-if="isTransfer">
          <label class="wide">{{ t('چک دریافتی (فقط چک‌های «ثبت صیادی شد»)', 'Received cheque (only «ثبت صیادی شد»)') }}
            <SearchSelect v-model="form.chequeId" :options="chequeChoices" required :aria-label="t('چک دریافتی', 'Received cheque')"
                          :none-text="t('چکی با وضعیت «ثبت صیادی شد» نزد صندوق نیست؛ ابتدا در «دریافت‌ها ← عملیات چک‌های دریافتی» چک را ثبت صیادی کنید',
                            'No cheque with the status «ثبت صیادی شد»; register the cheque in Sayad on the cheque operations screen first')" />
          </label>
          <label>{{ t('شماره چک', 'Cheque no.') }} <input class="ro" :value="cheque?.number ?? ''" readonly dir="ltr" /></label>
          <label>{{ t('تاریخ سررسید چک', 'Cheque due date') }} <input class="ro" :value="cheque?.dueDate ?? ''" readonly dir="ltr" /></label>
          <label class="wide">{{ t('نام واگذارنده چک', 'Cheque given by') }} <input class="ro" :value="cheque?.counterparty ?? ''" readonly /></label>
          <label v-if="cheque?.details?.sayadId">{{ t('شماره صیادی چک', 'Sayad number') }} <input class="ro" :value="cheque.details.sayadId" readonly dir="ltr" /></label>
        </template>
        <!-- Owner, 21 Nov 2026 (answer to Q82): the two bank accounts of a transfer between the company's own accounts, both required. -->
        <template v-else-if="form.method === OWN_TRANSFER">
          <label class="wide">{{ t('حساب مبدأ (انتقال دهنده)', 'Source account (the payer)') }}
            <SearchSelect v-model="form.payFromId" :options="payFromChoices" required :aria-label="t('حساب مبدأ (انتقال دهنده)', 'Source account')"
                          :none-text="t('حساب بانکی فعالی با این ارز تعریف نشده است', 'No active bank account in this currency')" />
          </label>
          <label class="wide">{{ t('حساب مقصد (انتقال گیرنده)', 'Destination account (the receiver)') }}
            <SearchSelect v-model="form.transferToId" :options="transferToChoices" required :aria-label="t('حساب مقصد (انتقال گیرنده)', 'Destination account')"
                          :none-text="t('حساب بانکی دیگری با همین ارز نیست', 'No other bank account in this currency')" />
          </label>
          <label>{{ t('سررسید (اختیاری)', 'Due date (optional)') }} <DateInput v-model="form.dueDate" placeholder="1405/09/30" :locale="locale" /></label>
        </template>
        <template v-else-if="isCard">
          <label v-if="form.method !== 'CardToCard'" class="wide">{{ form.method === 'CashDeskToCard' ? t('پرداخت از صندوق', 'Pay from cash desk') : t('پرداخت از حساب بانکی', 'Pay from bank account') }}
            <SearchSelect v-model="form.payFromId" :options="payFromChoices" :empty-label="t('— هنگام پرداخت تعیین می‌شود —', '— decided at payment —')"
                          :aria-label="t('پرداخت از', 'Pay from')" />
          </label>
        </template>
        <template v-else-if="form.method">
          <label class="wide">{{ form.method === 'Cash' ? t('پرداخت از صندوق', 'Pay from cash desk') : t('پرداخت از حساب بانکی', 'Pay from bank account') }}
            <SearchSelect v-model="form.payFromId" :options="payFromChoices" :empty-label="t('— هنگام پرداخت تعیین می‌شود —', '— decided at payment —')"
                          :aria-label="t('پرداخت از', 'Pay from')" />
          </label>
          <label :class="{ req: form.method === 'PostDatedCheque' }"><span>{{ t('سررسید', 'Due date') }}<small v-if="dueHint" class="tr-due-hint"> – {{ dueHint }}</small></span>
            <DateInput v-model="form.dueDate" placeholder="1405/09/30" :min="dueMin" :max="dueMax" :locale="locale" /></label>
        </template>
      </fieldset>
      <div v-if="!readOnly" class="tr-buttons">
        <button type="button" :disabled="saving" @click="savePayment">{{ t('ثبت نحوه پرداخت', 'Save payment method') }}</button>
      </div>
      <p v-if="message?.at === 'payment'" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    </section>
    <QuickAdd v-if="adding === 'beneficiary'" :title="t('تعریف ذینفع جدید', 'New beneficiary')"
              :note="t('همان فرم اطلاعات پایه ← «ذینفعان»؛ ذینفع در آنجا هم ثبت می‌شود و در درخواست انتخاب می‌شود.', 'The form of Basic Information → Beneficiaries; the beneficiary is saved there too and chosen on the request.')"
              @close="adding = ''">
      <PartyForm :api-base="apiBase" :locale="locale" :token="token" :groups="{ isBeneficiary: true }" @saved="added" @cancel="adding = ''" />
    </QuickAdd>
    <QuickAdd v-if="adding === 'self'" :title="t('خودم: درخواست کننده به‌عنوان ذینفع', 'Myself: the requester as beneficiary')"
              :note="t('حساب تفصیل و نام درخواست کننده آمده است؛ کد ملی و در صورت نیاز اطلاعات بانکی را کامل و ذخیره کنید.', 'The requester’s detail account and name are filled in; add the national code and, if needed, the bank details, then save.')"
              @close="adding = ''; form.self = false">
      <PartyForm :api-base="apiBase" :locale="locale" :token="token" :groups="{ isBeneficiary: true }"
                 :preset="{ detailCode: requester?.personDetailCode ?? '', legalName: requester?.fullName }" @saved="added" @cancel="adding = ''; form.self = false" />
    </QuickAdd>
    <QuickAdd v-if="adding === 'bank' && beneficiaryEntry" :title="t('تکمیل اطلاعات بانکی ذینفع (F4)', 'Complete the beneficiary’s bank details (F4)')"
              :note="t('همان فرم اطلاعات پایه ← «ذینفعان»؛ آنچه اینجا ثبت شود در اطلاعات پایه هم ثبت می‌شود.', 'The form of Basic Information → Beneficiaries; what is saved here is saved there too.')"
              @close="adding = ''">
      <PartyForm :api-base="apiBase" :locale="locale" :token="token" :editing="beneficiaryEntry as any" focus="bank" @saved="added" @cancel="adding = ''" />
    </QuickAdd>
    <QuickAdd v-if="adding === 'requester'" :title="t('تعریف درخواست کنندهٔ جدید', 'New requester')"
              :note="t('همان فرم اطلاعات پایه ← «درخواست کنندگان وجوه»؛ درخواست کننده در آنجا هم ثبت می‌شود و در درخواست انتخاب می‌شود.', 'The form of Basic Information → Requesters of funds; the requester is saved there too and chosen on the request.')"
              @close="adding = ''">
      <RequesterForm :api-base="apiBase" :locale="locale" :token="token" @saved="added" @cancel="adding = ''" />
    </QuickAdd>
  </form>
</template>

<style scoped src="./requests.css"></style>
<style scoped>
.tr-card-bad { color: #b42318; font-size: .78rem; }
/* Report no. 3, item 7: number, date and state always in view at the top of the form. */
.tr-head { position: sticky; top: 0; z-index: 5; display: flex; flex-wrap: wrap; gap: .4rem 1.25rem; align-items: center; padding: .55rem .9rem;
  border-radius: 8px; background: #102a43; color: #fff; font-size: .95rem; box-shadow: 0 2px 6px rgba(16, 42, 67, .18); }
.tr-head strong { font-size: 1.1rem; }
.tr-head small { opacity: .8; }
.tr-state { padding: .1rem .6rem; border-radius: 999px; background: #e4e7eb; color: #102a43; font-size: .82rem; font-weight: 600; }
.tr-state.Registered, .tr-state.New { background: #fff1d6; color: #7a5200; }
.tr-state.PendingApproval { background: #dbeafe; color: #1e3a8a; }
.tr-state.Returned { background: #fde2e1; color: #8a1c1c; }
.tr-state.Approved, .tr-state.Paid { background: #d9f2e1; color: #1e5631; }
.tr-state.Cancelled { background: #e4e7eb; color: #52606d; text-decoration: line-through; }
.tr-self { margin-inline-start: auto; padding-bottom: .55rem; white-space: nowrap; }
.full { grid-column: 1 / -1; }
.tr-own-note { margin: .5rem 0 0; padding: .6rem .9rem; border: 1px solid #d5dff3; border-radius: 10px; background: #f1f5fd; color: #2b3850; font-size: .85rem; line-height: 1.9; }
.tr-files { list-style: none; margin: 0; padding: 0; display: grid; gap: .25rem; }
.tr-files li { display: flex; gap: .5rem; align-items: center; flex-wrap: wrap; }
.tr-with-button { display: flex; gap: .5rem; align-items: end; flex-wrap: wrap; }
.tr-with-button > label { flex: 1 1 14rem; }
/* Report no. 3, item 11: «نحوهٔ پرداخت» in a frame of its own, apart from the requester's part. */
.tr-payment { display: grid; gap: .5rem; margin-top: .75rem; padding: .75rem; border: 2px solid #bfd3f5; border-radius: 10px; background: #f6f9ff; }
.tr-payment fieldset { background: #fff; }
.tr-treasurer { margin: 0; color: #7a5200; font-weight: 600; font-size: .9rem; }
.tr-bar { margin: 0; padding: .45rem .75rem; border-radius: 6px; background: #1d4ed8; color: #fff; font-size: 1rem; }
</style>
