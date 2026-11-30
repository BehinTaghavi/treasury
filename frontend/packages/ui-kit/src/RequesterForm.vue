<script setup lang="ts">
/**
 * The form of a requester of funds (درخواست کنندگان وجوه, new-version manual item 13), shared by Basic Information and the F2 dialogs of
 * the operation forms (owner, 30 Nov 2026: «از کلید F2 برای تعریف درخواست کننده جدید … با همان مکانیزم استفاده … گردد»): the person's
 * تفصیل (the name comes from it), department and cost centre. The department is optional (owner, 13 Nov 2026: Iran Nazho Co. has no
 * departments); when it lists cost centres, the requester's is one of them.
 * Owner, 30 Nov 2026:
 * - «نوع حساب تفصیل», as on «ذینفعان», fills the list box of the requester's تفصیل with that type; it offers every type of the
 *   accounting system's list (companies name them in their own way), staff first («معمولا کارکنان») and then persons («ندرتا اشخاص»);
 * - «شماره درخواست کننده» is replaced by the list box «حساب تفصیل»; the number is given by the server and no longer typed.
 * Ctrl+Enter saves, Esc cancels.
 */
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { createApi } from './api'
import { translate } from './i18n'
import type { Locale } from './format'
import { RequesterRoles, typeChoices, type DetailType } from './parties'
import SearchSelect, { type Choice } from './SearchSelect.vue'

export interface Requester {
  id: string; number: number; fullName: string; departmentId: string | null; costCenterCode: string; isActive: boolean; isInUse: boolean
  version: number; personDetailCode: string | null
}
interface Department { id: string; number: number; name: string; costCenterCodes: string[]; isActive: boolean }
interface Detail { code: string; name: string; isActive: boolean }

