<script setup lang="ts">
/**
 * Requesters of funds (درخواست کنندگان وجوه), new-version manual item 13: the person's تفصیل (the name comes from it), department and
 * cost centre. The department is optional (owner, 13 Nov 2026: Iran Nazho Co. has no departments); when it lists cost centres, the
 * requester's is one of them.
 * Owner, 30 Nov 2026:
 * - a list box «نوع حساب تفصیل», as on «ذینفعان», fills the list box of the requester's تفصیل with that type; the types offered are
 *   those of staff (usually) and of persons (now and then);
 * - «شماره درخواست کننده» is replaced by the list box «حساب تفصیل»; the number is given by the server and no longer typed.
 */
import { computed, onMounted, reactive, ref } from 'vue'
import { createApi, translate, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import { searchKey } from '../text'

interface Department { id: string; number: number; name: string; costCenterCodes: string[]; isActive: boolean }
interface Requester { id: string; number: number; fullName: string; departmentId: string | null; costCenterCode: string; isActive: boolean; isInUse: boolean; version: number; personDetailCode: string | null }
interface Detail { code: string; name: string; isActive: boolean }
interface DetailType { type: string; activeCount: number; role: string | null }

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined }>(), { apiBase: '', locale: 'fa', token: undefined })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const num = (n: number) => n.toLocaleString(fa.value ? 'fa-IR' : 'en-US', { useGrouping: false })
const base = '/api/reference/requesters'
/** Owner, 30 Nov 2026: a requester's تفصیل is usually of a staff type and now and then of a persons type. */
const RequesterRoles = ['Staff', 'PersonOrCompany']

const requesters = ref<Requester[]>([])
const departments = ref<Department[]>([])
const centers = ref<Detail[]>([])
const departmentFilter = ref('')
const search = ref('')
const editing = ref<Requester | null>(null)
const showForm = ref(false)
const busy = ref(false)
const message = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)
const form = reactive({ personDetailCode: '', departmentId: '', costCenterCode: '' })
const staff = ref<Detail[]>([])
const staffChoices = computed<Choice[]>(() => staff.value.map(d => ({ value: d.code, label: d.name, hint: d.code, muted: !d.isActive })))
const chosenName = computed(() => staff.value.find(d => d.code === form.personDetailCode)?.name ?? '')
const detailTypes = ref<DetailType[]>([])
const detailType = ref('')
/** The types of تفصیل of staff and persons, with how many active تفصیل each has; staff types first. */
const typeChoices = computed<Choice[]>(() => detailTypes.value
  .filter(x => x.role !== null && RequesterRoles.includes(x.role))
  .sort((a, b) => RequesterRoles.indexOf(a.role!) - RequesterRoles.indexOf(b.role!))
  .map(x => ({ value: x.type, label: x.type, hint: num(x.activeCount) })))

/** تفصیل of staff and persons, of the chosen type if one is chosen, searched on the server; the chosen one stays in the list. */
async function searchStaff(text: string) {
  const q = new URLSearchParams({ roles: RequesterRoles.join(','), take: '50' })
  if (text.trim()) q.set('search', text.trim())
  if (detailType.value) q.set('type', detailType.value)
  const r = await api.get<Detail[]>(`/api/reference/ledger/details?${q}`)
  const found = r.ok ? r.value : []
  if (form.personDetailCode && !found.some(d => d.code === form.personDetailCode)) {
    const one = await api.get<Detail>(`/api/reference/ledger/details/${encodeURIComponent(form.personDetailCode)}`)
    if (one.ok) found.unshift(one.value)
  }
  staff.value = found
}
let timer: ReturnType<typeof setTimeout> | undefined
function onStaffSearch(text: string) {
  clearTimeout(timer)
  timer = setTimeout(() => searchStaff(text), 250)
}
function onType(type: string) {
  detailType.value = type
  void searchStaff('')
}

