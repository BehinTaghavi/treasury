<script setup lang="ts">
/**
 * «ذینفعان / متعهدین / ضامنین» (new-version manual item 14 «مشخصات ذینفعان»; owner, 19 Nov 2026): the list of the three groups, with a
 * filter for each, and the form (`@treasury/ui-kit/PartyForm.vue`, shared with the F2 dialogs of the operation forms since 30 Nov 2026;
 * what the form asks and why is written there). Beneficiaries are offered on payment requests, obligors and guarantors on the receipt
 * of promissory notes. The list is always on the screen.
 */
import { computed, onMounted, ref } from 'vue'
import { createApi, translate, type Locale } from '@treasury/ui-kit'
import PartyForm, { type Party } from '@treasury/ui-kit/PartyForm.vue'
import { searchKey } from '../text'

type Beneficiary = Party
interface Entry { id: string; name: string; isActive: boolean }
type Group = 'isBeneficiary' | 'isObligor' | 'isGuarantor'

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined }>(), { apiBase: '', locale: 'fa', token: undefined })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const num = (n: number) => n.toLocaleString(fa.value ? 'fa-IR' : 'en-US')
const base = '/api/reference/beneficiaries'
const groups: { key: Group; one: [string, string]; many: [string, string] }[] = [
  { key: 'isBeneficiary', one: ['ذینفع', 'Beneficiary'], many: ['ذینفعان', 'Beneficiaries'] },
  { key: 'isObligor', one: ['متعهد', 'Obligor'], many: ['متعهدین', 'Obligors'] },
  { key: 'isGuarantor', one: ['ضامن', 'Guarantor'], many: ['ضامنین', 'Guarantors'] },
]

const beneficiaries = ref<Beneficiary[]>([])
const banks = ref<Entry[]>([])
const search = ref('')
const groupFilter = ref<'' | Group>('')
const editing = ref<Beneficiary | null>(null)
const showForm = ref(false)
/** A new key opens a fresh form each time. */
const formKey = ref(0)
const message = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)
/** A new entry opened from one group's list starts in that group. */
const newGroups = computed(() => (groupFilter.value ? { [groupFilter.value]: true } : { isBeneficiary: true }))

const fail = (code: string) => { message.value = { kind: 'error', text: translate(code, props.locale) } }
const bankName = (id: string | null) => banks.value.find(b => b.id === id)?.name ?? ''
const groupNames = (b: Beneficiary) => groups.filter(g => b[g.key]).map(g => (fa.value ? g.one[0] : g.one[1]))
const countOf = (g: Group) => beneficiaries.value.filter(b => b[g]).length
const shown = computed(() => {
  const q = searchKey(search.value)
  const inGroup = groupFilter.value ? beneficiaries.value.filter(b => b[groupFilter.value as Group]) : beneficiaries.value
  return q
    ? inGroup.filter(b => [b.legalName, b.detailName ?? '', b.detailCode, b.accountNumber ?? '', b.sheba ?? '', b.cardNumber ?? '', bankName(b.bankId), b.nationalId ?? '', b.mobile ?? ''].some(f => searchKey(f).includes(q)))
    : inGroup
})
/** IR + 24 digits written in groups of four, as on bank papers. */
const shebaText = (s: string | null) => (s ? s.replace(/(.{4})/g, '$1 ').trim() : '')
const cardText = (c: string | null | undefined) => (c ? c.replace(/(.{4})(?!$)/g, '$1-') : '')
const phoneText = (b: Beneficiary) => [b.phoneAreaCode, b.phone].filter(Boolean).join('-')

async function load() {
  const [b, k] = await Promise.all([api.get<Beneficiary[]>(`${base}?includeInactive=true`), api.get<Entry[]>('/api/reference/banks?includeInactive=true')])
  if (b.ok) beneficiaries.value = b.value
  else fail(b.code)
  if (k.ok) banks.value = k.value
}

function open(b: Beneficiary | null) {
  editing.value = b
  formKey.value++
  showForm.value = true
  message.value = null
}

async function onSaved(_id: string, name: string) {
  message.value = { kind: 'ok', text: t(`«${name}» ثبت شد و در فهرست پایین و در فهرست‌های انتخاب گروه خود دیده می‌شود.`, `"${name}" saved; it is in the list below and in its group's list boxes.`) }
  showForm.value = false
  await load()
}

async function change(b: Beneficiary, what: 'activate' | 'deactivate' | 'delete') {
  if (what === 'delete' && !window.confirm(t(`«${b.legalName}» حذف شود؟`, `Delete "${b.legalName}"?`))) return
  const r = await api.post<string>(`${base}/${b.id}/${what}`, { version: b.version })
  if (!r.ok) return fail(r.code)
  message.value = { kind: 'ok', text: what === 'delete' ? t('حذف شد.', 'Deleted.') : what === 'activate' ? t('فعال شد.', 'Switched on.') : t('غیرفعال شد.', 'Switched off.') }
  await load()
}

onMounted(load)
</script>

