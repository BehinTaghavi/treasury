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
 * Opened with `editId`, it corrects a request that is not yet approved; a request returned to the requester (QR4) shows the reason and
 * is registered again with «ثبت دوباره درخواست وجه». A beneficiary not yet defined is added from here with «ذینفع جدید» or F2 (QR3).
 * Ctrl+Enter presses the button of the part being typed in.
 */
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue'
import { amountInWords, createApi, normaliseJalali, parseAmount, toLatinDigits, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { methods, stateNames, useLookups, type Purpose } from './lookups'
import { ACCEPT, openFile, sizeText, uploadFile, type RequestFile } from './files'
import NewBeneficiary from './NewBeneficiary.vue'

interface View {
  id: string; number: number; date: string; requesterId: string; beneficiaryId: string; purposeGroupId: string; purpose: string
  reference1: string | null; reference2: string | null; amount: number; currency: string; method: string | null; priority: number
  transferAccount: string | null; cardNumber: string | null; payFromId: string | null; dueDate: string | null; departmentId: string | null
  hasMainBeneficiaries: boolean; attachments: number; note: string | null; state: string; version: number; files: RequestFile[] | null
  returnReason: string | null
}

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; editId?: string | null; focusPayment?: boolean }>(),
  { apiBase: '', locale: 'fa', token: undefined, editId: null, focusPayment: false })
const emit = defineEmits<{ saved: [id: string]; closed: [] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
const L = useLookups(api)

const empty = () => ({
  date: todayJalali(), requesterId: '', beneficiaryId: '', hasMainBeneficiaries: false, priority: '1', amount: '', currency: 'IRR',
  purposeGroupId: '', purpose: '', ref1: '', ref2: '', method: '', transferAccount: '', cardNumber: '', payFromId: '',
  dueDate: '', departmentId: '', attachments: '0', note: '',
})
const form = reactive(empty())
const editing = ref<{ number: number; version: number; state: string; returnReason: string | null } | null>(null)
const returned = computed(() => editing.value?.state === 'Returned')
/** «ذینفع جدید» (QR3): the beneficiary form opened over the request. */
const addingBeneficiary = ref(false)
async function beneficiaryAdded(id: string) {
  addingBeneficiary.value = false
  await L.load()
  form.beneficiaryId = id
  show('ok', t('ذینفع جدید ثبت و در درخواست انتخاب شد.', 'The new beneficiary is saved and chosen on the request.'))
}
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
  if (editing.value && props.editId) void sendFiles(props.editId, chosen)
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
  if (!editing.value || !props.editId) return
  const r = await api.post<string>(`/api/requests/payment-requests/${props.editId}/files/${f.id}/delete`, { version: editing.value.version })
  if (!r.ok) return show('error', translate(r.code, props.locale))
  await load(props.editId)
}
const purposes = ref<Purpose[]>([])

const requester = computed(() => L.requesters.value.find(r => r.id === form.requesterId))
const beneficiary = computed(() => L.beneficiaries.value.find(b => b.id === form.beneficiaryId))
const group = computed(() => L.groups.value.find(g => g.id === form.purposeGroupId))
const refTitle = (id: string | null | undefined) => L.references.value.find(r => r.id === id)?.name
const departmentName = (id: string | null | undefined) => L.departments.value.find(d => d.id === id)?.name ?? ''

