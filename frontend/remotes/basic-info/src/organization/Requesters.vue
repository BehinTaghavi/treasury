<script setup lang="ts">
/**
 * Requesters of funds (درخواست کنندگان وجوه), new-version manual item 13: the list, filtered by department, and the form
 * (`@treasury/ui-kit/RequesterForm.vue`, shared with the F2 dialogs of the operation forms since 30 Nov 2026; what the form asks and
 * why is written there).
 */
import { computed, onMounted, ref } from 'vue'
import { createApi, translate, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import RequesterForm, { type Requester } from '@treasury/ui-kit/RequesterForm.vue'
import { searchKey } from '../text'

interface Department { id: string; number: number; name: string; costCenterCodes: string[]; isActive: boolean }
interface Detail { code: string; name: string; isActive: boolean }

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined }>(), { apiBase: '', locale: 'fa', token: undefined })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const num = (n: number) => n.toLocaleString(fa.value ? 'fa-IR' : 'en-US', { useGrouping: false })
const base = '/api/reference/requesters'

const requesters = ref<Requester[]>([])
const departments = ref<Department[]>([])
const centers = ref<Detail[]>([])
const departmentFilter = ref('')
const search = ref('')
const editing = ref<Requester | null>(null)
const showForm = ref(false)
/** A new key opens a fresh form each time. */
const formKey = ref(0)
const message = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)

const fail = (code: string) => { message.value = { kind: 'error', text: translate(code, props.locale) } }
const department = (id: string | null) => departments.value.find(d => d.id === id)
const centerName = (code: string) => centers.value.find(c => c.code === code)?.name ?? ''
const filterChoices = computed<Choice[]>(() => departments.value.map(d => ({ value: d.id, label: d.name, hint: num(d.number) })))
const shown = computed(() => {
  const q = searchKey(search.value)
  return requesters.value.filter(r => (!departmentFilter.value || r.departmentId === departmentFilter.value)
    && (!q || searchKey(r.fullName).includes(q) || (r.personDetailCode ?? '').includes(q) || r.costCenterCode.includes(q)))
})

async function load() {
  const [r, d, c] = await Promise.all([
    api.get<Requester[]>(`${base}?includeInactive=true`),
    api.get<Department[]>('/api/reference/departments?includeInactive=true'),
    api.get<Detail[]>('/api/reference/ledger/details?costCentersOnly=true&includeInactive=true&take=1000'),
  ])
  if (r.ok) requesters.value = r.value
  else fail(r.code)
  if (d.ok) departments.value = d.value
  if (c.ok) centers.value = c.value
}

function open(r: Requester | null) {
  editing.value = r
  formKey.value++
  showForm.value = true
  message.value = null
}

async function onSaved(_id: string, name: string) {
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
    <button type="button" class="tr-new" @click="open(null)">{{ t('درخواست کنندهٔ جدید', 'New requester') }}</button>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

    <RequesterForm v-if="showForm" :key="formKey" :api-base="apiBase" :locale="locale" :token="token" :editing="editing" :department-id="departmentFilter"
                   @saved="onSaved" @cancel="showForm = false" />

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
                <button type="button" class="tr-link" @click="open(r)">{{ t('ویرایش', 'Edit') }}</button>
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