const fail = (code: string) => { message.value = { kind: 'error', text: translate(code, props.locale) } }
const department = (id: string | null) => departments.value.find(d => d.id === id)
const centerName = (code: string) => centers.value.find(c => c.code === code)?.name ?? ''
const departmentChoices = computed<Choice[]>(() => departments.value.filter(d => d.isActive || d.id === form.departmentId).map(d => ({ value: d.id, label: d.name, hint: num(d.number) })))
const filterChoices = computed<Choice[]>(() => departments.value.map(d => ({ value: d.id, label: d.name, hint: num(d.number) })))
/** The chosen department's cost centres, or every cost centre when it lists none. */
const centerChoices = computed<Choice[]>(() => {
  const listed = department(form.departmentId)?.costCenterCodes ?? []
  return centers.value.filter(c => (listed.length ? listed.includes(c.code) : c.isActive) || c.code === form.costCenterCode)
    .map(c => ({ value: c.code, label: c.name, hint: c.code, muted: !c.isActive }))
})
const shown = computed(() => {
  const q = searchKey(search.value)
  return requesters.value.filter(r => (!departmentFilter.value || r.departmentId === departmentFilter.value)
    && (!q || searchKey(r.fullName).includes(q) || (r.personDetailCode ?? '').includes(q) || r.costCenterCode.includes(q)))
})

async function load() {
  const [r, d, c, y] = await Promise.all([
    api.get<Requester[]>(`${base}?includeInactive=true`),
    api.get<Department[]>('/api/reference/departments?includeInactive=true'),
    api.get<Detail[]>('/api/reference/ledger/details?costCentersOnly=true&includeInactive=true&take=1000'),
    api.get<DetailType[]>('/api/reference/ledger/detail-types'),
  ])
  if (r.ok) requesters.value = r.value
  else fail(r.code)
  if (d.ok) departments.value = d.value
  if (c.ok) centers.value = c.value
  if (y.ok) detailTypes.value = y.value
}

function onDepartment(id: string) {
  form.departmentId = id
  const listed = department(id)?.costCenterCodes ?? []
  if (listed.length === 1) form.costCenterCode = listed[0]!
  else if (listed.length && !listed.includes(form.costCenterCode)) form.costCenterCode = ''
}

function startNew() {
  Object.assign(form, { personDetailCode: '', departmentId: '', costCenterCode: '' })
  if (departmentFilter.value) onDepartment(departmentFilter.value)
  editing.value = null
  showForm.value = true
  message.value = null
  detailType.value = ''
  void searchStaff('')
}

function startEdit(r: Requester) {
  Object.assign(form, { personDetailCode: r.personDetailCode ?? '', departmentId: r.departmentId ?? '', costCenterCode: r.costCenterCode })
  editing.value = r
  showForm.value = true
  message.value = null
  detailType.value = ''
  void searchStaff('')
}

async function save() {
  if (busy.value) return
  // No number: a new requester gets the next free one, an edited one keeps its own (owner, 30 Nov 2026).
  const body = { number: null, personDetailCode: form.personDetailCode, departmentId: form.departmentId || null, costCenterCode: form.costCenterCode }
  const name = chosenName.value
  busy.value = true
  const r = editing.value
    ? await api.put<string>(`${base}/${editing.value.id}`, { form: body, version: editing.value.version })
    : await api.post<string>(base, body)
  busy.value = false
  if (!r.ok) return fail(r.code)
  message.value = { kind: 'ok', text: t(`«${name}» ثبت شد.`, `"${name}" saved.`) }
  showForm.value = false
  await load()
}

async function change(r: Requester, what: 'activate' | 'deactivate' | 'delete') {
  if (what === 'delete' && !window.confirm(t(`«${r.fullName}» حذف شود؟`, `Delete "${r.fullName}"?`))) return
  const res = await api.post<string>(`${base}/${r.id}/${what}`, { version: r.version })
  if (!res.ok) return fail(res.code)
  message.value = { kind: 'ok', text: what === 'delete' ? t('حذف شد.', 'Deleted.') : what === 'activate' ? t('فعال شد.', 'Switched on.') : t('غیرفعال شد.', 'Switched off.') }
  await load()
}

onMounted(load)
</script>