const requesterChoices = computed<Choice[]>(() => L.requesters.value.filter(r => r.isActive || r.id === form.requesterId).map(r => ({ value: r.id, label: r.fullName, hint: String(r.number) })))
const beneficiaryChoices = computed<Choice[]>(() => L.beneficiaries.value.filter(b => b.isActive || b.id === form.beneficiaryId).map(b => ({ value: b.id, label: b.legalName, hint: b.detailCode })))
const groupChoices = computed<Choice[]>(() => L.groups.value.filter(g => g.direction === 'Payment' && (g.isActive || g.id === form.purposeGroupId)).map(g => ({ value: g.id, label: g.name, hint: String(g.number) })))
const currencyChoices = computed<Choice[]>(() => L.currencies.value.filter(c => c.code).map(c => ({ value: c.code!, label: c.name, hint: c.code! })))
const methodChoices = computed<Choice[]>(() => methods.map(m => ({ value: m.value, label: fa.value ? m.fa : m.en })))
const priorityChoices = computed<Choice[]>(() => [['1', 'عادی', 'normal'], ['2', 'فوری', 'urgent'], ['3', 'خیلی فوری', 'very urgent']].map(([v, f, e]) => ({ value: v!, label: `${fa.value ? Number(v).toLocaleString('fa-IR') : v} – ${fa.value ? f : e}` })))
const departmentChoices = computed<Choice[]>(() => L.departments.value.filter(d => d.isActive).map(d => ({ value: d.id, label: d.name })))
/** Cash is paid from a cash desk, everything else from a bank account, in the request's currency. */
const payFromChoices = computed<Choice[]>(() => form.method === 'Cash'
  ? L.desks.value.filter(d => d.isActive && d.currencyCode === form.currency).map(d => ({ value: d.id, label: d.name }))
  : L.bankAccounts.value.filter(a => a.isActive && a.currencyCode === form.currency).map(a => ({ value: a.id, label: L.accountTitle(a) })))

const amount = computed(() => parseAmount(form.amount))
const currencyName = computed(() => L.currencies.value.find(c => c.code === form.currency)?.name ?? form.currency)
const words = computed(() => (amount.value ? `${amountInWords(amount.value)} ${currencyName.value}` : ''))

watch(() => form.purposeGroupId, async id => {
  purposes.value = []
  if (!id) return
  const r = await api.get<Purpose[]>(`/api/reference/purposes?groupId=${id}`)
  if (r.ok) purposes.value = r.value
})
// Transfer: the beneficiary's Sheba is offered (manual: «انتقال به حساب بانکی»); the account paid from must fit the new method.
watch(() => [form.method, form.beneficiaryId], () => {
  if (form.method === 'Transfer' && !form.transferAccount && beneficiary.value?.sheba) form.transferAccount = beneficiary.value.sheba
})
watch(() => [form.method, form.currency], () => { if (form.payFromId && !payFromChoices.value.some(c => c.value === form.payFromId)) form.payFromId = '' })

const saving = ref(false)
/** Shown under the button that was pressed: the requester's part or «نحوه پرداخت». */
const message = ref<{ kind: 'error' | 'ok'; text: string; at: 'request' | 'payment' } | null>(null)
const show = (kind: 'error' | 'ok', text: string, at: 'request' | 'payment' = 'request') => { message.value = { kind, text, at } }
const stateName = (s: string) => (stateNames[s] ? (fa.value ? stateNames[s][0] : stateNames[s][1]) : s)

async function load(id: string) {
  const r = await api.get<View>(`/api/requests/payment-requests/${id}`)
  if (!r.ok) return show('error', translate(r.code, props.locale))
  const v = r.value
  Object.assign(form, {
    date: v.date, requesterId: v.requesterId, beneficiaryId: v.beneficiaryId, hasMainBeneficiaries: v.hasMainBeneficiaries, priority: String(v.priority),
    amount: String(v.amount), currency: v.currency, purposeGroupId: v.purposeGroupId, purpose: v.purpose, ref1: v.reference1 ?? '', ref2: v.reference2 ?? '',
    method: v.method ?? '', transferAccount: v.transferAccount ?? '', cardNumber: v.cardNumber ?? '', payFromId: v.payFromId ?? '', dueDate: v.dueDate ?? '',
    departmentId: v.departmentId ?? '', attachments: String(v.attachments), note: v.note ?? '',
  })
  editing.value = { number: v.number, version: v.version, state: v.state, returnReason: v.returnReason }
  storedFiles.value = v.files ?? []
  loadedRequest = JSON.stringify(requestInput(true))
}

/** A purpose typed here that the group does not list yet is added to it (decision of 13 Nov 2026). */
async function addPurposeIfNew(): Promise<boolean> {
  const name = form.purpose.trim()
  if (!name || !form.purposeGroupId || purposes.value.some(p => p.name === name)) return true
  const r = await api.post<string>('/api/reference/purposes', { groupId: form.purposeGroupId, name })
  if (!r.ok) { show('error', translate(r.code, props.locale)); return false }
  purposes.value.push({ id: r.value, groupId: form.purposeGroupId, name, isActive: true })
  return true
}

