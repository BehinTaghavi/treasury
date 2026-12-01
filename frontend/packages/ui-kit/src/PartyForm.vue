<script setup lang="ts">
/**
 * The form of «ذینفعان / متعهدین / ضامنین» (new-version manual item 14 «مشخصات ذینفعان»; owner, 19 Nov 2026), shared by Basic
 * Information and the F2 dialogs of the operation forms (owner, 30 Nov 2026: «از کلید F2 برای تعریف … متعهدین و ضامنین … با همان
 * مکانیزم استفاده … گردد»), so that both always ask the same. One form for the three groups, told apart by the ticks at the top (one
 * person may be in more than one group). Each entry: the تفصیل (the person must exist in the accounting system first), the registered
 * legal title printed on cheques (filled from the تفصیل title, can be corrected), national code or ID, postal address, bank and branch,
 * account number, Sheba, phone with its area code in a box of its own, and mobile number.
 * - Owner, 30 Nov 2026: «نوع حساب تفصیل» offers every type of the accounting system's list (companies name them in their own way); the
 *   usual ones (persons and companies, customers, suppliers, staff) come first. Until then only those were offered and accepted.
 * - «IR» is fixed in front of the Sheba number and the 24 digits are typed after it.
 * - A refused save says why beside the save button and frames the field in red.
 * - Ctrl+Enter saves, Esc cancels.
 * - Owner's report no. 3 on the cloud treasury (30 Nov 2026): bank, branch, account number and Sheba are optional (item 3; they are asked
 *   for when a payment needs them — the payment forms open this form with F4, `focus="bank"`); the beneficiary's bank card number, 16
 *   digits (item 6); the same national code or ID, account number, Sheba, card or postal code as another entry is refused (items 8, 12).
 */
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { createApi } from './api'
import { cardNumberHint } from './format'
import { translate } from './i18n'
import type { Locale } from './format'
import { PartyRoles, typeChoices, type DetailType } from './parties'
import SearchSelect, { type Choice } from './SearchSelect.vue'
import ShebaInput from './ShebaInput.vue'

export interface Party {
  id: string; detailCode: string; detailName: string | null; legalName: string; bankId: string | null; branchName: string | null
  accountNumber: string | null; sheba: string | null; phone: string | null; isActive: boolean; isInUse: boolean; version: number
  kind: 'Natural' | 'Legal' | null; nationalId: string | null; postalAddress: string | null; postalCode: string | null
  isBeneficiary: boolean; isObligor: boolean; isGuarantor: boolean; mobile: string | null; phoneAreaCode: string | null
  cardNumber?: string | null
}
type Group = 'isBeneficiary' | 'isObligor' | 'isGuarantor'
interface Detail { code: string; name: string; type: string | null; isActive: boolean }
interface Entry { id: string; name: string; isActive: boolean }