<template>
  <div>
    <h3>{{ t('ذینفعان / متعهدین / ضامنین', 'Beneficiaries / obligors / guarantors') }}</h3>
    <p class="muted small">{{ t('مشخصات هر سه گروه در همین فرم ثبت می‌شود و با تیک‌های بالای فرم از هم جدا می‌شوند: «ذینفعان» در درخواست وجه و «متعهدین» و «ضامنین» در دریافت سفته انتخاب می‌شوند.',
      'The three groups are entered on this form and told apart by the ticks at its top: beneficiaries are chosen on payment requests, obligors and guarantors on the receipt of promissory notes.') }}</p>
    <button type="button" class="tr-new" @click="open(null)">{{ t('جدید', 'New') }}</button>
    <p v-if="message && !showForm" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

    <PartyForm v-if="showForm" :key="formKey" :api-base="apiBase" :locale="locale" :token="token" :editing="editing" :groups="newGroups"
               @saved="onSaved" @cancel="showForm = false" />

    <h4>{{ t('فهرست ذینفعان، متعهدین و ضامنین تعریف‌شده', 'Defined beneficiaries, obligors and guarantors') }}</h4>
    <div class="tr-search">
      <div class="filter" role="group" :aria-label="t('گروه', 'Group')">
        <button type="button" :class="{ active: groupFilter === '' }" @click="groupFilter = ''">{{ t('همه', 'All') }} ({{ num(beneficiaries.length) }})</button>
        <button v-for="g in groups" :key="g.key" type="button" :class="{ active: groupFilter === g.key }" @click="groupFilter = g.key">
          {{ fa ? g.many[0] : g.many[1] }} ({{ num(countOf(g.key)) }})</button>
      </div>
      <label>{{ t('جستجو (نام، تفصیل، کد ملی، حساب، شبا، کارت، بانک، موبایل)', 'Search (name, detail, national code, account, Sheba, card, bank, mobile)') }}<input v-model="search" type="search" autocomplete="off" /></label>
      <button type="button" class="tr-secondary" :disabled="!search" @click="search = ''">{{ t('نمایش همه', 'Show all') }}</button>
      <span class="muted small">{{ t(`${num(shown.length)} از ${num(beneficiaries.length)}`, `${shown.length} of ${beneficiaries.length}`) }}</span>
    </div>
    <div style="overflow-x:auto">
      <table class="tr-table">
        <thead><tr><th>{{ t('نوع', 'Group') }}</th><th>{{ t('تفصیل', 'Detail') }}</th><th>{{ t('عنوان حقوقی', 'Legal title') }}</th><th>{{ t('کد / شناسه ملی', 'National code / ID') }}</th><th>{{ t('بانک / شعبه', 'Bank / branch') }}</th><th>{{ t('شماره حساب', 'Account') }}</th><th>{{ t('شبا', 'Sheba') }}</th><th>{{ t('شماره کارت', 'Card') }}</th><th>{{ t('تلفن / موبایل', 'Phone / mobile') }}</th><th>{{ t('وضعیت', 'Status') }}</th><th /></tr></thead>
        <tbody>
          <tr v-for="b in shown" :key="b.id" :class="{ inactive: !b.isActive }">
            <td><span v-for="n in groupNames(b)" :key="n" class="tr-tag">{{ n }}</span></td>
            <td><span dir="ltr">{{ b.detailCode }}</span> <small class="muted">{{ b.detailName }}</small></td>
            <td>{{ b.legalName }}</td>
            <td dir="ltr">{{ b.nationalId }}</td>
            <td>{{ bankName(b.bankId) }} <small v-if="b.branchName" class="muted">{{ b.branchName }}</small></td>
            <td dir="ltr">{{ b.accountNumber }}</td>
            <td dir="ltr" class="small nowrap">{{ shebaText(b.sheba) }}</td>
            <td dir="ltr" class="small nowrap">{{ cardText(b.cardNumber) }}</td>
            <td dir="ltr" class="nowrap">{{ phoneText(b) }}<br v-if="phoneText(b) && b.mobile" />{{ b.mobile }}</td>
            <td>{{ b.isActive ? t('فعال', 'Active') : t('غیرفعال', 'Inactive') }} <span v-if="b.isInUse" class="tr-tag">{{ t('در حال استفاده', 'in use') }}</span></td>
            <td class="tr-actions">
              <button type="button" class="tr-link" @click="open(b)">{{ t('ویرایش', 'Edit') }}</button>
              <button type="button" class="tr-link" @click="change(b, b.isActive ? 'deactivate' : 'activate')">{{ b.isActive ? t('غیرفعال کردن', 'Switch off') : t('فعال کردن', 'Switch on') }}</button>
              <button v-if="!b.isInUse" type="button" class="tr-link danger" @click="change(b, 'delete')">{{ t('حذف', 'Delete') }}</button>
            </td>
          </tr>
          <tr v-if="!shown.length"><td colspan="11" class="muted">{{ beneficiaries.length ? t('موردی پیدا نشد.', 'Nothing found.') : t('هنوز کسی تعریف نشده است؛ با دکمهٔ «جدید» شروع کنید.', 'Nobody yet; start with «New».') }}</td></tr>
        </tbody>
      </table>
    </div>
  </div>
</template>

<style scoped src="./organization.css"></style>
<style scoped>
.nowrap { white-space: nowrap; }
h4 { margin: 1.25rem 0 0; }
.filter { display: flex; flex-wrap: wrap; gap: .3rem; }
.filter button { background: #fff; color: #1f2933; border: 1px solid #cbd2d9; border-radius: 999px; padding: .3rem .8rem; }
.filter button.active { background: #e8effc; color: #1d4ed8; border-color: #93b4f5; font-weight: 600; }
</style>