<template>
  <div>
    <h3>{{ t('درخواست کنندگان وجوه', 'Requesters of funds') }}</h3>
    <button type="button" class="tr-new" @click="startNew">{{ t('درخواست کنندهٔ جدید', 'New requester') }}</button>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

    <form v-if="showForm" class="tr-form" @submit.prevent="save">
      <fieldset>
        <legend>{{ editing ? t('ویرایش درخواست کننده', 'Edit requester') : t('درخواست کنندهٔ جدید', 'New requester') }}</legend>
        <label v-if="typeChoices.length">{{ t('نوع حساب تفصیل', 'Type of detail account') }}
          <SearchSelect :model-value="detailType" :options="typeChoices" :empty-label="t('— کارکنان و اشخاص —', '— staff and persons —')" :aria-label="t('نوع حساب تفصیل', 'Type of detail account')"
                        @update:model-value="onType" />
        </label>
        <label class="req wide"><span>{{ t('حساب تفصیل', 'Detail account') }} <span class="star">*</span></span>
          <SearchSelect v-model="form.personDetailCode" :options="staffChoices" remote required :aria-label="t('حساب تفصیل', 'Detail account')"
                        :none-text="t('تفصیلی از نوع کارکنان یا اشخاص پیدا نشد؛ شخص جدید ابتدا در سیستم مالی تعریف شود', 'No staff or persons detail account found; define the person in the accounting system first')"
                        @search="onStaffSearch" />
          <small v-if="editing && !editing.personDetailCode" class="muted">{{ t(`نام قبلی: ${editing.fullName}؛ تفصیل او را انتخاب کنید.`, `Earlier name: ${editing.fullName}; choose the detail account.`) }}</small>
        </label>
        <label>{{ t('واحد سازمانی', 'Department') }}
          <SearchSelect :model-value="form.departmentId" :options="departmentChoices" :empty-label="t('ندارد', 'None')" :aria-label="t('واحد سازمانی', 'Department')" @update:model-value="onDepartment" />
        </label>
        <label class="req"><span>{{ t('مرکز هزینه', 'Cost centre') }} <span class="star">*</span></span>
          <SearchSelect v-model="form.costCenterCode" :options="centerChoices" required :aria-label="t('مرکز هزینه', 'Cost centre')" :none-text="t('مرکز هزینه‌ای پیدا نشد', 'No cost centre found')" />
        </label>
      </fieldset>
      <div class="tr-buttons">
        <button type="submit" :disabled="busy">{{ t('ذخیره', 'Save') }}</button>
        <button type="button" class="tr-link" @click="showForm = false">{{ t('انصراف', 'Cancel') }}</button>
      </div>
    </form>

    <template v-if="requesters.length">
      <div class="tr-search">
        <label>{{ t('واحد سازمانی', 'Department') }}<SearchSelect v-model="departmentFilter" :options="filterChoices" :empty-label="t('همه', 'All')" :aria-label="t('واحد سازمانی', 'Department')" /></label>
        <label>{{ t('جستجو', 'Search') }}<input v-model="search" type="search" autocomplete="off" /></label>
        <button type="button" class="tr-secondary" :disabled="!search && !departmentFilter" @click="search = ''; departmentFilter = ''">{{ t('نمایش همه', 'Show all') }}</button>
      </div>
      <div style="overflow-x:auto">
        <table class="tr-table">
          <thead><tr><th>{{ t('حساب تفصیل', 'Detail account') }}</th><th>{{ t('نام و نام خانوادگی', 'Name') }}</th><th>{{ t('واحد سازمانی', 'Department') }}</th><th>{{ t('مرکز هزینه', 'Cost centre') }}</th><th>{{ t('وضعیت', 'Status') }}</th><th /></tr></thead>
          <tbody>
            <tr v-for="r in shown" :key="r.id" :class="{ inactive: !r.isActive }">
              <td dir="ltr">{{ r.personDetailCode }}</td>
              <td>{{ r.fullName }}</td>
              <td>{{ department(r.departmentId)?.name }}</td>
              <td><span dir="ltr">{{ r.costCenterCode }}</span> <small class="muted">{{ centerName(r.costCenterCode) }}</small></td>
              <td>{{ r.isActive ? t('فعال', 'Active') : t('غیرفعال', 'Inactive') }} <span v-if="r.isInUse" class="tr-tag">{{ t('در حال استفاده', 'in use') }}</span></td>
              <td class="tr-actions">
                <button type="button" class="tr-link" @click="startEdit(r)">{{ t('ویرایش', 'Edit') }}</button>
                <button type="button" class="tr-link" @click="change(r, r.isActive ? 'deactivate' : 'activate')">{{ r.isActive ? t('غیرفعال کردن', 'Switch off') : t('فعال کردن', 'Switch on') }}</button>
                <button v-if="!r.isInUse" type="button" class="tr-link danger" @click="change(r, 'delete')">{{ t('حذف', 'Delete') }}</button>
              </td>
            </tr>
            <tr v-if="!shown.length"><td colspan="6" class="muted">{{ t('موردی پیدا نشد.', 'Nothing found.') }}</td></tr>
          </tbody>
        </table>
      </div>
    </template>
  </div>
</template>

<style scoped src="./organization.css"></style>
