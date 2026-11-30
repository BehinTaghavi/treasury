<script setup lang="ts">
/**
 * «ذینفع جدید» from inside the payment request (owner's answer to QD3, 30 Nov 2026): when the beneficiary is not yet defined, the
 * requester opens this form with the button beside the beneficiary or with F2, enters the beneficiary's particulars, bank account and
 * Sheba, and the beneficiary is saved in Basic Information → «ذینفعان» (reference-svc, same rules as there: new-version manual item 14,
 * owner's report no. 2 item 7). The fields are those of the Basic Information form (frontend/remotes/basic-info/src/organization/Beneficiaries.vue).
 */
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { createApi, toLatinDigits, translate, type Locale } from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'

interface Detail { code: string; name: string; type: string | null; isActive: boolean }
interface Entry { id: string; name: string; isActive?: boolean }

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; banks: Entry[] }>(),
  { apiBase: '', locale: 'fa', token: undefined })
const emit = defineEmits<{ saved: [id: string]; close: [] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)

const form = reactive({
  detailCode: '', legalName: '', kind: 'Natural' as 'Natural' | 'Legal', nationalId: '', postalAddress: '', postalCode: '',
  bankId: '', branchName: '', accountNumber: '', sheba: '', phone: '',
})
const details = ref<Detail[]>([])
const busy = ref(false)
const error = ref('')
const first = ref<HTMLElement | null>(null)
const detailChoices = computed<Choice[]>(() => details.value.map(d => ({ value: d.code, label: d.name, hint: d.code, muted: !d.isActive })))
const bankChoices = computed<Choice[]>(() => props.banks.filter(b => b.isActive !== false || b.id === form.bankId).map(b => ({ value: b.id, label: b.name })))

let timer: ReturnType<typeof setTimeout> | undefined
async function searchDetails(text: string) {
  const q = new URLSearchParams({ take: '50' })
  if (text.trim()) q.set('search', text.trim())
  const r = await api.get<Detail[]>(`/api/reference/ledger/details?${q}`)
  details.value = r.ok ? r.value : []
}
function onDetailSearch(text: string) {
  clearTimeout(timer)
  timer = setTimeout(() => searchDetails(text), 250)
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
  error.value = ''
  if (!form.detailCode) { error.value = translate('Beneficiary.DetailRequired', props.locale); return }
  const clean = (s: string) => toLatinDigits(s.trim()) || null
  const body = {
    detailCode: form.detailCode, legalName: form.legalName.trim() || null, kind: form.kind, nationalId: clean(form.nationalId),
    postalAddress: form.postalAddress.trim() || null, postalCode: clean(form.postalCode), bankId: form.bankId || null,
    branchName: form.branchName.trim() || null, accountNumber: clean(form.accountNumber), sheba: clean(form.sheba), phone: clean(form.phone),
  }
  busy.value = true
  const r = await api.post<string>('/api/reference/beneficiaries', body)
  busy.value = false
  if (!r.ok) { error.value = translate(r.code, props.locale); return }
  emit('saved', r.value)
}

function onKey(e: KeyboardEvent) {
  if (e.key === 'Escape') { e.preventDefault(); emit('close') }
  else if (e.key === 'Enter' && e.ctrlKey) { e.preventDefault(); void save() }
}

onMounted(async () => {
  void searchDetails('')
  await nextTick()
  first.value?.querySelector<HTMLElement>('input, button')?.focus()
})
</script>