/** The requester's part as the API takes it; null (with the reason shown) when something required is missing. */
function requestInput(quiet = false, at: 'request' | 'payment' = 'request') {
  const fail = (code: string) => { if (!quiet) show('error', translate(code, props.locale), at); return null }
  const date = normaliseJalali(form.date)
  if (!date) return fail('FiscalDate.Invalid')
  if (!form.requesterId) return fail('PaymentRequest.RequesterRequired')
  if (!form.beneficiaryId) return fail('PaymentRequest.BeneficiaryRequired')
  if (!amount.value) return fail('PaymentRequest.AmountRequired')
  if (!form.purposeGroupId) return fail('PaymentRequest.PurposeGroupRequired')
  if (!form.purpose.trim()) return fail('PaymentRequest.PurposeRequired')
  return {
    date, requesterId: form.requesterId, beneficiaryId: form.beneficiaryId, purposeGroupId: form.purposeGroupId, purpose: form.purpose.trim(),
    amount: amount.value, currency: form.currency, priority: Number(form.priority), reference1: form.ref1 || null, reference2: form.ref2 || null,
    departmentId: form.departmentId || null, hasMainBeneficiaries: form.hasMainBeneficiaries, attachments: Number(toLatinDigits(form.attachments) || 0),
    note: form.note.trim() || null,
  }
}