const props = withDefaults(defineProps<{
  apiBase?: string; locale?: Locale; token?: () => string | undefined
  /** The entry being corrected; null: a new one. */
  editing?: Party | null
  /** The groups ticked on a new entry (an F2 from the obligor box: obligor). */
  groups?: Partial<Record<Group, boolean>>
  /** A new entry filled in beforehand (report no. 3, item 2: «خودم» — the requester's own تفصیل). */
  preset?: { detailCode: string; legalName?: string } | null
  /** 'bank': the cursor starts in the bank details (F4 from a payment that needs them, report no. 3, item 3). */
  focus?: 'bank' | null
}>(), { apiBase: '', locale: 'fa', token: undefined, editing: null, groups: () => ({ isBeneficiary: true }), preset: null, focus: null })
const emit = defineEmits<{ saved: [id: string, name: string]; cancel: [] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const num = (n: number) => n.toLocaleString(fa.value ? 'fa-IR' : 'en-US')
const groupList: { key: Group; one: [string, string] }[] = [
  { key: 'isBeneficiary', one: ['ذینفع', 'Beneficiary'] },
  { key: 'isObligor', one: ['متعهد', 'Obligor'] },
  { key: 'isGuarantor', one: ['ضامن', 'Guarantor'] },
]

const banks = ref<Entry[]>([])
const details = ref<Detail[]>([])
const detailTypes = ref<DetailType[]>([])
const detailType = ref('')
const busy = ref(false)
const error = ref('')
/** The field a refused save is about; framed in red. */
const wrong = ref('')
const root = ref<HTMLElement | null>(null)
/** Owner's report no. 2, item 7: real person (کد ملی, 10 digits) or legal person (شناسه ملی, 11 digits), postal address and code. */
const b = props.editing
const form = reactive({
  isBeneficiary: b ? b.isBeneficiary : !!props.groups.isBeneficiary, isObligor: b ? b.isObligor : !!props.groups.isObligor,
  isGuarantor: b ? b.isGuarantor : !!props.groups.isGuarantor,
  detailCode: b?.detailCode ?? props.preset?.detailCode ?? '', legalName: b?.legalName ?? props.preset?.legalName ?? '', bankId: b?.bankId ?? '', branchName: b?.branchName ?? '',
  accountNumber: b?.accountNumber ?? '', sheba: b?.sheba ?? '', areaCode: b?.phoneAreaCode ?? '', phone: b?.phone ?? '', mobile: b?.mobile ?? '',
  kind: (b?.kind ?? 'Natural') as 'Natural' | 'Legal', nationalId: b?.nationalId ?? '', postalAddress: b?.postalAddress ?? '', postalCode: b?.postalCode ?? '',
  cardNumber: b?.cardNumber ?? '',
})
const cardHint = computed(() => cardNumberHint(form.cardNumber, props.locale))

/** Which field each refusal is about. */
const fieldOf: Record<string, string> = {
  'Beneficiary.RoleRequired': 'groups', 'Beneficiary.RoleInUse': 'groups',
  'Beneficiary.DetailRequired': 'detail', 'Beneficiary.DetailNotFound': 'detail', 'Beneficiary.DetailInactive': 'detail', 'Beneficiary.DetailTaken': 'detail',
  'Beneficiary.NameRequired': 'name', 'Beneficiary.NameTooLong': 'name',
  'Beneficiary.NationalCodeRequired': 'national', 'Beneficiary.NationalCodeInvalid': 'national', 'Beneficiary.LegalIdRequired': 'national', 'Beneficiary.LegalIdInvalid': 'national',
  'Beneficiary.AddressTooLong': 'address', 'Beneficiary.PostalCodeInvalid': 'postal',
  'Beneficiary.BankRequired': 'bank', 'Beneficiary.BankNotFound': 'bank', 'Beneficiary.BankInactive': 'bank', 'Beneficiary.AccountNumberInvalid': 'account',
  'Beneficiary.ShebaInvalid': 'sheba', 'Beneficiary.ShebaCheckDigits': 'sheba', 'Beneficiary.ShebaRequired': 'sheba',
  'Beneficiary.BranchRequired': 'branch', 'Beneficiary.AccountNumberRequired': 'account',
  'Beneficiary.NationalIdTaken': 'national', 'Beneficiary.PostalCodeTaken': 'postal', 'Beneficiary.AccountNumberTaken': 'account',
  'Beneficiary.ShebaTaken': 'sheba', 'Beneficiary.CardNumberInvalid': 'card', 'Beneficiary.CardNumberTaken': 'card',
  'Beneficiary.AreaCodeInvalid': 'area', 'Beneficiary.PhoneInvalid': 'phone', 'Beneficiary.MobileInvalid': 'mobile',
}
function fail(code: string) {
  error.value = translate(code, props.locale)
  wrong.value = fieldOf[code] ?? ''
}
const bankChoices = computed<Choice[]>(() => banks.value.filter(x => x.isActive || x.id === form.bankId).map(x => ({ value: x.id, label: x.name })))
const detailChoices = computed<Choice[]>(() => details.value.map(d => ({ value: d.code, label: d.name, hint: d.code, muted: !d.isActive })))
const types = computed<Choice[]>(() => typeChoices(detailTypes.value, PartyRoles, num))

let timer: ReturnType<typeof setTimeout> | undefined
async function searchDetails(text: string) {
  const q = new URLSearchParams({ take: '50' })
  if (text.trim()) q.set('search', text.trim())
  if (detailType.value) q.set('type', detailType.value)
  const r = await api.get<Detail[]>(`/api/reference/ledger/details?${q}`)
  const found = r.ok ? r.value : []
  if (form.detailCode && !found.some(d => d.code === form.detailCode)) {
    const one = await api.get<Detail>(`/api/reference/ledger/details/${encodeURIComponent(form.detailCode)}`)
    if (one.ok) found.unshift(one.value)
  }
  details.value = found
}
function onDetailSearch(text: string) {
  clearTimeout(timer)
  timer = setTimeout(() => searchDetails(text), 250)
}
function onType(type: string) {
  detailType.value = type
  void searchDetails('')
}

/** Manual: the legal title is taken from the تفصیل title by default and can be corrected. */
function onDetail(code: string) {
  const before = details.value.find(d => d.code === form.detailCode)?.name
  form.detailCode = code
  const name = details.value.find(d => d.code === code)?.name ?? ''
  if (!form.legalName || form.legalName === before) form.legalName = name
}

async function save() {
  if (busy.value) return
  const body = {
    isBeneficiary: form.isBeneficiary, isObligor: form.isObligor, isGuarantor: form.isGuarantor,
    detailCode: form.detailCode, legalName: form.legalName || null, bankId: form.bankId || null, branchName: form.branchName || null,
    accountNumber: form.accountNumber || null, sheba: form.sheba || null, cardNumber: form.cardNumber || null,
    phoneAreaCode: form.areaCode || null, phone: form.phone || null, mobile: form.mobile || null,
    kind: form.kind, nationalId: form.nationalId || null, postalAddress: form.postalAddress || null, postalCode: form.postalCode || null,
  }
  busy.value = true
  const r = props.editing
    ? await api.put<string>(`/api/reference/beneficiaries/${props.editing.id}`, { form: body, version: props.editing.version })
    : await api.post<string>('/api/reference/beneficiaries', body)
  busy.value = false
  if (!r.ok) return fail(r.code)
  wrong.value = ''
  error.value = ''
  emit('saved', props.editing?.id ?? r.value, form.legalName)
}

function onKey(e: KeyboardEvent) {
  if (e.key === 'Escape') { e.preventDefault(); emit('cancel') }
  else if (e.key === 'Enter' && e.ctrlKey) { e.preventDefault(); void save() }
}

onMounted(async () => {
  const [k, y] = await Promise.all([api.get<Entry[]>('/api/reference/banks?includeInactive=true'), api.get<DetailType[]>('/api/reference/ledger/detail-types')])
  if (k.ok) banks.value = k.value
  if (y.ok) detailTypes.value = y.value
  void searchDetails('')
  await nextTick()
  root.value?.querySelector<HTMLElement>(props.focus === 'bank' ? '.bank-start input' : 'input')?.focus()
})
</script>

<template>
  <form ref="root" class="tr-party tr-form" novalidate @keydown="onKey" @submit.prevent="save">
    <fieldset>
      <legend>{{ editing ? t(`ویرایش «${editing.legalName}»`, `Edit "${editing.legalName}"`) : t('ثبت مشخصات جدید', 'New entry') }}</legend>
      <div :class="['groups', 'full', { bad: wrong === 'groups' }]" role="group" :aria-label="t('نوع', 'Group')">
        <strong>{{ t('نوع', 'Group') }} <span class="star">*</span></strong>
        <label v-for="g in groupList" :key="g.key" class="tr-check"><input v-model="form[g.key]" type="checkbox" /> {{ fa ? g.one[0] : g.one[1] }}</label>
        <span class="muted small">{{ t('یک شخص می‌تواند در بیش از یک گروه باشد.', 'One person may be in more than one group.') }}</span>
      </div>
      <label v-if="types.length">{{ t('نوع حساب تفصیل', 'Type of detail account') }}
        <SearchSelect :model-value="detailType" :options="types" :empty-label="t('— همهٔ انواع —', '— every type —')" :aria-label="t('نوع حساب تفصیل', 'Type of detail account')"
                      @update:model-value="onType" />
      </label>
      <label :class="['req', 'wide', { bad: wrong === 'detail' }]"><span>{{ t('حساب تفصیل', 'Detail account') }} <span class="star">*</span></span>
        <SearchSelect :model-value="form.detailCode" :options="detailChoices" remote required :aria-label="t('حساب تفصیل', 'Detail account')"
                      :none-text="t('تفصیلی پیدا نشد؛ شخص جدید ابتدا در سیستم مالی تعریف شود', 'Not found; define the person in the accounting system first')"
                      @search="onDetailSearch" @update:model-value="onDetail" />
      </label>
      <label :class="['req', 'wide', { bad: wrong === 'name' }]"><span>{{ t('عنوان حقوقی ثبت‌شده (روی چک)', 'Registered legal title (printed on cheques)') }} <span class="star">*</span></span>
        <input v-model="form.legalName" maxlength="150" autocomplete="off" />
      </label>
      <div class="kind">
        <label class="tr-check"><input v-model="form.kind" type="radio" value="Natural" /> {{ t('شخص حقیقی', 'Person') }}</label>
        <label class="tr-check"><input v-model="form.kind" type="radio" value="Legal" /> {{ t('شخص حقوقی', 'Company / organisation') }}</label>
      </div>
      <label :class="['req', { bad: wrong === 'national' }]"><span>{{ form.kind === 'Natural' ? t('کد ملی (۱۰ رقم)', 'National code (10 digits)') : t('شناسه ملی (۱۱ رقم)', 'National ID (11 digits)') }} <span class="star">*</span></span>
        <input v-model="form.nationalId" dir="ltr" inputmode="numeric" :maxlength="form.kind === 'Natural' ? 10 : 11" autocomplete="off" />
      </label>
      <label :class="['wide', { bad: wrong === 'address' }]">{{ t('نشانی پستی', 'Postal address') }}<input v-model="form.postalAddress" maxlength="300" /></label>
      <label :class="{ bad: wrong === 'postal' }">{{ t('کد پستی (۱۰ رقم)', 'Postal code (10 digits)') }}<input v-model="form.postalCode" dir="ltr" inputmode="numeric" maxlength="11" /></label>
      <!-- Owner's report no. 3 on the cloud treasury, item 3: the bank details are optional; a payment that needs them asks for them. -->
      <label :class="['bank-start', { bad: wrong === 'bank' }]">{{ t('نام بانک', 'Bank') }}<SearchSelect v-model="form.bankId" :options="bankChoices" :empty-label="t('ندارد', 'None')" :aria-label="t('نام بانک', 'Bank')" /></label>
      <label :class="{ bad: wrong === 'branch' }">{{ t('نام شعبه', 'Branch') }}<input v-model="form.branchName" maxlength="100" /></label>
      <label :class="{ bad: wrong === 'account' }">{{ t('شماره حساب', 'Account number') }}<input v-model="form.accountNumber" dir="ltr" maxlength="40" /></label>
      <label :class="['wide', { bad: wrong === 'sheba' }]">{{ t('شماره شبا (۲۴ رقم پس از IR)', 'Sheba (24 digits after IR)') }}
        <!-- The shared Sheba box (owner's report no. 6, item 16): «IR» fixed inside the frame, the digits counted under it. -->
        <ShebaInput v-model="form.sheba" :locale="locale" :aria-label="t('شماره شبا', 'Sheba')" />
        <small class="muted">{{ t('وقتی بانک صادرکنندهٔ چک با بانک ذینفع متفاوت است، شبا روی حواله‌کرد چک می‌آید.', "Used on the cheque when the paying bank differs from the beneficiary's bank.") }}</small>
      </label>
      <!-- Item 6: «ذینفع میتواند بجای حساب بانکی کارت بانک داشته باشد» — paid card to card, bank to card or cash desk to card. -->
      <label :class="{ bad: wrong === 'card' }">{{ t('شماره کارت بانکی (۱۶ رقم)', 'Bank card number (16 digits)') }}
        <input v-model="form.cardNumber" dir="ltr" inputmode="numeric" maxlength="19" placeholder="6037-9912-3456-7893" :aria-label="t('شماره کارت بانکی', 'Bank card number')" />
        <small v-if="cardHint" :class="cardHint.bad ? 'tr-card-bad' : 'muted'">{{ cardHint.text }}</small>
      </label>
      <label :class="{ bad: wrong === 'area' || wrong === 'phone' }">{{ t('شماره تلفن و پیش‌شماره', 'Phone and area code') }}
        <span class="joined" dir="ltr">
          <input v-model="form.areaCode" class="area" dir="ltr" inputmode="numeric" maxlength="4" placeholder="021" :aria-label="t('پیش‌شماره', 'Area code')" />
          <input v-model="form.phone" dir="ltr" inputmode="numeric" maxlength="20" :aria-label="t('شماره تلفن', 'Phone number')" />
        </span>
      </label>
      <label :class="{ bad: wrong === 'mobile' }">{{ t('شماره موبایل', 'Mobile number') }}<input v-model="form.mobile" dir="ltr" inputmode="numeric" maxlength="15" placeholder="09121234567" /></label>
    </fieldset>
    <p v-if="error" class="tr-msg error" role="alert">{{ error }}</p>
    <div class="tr-buttons">
      <button type="submit" :disabled="busy">{{ t('ذخیره (Ctrl+Enter)', 'Save (Ctrl+Enter)') }}</button>
      <button type="button" class="tr-link" @click="emit('cancel')">{{ t('انصراف (Esc)', 'Cancel (Esc)') }}</button>
    </div>
  </form>
</template>

<style scoped src="./personForm.css"></style>
<style scoped>
.kind { display: flex; gap: 1.25rem; align-items: center; align-self: end; flex-wrap: wrap; }
.full { grid-column: 1 / -1; }
.groups { display: flex; flex-wrap: wrap; gap: .5rem 1.5rem; align-items: center; padding: .5rem .75rem; border-radius: 6px; background: #f5f8ff; border: 1px solid #d9e2ec; }
.groups.bad { border-color: #d64545; background: #fdecea; }
/* Two boxes that read as one number: area code + phone number (always left to right). */
.joined { display: flex; gap: .25rem; align-items: stretch; }
.joined input { flex: 1; min-width: 0; }
.joined .area { flex: 0 0 4.2rem; text-align: center; }
</style>