const props = withDefaults(defineProps<{
  apiBase?: string; locale?: Locale; token?: () => string | undefined
  /** The requester being corrected; null: a new one. */
  editing?: Requester | null
  /** The department a new requester starts in (the one the list is filtered on). */
  departmentId?: string
}>(), { apiBase: '', locale: 'fa', token: undefined, editing: null, departmentId: '' })
const emit = defineEmits<{ saved: [id: string, name: string]; cancel: [] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const num = (n: number) => n.toLocaleString(fa.value ? 'fa-IR' : 'en-US', { useGrouping: false })

const departments = ref<Department[]>([])
const centers = ref<Detail[]>([])
const people = ref<Detail[]>([])
const detailTypes = ref<DetailType[]>([])
const detailType = ref('')
const busy = ref(false)
const error = ref('')
const root = ref<HTMLElement | null>(null)
const form = reactive({
  personDetailCode: props.editing?.personDetailCode ?? '', departmentId: props.editing?.departmentId ?? '', costCenterCode: props.editing?.costCenterCode ?? '',
})
const personChoices = computed<Choice[]>(() => people.value.map(d => ({ value: d.code, label: d.name, hint: d.code, muted: !d.isActive })))
const chosenName = computed(() => people.value.find(d => d.code === form.personDetailCode)?.name ?? '')
const types = computed<Choice[]>(() => typeChoices(detailTypes.value, RequesterRoles, n => n.toLocaleString(fa.value ? 'fa-IR' : 'en-US')))
const department = (id: string | null) => departments.value.find(d => d.id === id)
const departmentChoices = computed<Choice[]>(() => departments.value.filter(d => d.isActive || d.id === form.departmentId).map(d => ({ value: d.id, label: d.name, hint: num(d.number) })))
/** The chosen department's cost centres, or every cost centre when it lists none. */
const centerChoices = computed<Choice[]>(() => {
  const listed = department(form.departmentId)?.costCenterCodes ?? []
  return centers.value.filter(c => (listed.length ? listed.includes(c.code) : c.isActive) || c.code === form.costCenterCode)
    .map(c => ({ value: c.code, label: c.name, hint: c.code, muted: !c.isActive }))
})

/** تفصیل of the chosen type (any type when none is chosen), searched on the server; the chosen one stays in the list. */
async function searchPeople(text: string) {
  const q = new URLSearchParams({ take: '50' })
  if (text.trim()) q.set('search', text.trim())
  if (detailType.value) q.set('type', detailType.value)
  const r = await api.get<Detail[]>(`/api/reference/ledger/details?${q}`)
  const found = r.ok ? r.value : []
  if (form.personDetailCode && !found.some(d => d.code === form.personDetailCode)) {
    const one = await api.get<Detail>(`/api/reference/ledger/details/${encodeURIComponent(form.personDetailCode)}`)
    if (one.ok) found.unshift(one.value)
  }
  people.value = found
}
let timer: ReturnType<typeof setTimeout> | undefined
function onPeopleSearch(text: string) {
  clearTimeout(timer)
  timer = setTimeout(() => searchPeople(text), 250)
}
function onType(type: string) {
  detailType.value = type
  void searchPeople('')
}

function onDepartment(id: string) {
  form.departmentId = id
  const listed = department(id)?.costCenterCodes ?? []
  if (listed.length === 1) form.costCenterCode = listed[0]!
  else if (listed.length && !listed.includes(form.costCenterCode)) form.costCenterCode = ''
}

async function save() {
  if (busy.value) return
  // No number: a new requester gets the next free one, an edited one keeps its own (owner, 30 Nov 2026).
  const body = { number: null, personDetailCode: form.personDetailCode, departmentId: form.departmentId || null, costCenterCode: form.costCenterCode }
  const name = chosenName.value
  busy.value = true
  const r = props.editing
    ? await api.put<string>(`/api/reference/requesters/${props.editing.id}`, { form: body, version: props.editing.version })
    : await api.post<string>('/api/reference/requesters', body)
  busy.value = false
  if (!r.ok) { error.value = translate(r.code, props.locale); return }
  error.value = ''
  emit('saved', props.editing?.id ?? r.value, name)
}

function onKey(e: KeyboardEvent) {
  if (e.key === 'Escape') { e.preventDefault(); emit('cancel') }
  else if (e.key === 'Enter' && e.ctrlKey) { e.preventDefault(); void save() }
}

onMounted(async () => {
  const [d, c, y] = await Promise.all([
    api.get<Department[]>('/api/reference/departments?includeInactive=true'),
    api.get<Detail[]>('/api/reference/ledger/details?costCentersOnly=true&includeInactive=true&take=1000'),
    api.get<DetailType[]>('/api/reference/ledger/detail-types'),
  ])
  if (d.ok) departments.value = d.value
  if (c.ok) centers.value = c.value
  if (y.ok) detailTypes.value = y.value
  if (!props.editing && props.departmentId) onDepartment(props.departmentId)
  void searchPeople('')
  await nextTick()
  root.value?.querySelector<HTMLElement>('input')?.focus()
})
</script>

<template>
  <form ref="root" class="tr-form" @keydown="onKey" @submit.prevent="save">
    <fieldset>
      <legend>{{ editing ? t('ویرایش درخواست کننده', 'Edit requester') : t('درخواست کنندهٔ جدید', 'New requester') }}</legend>
      <label v-if="types.length">{{ t('نوع حساب تفصیل', 'Type of detail account') }}
        <SearchSelect :model-value="detailType" :options="types" :empty-label="t('— همهٔ انواع —', '— every type —')" :aria-label="t('نوع حساب تفصیل', 'Type of detail account')"
                      @update:model-value="onType" />
      </label>
      <label class="req wide"><span>{{ t('حساب تفصیل', 'Detail account') }} <span class="star">*</span></span>
        <SearchSelect v-model="form.personDetailCode" :options="personChoices" remote required :aria-label="t('حساب تفصیل', 'Detail account')"
                      :none-text="t('تفصیلی پیدا نشد؛ شخص جدید ابتدا در سیستم مالی تعریف شود', 'Not found; define the person in the accounting system first')"
                      @search="onPeopleSearch" />
        <small v-if="editing && !editing.personDetailCode" class="muted">{{ t(`نام قبلی: ${editing.fullName}؛ تفصیل او را انتخاب کنید.`, `Earlier name: ${editing.fullName}; choose the detail account.`) }}</small>
      </label>
      <label>{{ t('واحد سازمانی', 'Department') }}
        <SearchSelect :model-value="form.departmentId" :options="departmentChoices" :empty-label="t('ندارد', 'None')" :aria-label="t('واحد سازمانی', 'Department')" @update:model-value="onDepartment" />
      </label>
      <label class="req"><span>{{ t('مرکز هزینه', 'Cost centre') }} <span class="star">*</span></span>
        <SearchSelect v-model="form.costCenterCode" :options="centerChoices" required :aria-label="t('مرکز هزینه', 'Cost centre')" :none-text="t('مرکز هزینه‌ای پیدا نشد', 'No cost centre found')" />
      </label>
    </fieldset>
    <p v-if="error" class="tr-msg error" role="alert">{{ error }}</p>
    <div class="tr-buttons">
      <button type="submit" :disabled="busy">{{ t('ذخیره (Ctrl+Enter)', 'Save (Ctrl+Enter)') }}</button>
      <button type="button" class="tr-link" @click="emit('cancel')">{{ t('انصراف (Esc)', 'Cancel (Esc)') }}</button>
    </div>
  </form>
</template>

<style scoped src="./personForm.css"></style>