<template>
  <div class="tr-overlay" @click.self="emit('close')">
    <form class="tr-dialog tr-form" role="dialog" aria-modal="true" :aria-label="t('ذینفع جدید', 'New beneficiary')" @keydown="onKey" @submit.prevent="save">
      <h3>{{ t('تعریف ذینفع جدید', 'New beneficiary') }}</h3>
      <p class="muted small">{{ t('ذینفع در اطلاعات پایه ← «ذینفعان» هم ثبت می‌شود و در درخواست انتخاب می‌شود.', 'The beneficiary is also saved in Basic Information → Beneficiaries and chosen on the request.') }}</p>
      <fieldset ref="first">
        <label class="req wide">{{ t('حساب تفصیل ذینفع', 'Detail account') }}
          <SearchSelect :model-value="form.detailCode" :options="detailChoices" remote required :aria-label="t('حساب تفصیل ذینفع', 'Detail account')"
                        :none-text="t('تفصیلی پیدا نشد؛ ذینفع جدید ابتدا در سیستم مالی تعریف شود', 'Not found; define the beneficiary in the accounting system first')"
                        @search="onDetailSearch" @update:model-value="onDetail" />
        </label>
        <label class="req wide">{{ t('عنوان حقوقی ثبت‌شده (روی چک)', 'Registered legal title (printed on cheques)') }}
          <input v-model="form.legalName" maxlength="150" autocomplete="off" />
        </label>
        <div class="kind">
          <label class="tr-check"><input v-model="form.kind" type="radio" value="Natural" /> {{ t('شخص حقیقی', 'Person') }}</label>
          <label class="tr-check"><input v-model="form.kind" type="radio" value="Legal" /> {{ t('شخص حقوقی', 'Company / organisation') }}</label>
        </div>
        <label class="req">{{ form.kind === 'Natural' ? t('کد ملی (۱۰ رقم)', 'National code (10 digits)') : t('شناسه ملی (۱۱ رقم)', 'National ID (11 digits)') }}
          <input v-model="form.nationalId" dir="ltr" inputmode="numeric" :maxlength="form.kind === 'Natural' ? 10 : 11" autocomplete="off" />
        </label>
        <label class="wide">{{ t('نشانی پستی', 'Postal address') }} <input v-model="form.postalAddress" maxlength="300" /></label>
        <label>{{ t('کد پستی (۱۰ رقم)', 'Postal code (10 digits)') }} <input v-model="form.postalCode" dir="ltr" inputmode="numeric" maxlength="11" /></label>
        <label>{{ t('نام بانک', 'Bank') }}
          <SearchSelect v-model="form.bankId" :options="bankChoices" :empty-label="t('ندارد', 'None')" :aria-label="t('نام بانک', 'Bank')" />
        </label>
        <label>{{ t('نام شعبه', 'Branch') }} <input v-model="form.branchName" maxlength="100" /></label>
        <label>{{ t('شماره حساب', 'Account number') }} <input v-model="form.accountNumber" dir="ltr" maxlength="40" /></label>
        <label class="wide">{{ t('شماره شبا', 'Sheba (IBAN)') }} <input v-model="form.sheba" dir="ltr" placeholder="IR00 0000 0000 0000 0000 0000 00" maxlength="40" /></label>
        <label>{{ t('شماره تلفن تماس', 'Phone') }} <input v-model="form.phone" dir="ltr" maxlength="20" /></label>
      </fieldset>
      <p v-if="error" class="tr-msg error" role="alert">{{ error }}</p>
      <div class="tr-buttons">
        <button type="submit" :disabled="busy">{{ t('ثبت ذینفع (Ctrl+Enter)', 'Save beneficiary (Ctrl+Enter)') }}</button>
        <button type="button" class="tr-secondary" @click="emit('close')">{{ t('انصراف (Esc)', 'Cancel (Esc)') }}</button>
      </div>
    </form>
  </div>
</template>

<style scoped src="./requests.css"></style>
<style scoped>
.tr-overlay { position: fixed; inset: 0; z-index: 50; background: rgba(15, 23, 42, .45); display: flex; align-items: flex-start; justify-content: center; overflow-y: auto; padding: 1rem; }
.tr-dialog { background: #fff; border-radius: 10px; padding: 1rem; width: min(52rem, 100%); margin: 0; box-shadow: 0 10px 30px rgba(0, 0, 0, .25); }
.kind { display: flex; gap: 1.25rem; align-items: center; align-self: end; flex-wrap: wrap; }
@media (max-width: 480px) { .tr-overlay { padding: .5rem; } .tr-dialog { padding: .75rem; } }
</style>