/** «نحوه پرداخت» as the API takes it; null (with the reason shown) when it is not complete. */
function paymentInput() {
  if (!form.method) { show('error', translate('PaymentRequest.MethodRequired', props.locale), 'payment'); return null }
  if (form.dueDate && !normaliseJalali(form.dueDate)) { show('error', translate('FiscalDate.Invalid', props.locale), 'payment'); return null }
  return {
    method: form.method, transferAccount: toLatinDigits(form.transferAccount.trim()) || null, cardNumber: toLatinDigits(form.cardNumber.trim()) || null,
    payFromId: form.payFromId || null, dueDate: form.dueDate ? normaliseJalali(form.dueDate) : null,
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
  const saved = payment
    ? t(`درخواست وجه شمارهٔ ${no} با نحوهٔ پرداخت ثبت شد و به فهرست «در حال تایید» رفت.`, `Payment request no. ${no} saved with its payment method; it is now pending approval.`)
    : t(`درخواست وجه شمارهٔ ${no} ثبت شد و در فهرست «تعیین نحوه پرداخت» در اختیار خزانه‌دار قرار گرفت.`, `Payment request no. ${no} saved; it waits for the treasurer to set the payment method.`)
  if (sent.length) show('error', `${saved} ${t('الصاق نشد', 'Not attached')}: ${sent.join('؛ ')}`, at)
  else show('ok', saved + (v.ok && v.value.files?.length ? t(` ${num(v.value.files.length)} تصویر ضمیمه الصاق شد.`, ` ${v.value.files.length} scan(s) attached.`) : ''), at)
  queued.value = []
  Object.assign(form, { ...empty(), requesterId: form.requesterId, date: form.date })
  emit('saved', r.value)
}

/** «ثبت درخواست وجه» (or «ذخیرهٔ اصلاح»): the requester's part only. */
async function saveRequest() {
  message.value = null
  const input = requestInput()
  if (!input) return
  saving.value = true
  try {
    if (!(await addPurposeIfNew())) return
    if (!editing.value || !props.editId) return await registerNew(input, null)
    const r = await api.put<string>(`/api/requests/payment-requests/${props.editId}`, { input, version: editing.value.version })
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
 * «ثبت نحوه پرداخت»: on a new form both parts are registered together (a small company, owner 29 Nov 2026); on a registered request a
 * correction of the requester's part is saved first, then the payment method. The request then waits for approval.
 */
async function savePayment() {
  message.value = null
  const input = requestInput(false, 'payment')
  const payment = input && paymentInput()
  if (!input || !payment) return
  saving.value = true
  try {
    if (!(await addPurposeIfNew())) return
    if (!editing.value || !props.editId) return await registerNew(input, payment)
    // A returned request is registered again first (its correction), then its payment method is set.
    if (returned.value || JSON.stringify(input) !== loadedRequest) {
      const c = await api.put<string>(`/api/requests/payment-requests/${props.editId}`, { input, version: editing.value.version })
      if (!c.ok) return show('error', translate(c.code, props.locale), 'payment')
      await load(props.editId)
    }
    const r = await api.post<string>(`/api/requests/payment-requests/${props.editId}/payment-method`, { payment, version: editing.value.version })
    if (!r.ok) return show('error', translate(r.code, props.locale), 'payment')
    show('ok', t(`نحوهٔ پرداخت درخواست شمارهٔ ${num(editing.value.number)} ثبت شد و درخواست به فهرست «در حال تایید» رفت.`,
      `The payment method of request no. ${editing.value.number} is saved; the request is now pending approval.`), 'payment')
    await load(props.editId)
    emit('saved', props.editId)
  } finally {
    saving.value = false
  }
}

function onKey(e: KeyboardEvent) {
  if (e.key === 'F2') { e.preventDefault(); addingBeneficiary.value = true; return }
  if (e.key !== 'Enter' || !e.ctrlKey) return
  e.preventDefault()
  if (paymentSection.value?.contains(e.target as Node)) void savePayment()
  else void saveRequest()
}

onMounted(async () => {
  await L.load()
  if (props.editId) await load(props.editId)
  if (props.focusPayment) {
    await nextTick()
    paymentSection.value?.scrollIntoView({ block: 'start', behavior: 'smooth' })
  }
})
</script>

<template>
  <form class="tr-form" @keydown="onKey" @submit.prevent="saveRequest">
    <p v-if="editing" class="tr-msg ok">{{ t(`اصلاح درخواست شمارهٔ ${num(editing.number)}`, `Correcting request no. ${editing.number}`) }} – {{ stateName(editing.state) }}</p>
    <p v-if="returned" class="tr-msg warning" role="alert">
      {{ t('خزانه‌دار این درخواست را عودت داده است. علت:', 'The treasurer returned this request. Reason:') }} <strong>{{ editing?.returnReason }}</strong>
      {{ t('پس از اصلاح، «ثبت دوباره درخواست وجه» را بزنید.', 'Correct it and press "Register the request again".') }}
    </p>
    <fieldset>
      <legend>{{ t('درخواست کننده', 'Requester') }}</legend>
      <label class="wide">{{ t('نام درخواست کننده', 'Requester') }}
        <SearchSelect v-model="form.requesterId" :options="requesterChoices" required :aria-label="t('درخواست کننده', 'Requester')"
                      :none-text="t('درخواست کننده‌ای در اطلاعات پایه تعریف نشده است', 'No requester in Basic Information')" />
      </label>
      <label>{{ t('واحد درخواست کننده', 'Department') }} <input class="ro" :value="departmentName(requester?.departmentId)" readonly /></label>
      <label>{{ t('مرکز هزینه', 'Cost centre') }} <input class="ro" :value="requester?.costCenterCode ?? ''" readonly dir="ltr" /></label>
      <label class="req">{{ t('تاریخ درخواست', 'Date') }} <input v-model="form.date" placeholder="1405/08/24" dir="ltr" /></label>
      <label>{{ t('اولویت', 'Priority') }}
        <SearchSelect v-model="form.priority" :options="priorityChoices" required :aria-label="t('اولویت', 'Priority')" />
      </label>
    </fieldset>

    <fieldset>
      <legend>{{ t('ذینفع و مبلغ', 'Beneficiary and amount') }}</legend>
      <div class="wide tr-with-button">
        <label>{{ t('ذینفع', 'Beneficiary') }}
          <SearchSelect v-model="form.beneficiaryId" :options="beneficiaryChoices" required :aria-label="t('ذینفع', 'Beneficiary')"
                        :none-text="t('ذینفعی پیدا نشد؛ با «ذینفع جدید» یا کلید F2 تعریف کنید', 'Not found; add it with New beneficiary or F2')" />
        </label>
        <button type="button" class="tr-secondary" :title="t('تعریف ذینفعی که هنوز در اطلاعات پایه نیست (کلید F2)', 'Define a beneficiary not yet in Basic Information (F2)')"
                @click="addingBeneficiary = true">{{ t('ذینفع جدید (F2)', 'New beneficiary (F2)') }}</button>
      </div>
      <label class="tr-check"><input v-model="form.hasMainBeneficiaries" type="checkbox" /> {{ t('پرداخت جمعی دارد (ذینفعان اصلی دارد)', 'Paid on to main beneficiaries') }}</label>
      <label class="req">{{ t('مبلغ', 'Amount') }} <AmountInput v-model="form.amount" :decimals="form.currency === 'IRR' ? 0 : 2" /></label>
      <label>{{ t('ارز', 'Currency') }}
        <SearchSelect v-model="form.currency" :options="currencyChoices" required :aria-label="t('ارز', 'Currency')" />
      </label>
      <label class="full">{{ t('مبلغ به حروف', 'Amount in words') }} <input class="ro" :value="words" readonly /></label>
    </fieldset>

    <fieldset>
      <legend>{{ t('بابت', 'Purpose') }}</legend>
      <label>{{ t('گروه بابت', 'Purpose group') }}
        <SearchSelect v-model="form.purposeGroupId" :options="groupChoices" required :aria-label="t('گروه بابت', 'Purpose group')"
                      :none-text="t('گروه بابت پرداختی تعریف نشده است', 'No payment purpose group')" />
      </label>
      <label class="wide req">{{ t('بابت', 'Purpose') }}
        <input v-model="form.purpose" list="tr-req-purposes" maxlength="300" :placeholder="t('از فهرست انتخاب کنید یا بنویسید', 'Choose or type')" />
        <datalist id="tr-req-purposes"><option v-for="p in purposes.filter(x => x.isActive)" :key="p.id" :value="p.name" /></datalist>
      </label>
      <label v-if="group?.reference1Id">{{ refTitle(group.reference1Id) ?? t('عطف ۱', 'Reference 1') }} <input v-model="form.ref1" /></label>
      <label v-if="group?.reference2Id">{{ refTitle(group.reference2Id) ?? t('عطف ۲', 'Reference 2') }} <input v-model="form.ref2" /></label>
      <!-- Owner's report no. 4, item 11: titled «واحد سازمانی درخواست کننده». -->
      <label v-if="departmentChoices.length">{{ t('واحد سازمانی درخواست کننده', 'Requesting department') }}
        <SearchSelect v-model="form.departmentId" :options="departmentChoices" :empty-label="t('— ندارد —', '— none —')" :aria-label="t('واحد سازمانی درخواست کننده', 'Requesting department')" />
      </label>
    </fieldset>

    <!-- Owner, 29 Nov 2026: the requester writes his remarks («ملاحظات و توضیحات») here. -->
    <fieldset>
      <legend>{{ t('ملاحظات و توضیحات', 'Remarks') }}</legend>
      <label class="full">{{ t('توضیحات', 'Note') }} <textarea v-model="form.note" maxlength="500" rows="2" /></label>
      <label>{{ t('تعداد ضمائم', 'Attachments') }} <input v-model="form.attachments" inputmode="numeric" dir="ltr" /></label>
    </fieldset>

    <fieldset>
      <legend>{{ t('تصویر اسکن ضمائم', 'Scanned attachments') }}</legend>
      <label class="full">{{ t('افزودن فایل (PDF، JPG یا PNG، حداکثر ۵ مگابایت)', 'Add files (PDF, JPG or PNG, up to 5 MB)') }}
        <input type="file" :accept="ACCEPT" multiple @change="chooseFiles" />
      </label>
      <ul v-if="storedFiles.length || queued.length" class="tr-files full">
        <li v-for="f in storedFiles" :key="f.id">
          <button type="button" class="tr-link" @click="openFile(apiBase, token, editId!, f.id)">{{ f.fileName }}</button>
          <span class="muted small">{{ sizeText(f.size, fa) }}</span>
          <button type="button" class="tr-link danger" @click="removeStored(f)">{{ t('حذف', 'Remove') }}</button>
        </li>
        <li v-for="(f, i) in queued" :key="'q' + i">
          {{ f.name }} <span class="muted small">{{ sizeText(f.size, fa) }} – {{ t('پس از ثبت الصاق می‌شود', 'sent when the request is saved') }}</span>
          <button type="button" class="tr-link danger" @click="queued.splice(i, 1)">{{ t('حذف', 'Remove') }}</button>
        </li>
      </ul>
    </fieldset>

    <!-- «دگمه ثبت درخواست وجه در بالای نوار نحوه پرداخت» (owner, 29 Nov 2026). -->
    <div class="tr-buttons">
      <button type="submit" :disabled="saving">{{ returned ? t('ثبت دوباره درخواست وجه (Ctrl+Enter)', 'Register the request again (Ctrl+Enter)')
        : editing ? t('ذخیرهٔ اصلاح (Ctrl+Enter)', 'Save correction (Ctrl+Enter)') : t('ثبت درخواست وجه (Ctrl+Enter)', 'Save payment request (Ctrl+Enter)') }}</button>
      <button v-if="editing" type="button" class="tr-secondary" @click="emit('closed')">{{ t('بازگشت به فهرست', 'Back to the list') }}</button>
    </div>
    <p v-if="message?.at === 'request'" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

    <section ref="paymentSection" class="tr-payment" :aria-label="t('نحوهٔ پرداخت', 'How to pay')">
      <p class="tr-treasurer">{{ t('این قسمت توسط خزانه‌دار تکمیل می‌شود.', 'This part is completed by the treasurer.') }}</p>
      <h3 class="tr-bar">{{ t('نحوهٔ پرداخت', 'How to pay') }}</h3>
      <fieldset>
        <label>{{ t('نوع پرداخت', 'Payment method') }}
          <SearchSelect v-model="form.method" :options="methodChoices" :empty-label="t('— انتخاب کنید —', '— choose —')" :aria-label="t('نوع پرداخت', 'Payment method')" />
        </label>
        <label v-if="form.method === 'Transfer'" class="wide req">{{ t('انتقال به حساب بانکی (شبا)', 'Transfer to account (Sheba)') }}
          <input v-model="form.transferAccount" dir="ltr" placeholder="IR..." />
        </label>
        <label v-if="form.method === 'CardToCard'" class="req">{{ t('انتقال به شماره کارت', 'To card number') }}
          <input v-model="form.cardNumber" dir="ltr" maxlength="19" inputmode="numeric" />
        </label>
        <label class="wide">{{ form.method === 'Cash' ? t('پرداخت از صندوق', 'Pay from cash desk') : t('پرداخت از حساب بانکی', 'Pay from bank account') }}
          <SearchSelect v-model="form.payFromId" :options="payFromChoices" :empty-label="t('— هنگام پرداخت تعیین می‌شود —', '— decided at payment —')"
                        :aria-label="t('پرداخت از', 'Pay from')" />
        </label>
        <label :class="{ req: form.method === 'PostDatedCheque' }">{{ t('سررسید', 'Due date') }} <input v-model="form.dueDate" placeholder="1405/09/30" dir="ltr" /></label>
      </fieldset>
      <div class="tr-buttons">
        <button type="button" :disabled="saving" @click="savePayment">{{ t('ثبت نحوه پرداخت', 'Save payment method') }}</button>
      </div>
      <p v-if="message?.at === 'payment'" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    </section>
    <NewBeneficiary v-if="addingBeneficiary" :api-base="apiBase" :locale="locale" :token="token" :banks="L.banks.value"
                    @saved="beneficiaryAdded" @close="addingBeneficiary = false" />
  </form>
</template>

<style scoped src="./requests.css"></style>
<style scoped>
.full { grid-column: 1 / -1; }
.tr-files { list-style: none; margin: 0; padding: 0; display: grid; gap: .25rem; }
.tr-files li { display: flex; gap: .5rem; align-items: center; flex-wrap: wrap; }
.tr-with-button { display: flex; gap: .5rem; align-items: end; flex-wrap: wrap; }
.tr-with-button > label { flex: 1 1 14rem; }
.tr-payment { display: grid; gap: .5rem; margin-top: .75rem; padding-top: .75rem; border-top: 2px dashed #cbd2d9; }
.tr-treasurer { margin: 0; color: #7a5200; font-weight: 600; font-size: .9rem; }
.tr-bar { margin: 0; padding: .45rem .75rem; border-radius: 6px; background: #1d4ed8; color: #fff; font-size: 1rem; }
textarea { resize: vertical; }
</style>
