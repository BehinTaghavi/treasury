<script setup lang="ts">
/**
 * «مشخصات شرکت» — one page since the owner joined «اطلاعات شرکت» (16 Nov 2026) and «مشخصات شرکت» (18 Nov 2026) on 18 Nov 2026.
 * «اطلاعات شرکت» (owner, 16 Nov 2026): the company's name and its logo (آرم), scanned by the user and kept in Basic Information.
 * Both are shown at the top of every screen by the shell, which is told about a change with COMPANY_CHANGED_EVENT.
 * The official details (owner's answer to Q38: شناسه ملی, کد اقتصادی, شماره ثبت, نشانی, کد پستی, تلفن, آدرس سایت, ایمیل) are optional
 * and go on printed forms with the name and logo (Q37). Saved by reference-svc: one profile per client database.
 * «مشخصات شرکت» (owner, 18 Nov 2026): besides the address, the legal address («آدرس قانونی») with the city in a field of its own and
 * the postal code. The receipt screen ticks «خارج از مرکز» on a cheque whose bank is in another city than this city; the city is required.
 */
import { computed, onBeforeUnmount, onMounted, reactive, ref } from 'vue'
import {
  COMPANY_CHANGED_EVENT, COMPANY_DETAIL_FIELDS, COMPANY_LOGO_PATH, COMPANY_PATH, createApi, logoFileProblem, translate,
  type CompanyDetails, type CompanyInfo, type Locale,
} from '@treasury/ui-kit'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'

interface Entry { id: string; name: string; isActive: boolean; parentId: string | null }

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined }>(), { apiBase: '', locale: 'fa', token: undefined })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)

const noDetails = (): CompanyDetails => ({ nationalId: null, economicCode: null, registrationNumber: null, address: null, legalAddress: null, postalCode: null, phone: null, website: null, email: null })
const company = ref<CompanyInfo>({ name: '', hasLogo: false, version: 0, cityId: null, cityName: null, ...noDetails() })
const name = ref('')
/** The official details as typed; an empty box is "not entered". */
const details = reactive<Record<keyof CompanyDetails, string>>({ nationalId: '', economicCode: '', registrationNumber: '', address: '', legalAddress: '', postalCode: '', phone: '', website: '', email: '' })
/** The city of the legal address, chosen from Basic Information (the province only narrows the list). */
const provinces = ref<Entry[]>([])
const cities = ref<Entry[]>([])
const provinceId = ref('')
const cityId = ref('')
const provinceChoices = computed<Choice[]>(() => provinces.value.filter(p => p.isActive).map(p => ({ value: p.id, label: p.name })))
/** Cities of the chosen province (all cities when none is chosen); the saved city stays in the list even if switched off since. */
const cityChoices = computed<Choice[]>(() => cities.value
  .filter(c => (c.isActive || c.id === cityId.value) && (!provinceId.value || c.parentId === provinceId.value))
  .map(c => ({ value: c.id, label: c.name, muted: !c.isActive })))

function onProvince(id: string) {
  provinceId.value = id
  if (cityId.value && id && cities.value.find(c => c.id === cityId.value)?.parentId !== id) cityId.value = ''
}
/** The logo as stored; shown until another file is chosen. */
const storedLogo = ref('')
/** A file chosen but not saved yet, with its preview. */
const chosen = ref<File | null>(null)
const chosenPreview = ref('')
const loaded = ref(false)
const busy = ref(false)
const message = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)

const preview = computed(() => chosenPreview.value || storedLogo.value)
const formChanged = computed(() => name.value.trim() !== company.value.name || cityId.value !== (company.value.cityId ?? '')
  || COMPANY_DETAIL_FIELDS.some(f => details[f].trim() !== (company.value[f] ?? '')))
const changed = computed(() => formChanged.value || chosen.value !== null)
const fail = (code: string) => { message.value = { kind: 'error', text: translate(code, props.locale) } }

function headers(): Record<string, string> {
  const h: Record<string, string> = { 'Idempotency-Key': crypto.randomUUID() }
  const token = props.token?.()
  if (token) h.Authorization = `Bearer ${token}`
  return h
}

function forget(url: string) {
  if (url) URL.revokeObjectURL(url)
}

function dropChosen() {
  forget(chosenPreview.value)
  chosenPreview.value = ''
  chosen.value = null
}

/** The logo is fetched with the same credentials as the API (an <img> cannot send them) and shown from memory. */
async function loadLogo() {
  forget(storedLogo.value)
  storedLogo.value = ''
  if (!company.value.hasLogo) return
  try {
    const res = await fetch(`${props.apiBase}${COMPANY_LOGO_PATH}`, { headers: headers(), cache: 'no-store' })
    if (res.ok) storedLogo.value = URL.createObjectURL(await res.blob())
  } catch { /* the name is still shown */ }
}

async function loadPlaces() {
  const [p, c] = await Promise.all([api.get<Entry[]>('/api/reference/provinces'), api.get<Entry[]>('/api/reference/cities?includeInactive=true')])
  if (p.ok) provinces.value = p.value
  if (c.ok) cities.value = c.value
}

async function load(): Promise<boolean> {
  const r = await api.get<CompanyInfo>(COMPANY_PATH)
  if (!r.ok) { fail(r.code); return false }
  company.value = { ...noDetails(), ...r.value }
  name.value = r.value.name
  for (const f of COMPANY_DETAIL_FIELDS) details[f] = r.value[f] ?? ''
  cityId.value = r.value.cityId ?? ''
  provinceId.value = cities.value.find(x => x.id === cityId.value)?.parentId ?? ''
  loaded.value = true
  await loadLogo()
  return true
}

function choose(e: Event) {
  const input = e.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file) return
  const problem = logoFileProblem(file)
  if (problem) return fail(problem)
  dropChosen()
  chosen.value = file
  chosenPreview.value = URL.createObjectURL(file)
  message.value = null
}

async function save() {
  if (busy.value || !changed.value) return
  if (!name.value.trim()) return fail('Company.NameRequired')
  if (formChanged.value && !cityId.value) return fail('Company.CityRequired')
  busy.value = true
  try {
    // The name and details first (a logo belongs to a named company), then the logo with the profile's new version.
    if (formChanged.value) {
      const form = { name: name.value, cityId: cityId.value || null, ...Object.fromEntries(COMPANY_DETAIL_FIELDS.map(f => [f, details[f].trim() || null])) }
      const r = await api.put<string>(COMPANY_PATH, { form, version: company.value.version })
      if (!r.ok) return fail(r.code)
      if (!(await load())) return
    }
    if (chosen.value) {
      const body = new FormData()
      body.append('file', chosen.value)
      body.append('version', String(company.value.version))
      const res = await fetch(`${props.apiBase}${COMPANY_LOGO_PATH}`, { method: 'POST', headers: headers(), body }).catch(() => null)
      if (!res) return fail('Network.Error')
      if (!res.ok) {
        const problem = await res.json().catch(() => ({}))
        return fail((problem as { code?: string }).code ?? 'Unknown')
      }
      dropChosen()
      if (!(await load())) return
    }
    message.value = { kind: 'ok', text: t('مشخصات شرکت ثبت شد؛ نام و آرم در بالای همهٔ صفحه‌ها نمایش داده می‌شود.', "The company's particulars were saved; the name and logo are shown at the top of every screen.") }
  } finally {
    busy.value = false
    // Also after a half-finished save (name saved, logo refused): the bar shows what is stored.
    window.dispatchEvent(new CustomEvent(COMPANY_CHANGED_EVENT))
  }
}

async function removeLogo() {
  if (chosen.value) return dropChosen()
  if (busy.value || !company.value.hasLogo) return
  if (!window.confirm(t('آرم شرکت حذف شود؟', "Remove the company's logo?"))) return
  busy.value = true
  const r = await api.post<string>(`${COMPANY_LOGO_PATH}/remove`, { version: company.value.version })
  busy.value = false
  if (!r.ok) return fail(r.code)
  // What is typed but not saved yet stays in the boxes.
  const typed = { name: name.value, city: cityId.value, province: provinceId.value, ...details }
  await load()
  name.value = typed.name
  cityId.value = typed.city
  provinceId.value = typed.province
  for (const f of COMPANY_DETAIL_FIELDS) details[f] = typed[f]
  message.value = { kind: 'ok', text: t('آرم شرکت حذف شد.', 'Logo removed.') }
  window.dispatchEvent(new CustomEvent(COMPANY_CHANGED_EVENT))
}

onMounted(async () => { await loadPlaces(); await load() })
onBeforeUnmount(() => { forget(storedLogo.value); forget(chosenPreview.value) })
</script>

<template>
  <div>
    <h3>{{ t('مشخصات شرکت', 'Company particulars') }}</h3>
    <p class="muted">{{ t('نام و آرم شرکت در بالای همهٔ صفحه‌های سیستم نمایش داده می‌شود؛ مشخصات شرکت همراه با نام و آرم در بالای فرم‌های چاپی می‌آید. «شهر» آدرس قانونی، مرکز شرکت به حساب می‌آید: در دریافت چک، اگر شهر بانک چک با این شهر یکی نباشد، «خارج از مرکز» خودکار تیک می‌خورد.',
      "The company's name and logo are shown at the top of every screen; its details go with them at the top of printed forms. The city of the legal address is the company's centre: a received cheque whose bank is in another city is ticked \"out of town\" automatically.") }}</p>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
    <p v-if="loaded && company.version > 0 && !company.cityId" class="tr-msg warn">{{ t('شهر آدرس قانونی شرکت هنوز وارد نشده است.', "The city of the company's legal address is not entered yet.") }}</p>

    <form v-if="loaded" class="tr-form" @submit.prevent="save">
      <fieldset>
        <legend>{{ t('نام و آرم', 'Name and logo') }}</legend>
        <label class="req wide"><span>{{ t('نام شرکت', 'Company name') }} <span class="star">*</span></span>
          <VoiceInput v-model="name" maxlength="100" autocomplete="organization" :locale="locale" />
        </label>
        <div class="wide tr-logo">
          <span class="tr-logo-title">{{ t('آرم شرکت', 'Company logo') }}</span>
          <div class="tr-logo-box">
            <img v-if="preview" :src="preview" :alt="t('آرم شرکت', 'Company logo')" />
            <span v-else class="muted">{{ t('هنوز آرمی بارگذاری نشده است.', 'No logo yet.') }}</span>
          </div>
          <div class="tr-logo-actions">
            <label class="tr-upload">{{ preview ? t('تعویض آرم', 'Replace logo') : t('انتخاب فایل آرم', 'Choose the logo file') }}
              <input type="file" accept="image/png,image/jpeg" @change="choose" />
            </label>
            <button v-if="chosen || company.hasLogo" type="button" class="tr-link danger" :disabled="busy" @click="removeLogo">
              {{ chosen ? t('انصراف از این فایل', 'Discard this file') : t('حذف آرم', 'Remove logo') }}
            </button>
          </div>
          <small class="muted">{{ t('فایل اسکن شدهٔ آرم: PNG یا JPEG، حداکثر ۱ مگابایت.', 'The scanned logo: PNG or JPEG, at most 1 MB.') }}</small>
          <small v-if="chosen" class="tr-warn">{{ t('این فایل هنوز ثبت نشده است؛ «ثبت» را بزنید.', 'This file is not saved yet; press Save.') }}</small>
        </div>
      </fieldset>
      <fieldset>
        <legend>{{ t('مشخصات شرکت (اختیاری)', 'Company details (optional)') }}</legend>
        <label>{{ t('شناسه ملی (۱۱ رقم)', 'National ID (11 digits)') }}<input v-model="details.nationalId" dir="ltr" inputmode="numeric" maxlength="11" autocomplete="off" /></label>
        <label>{{ t('کد اقتصادی (۱۱ یا ۱۲ رقم)', 'Economic code (11 or 12 digits)') }}<input v-model="details.economicCode" dir="ltr" inputmode="numeric" maxlength="14" autocomplete="off" /></label>
        <label>{{ t('شماره ثبت', 'Registration number') }}<input v-model="details.registrationNumber" dir="ltr" inputmode="numeric" maxlength="10" autocomplete="off" /></label>
        <label class="wide">{{ t('نشانی', 'Address') }}<VoiceInput v-model="details.address" maxlength="300" autocomplete="street-address" :locale="locale" /></label>
        <label>{{ t('تلفن', 'Telephone') }}<input v-model="details.phone" dir="ltr" inputmode="tel" maxlength="24" autocomplete="tel" /></label>
        <label>{{ t('آدرس سایت', 'Website') }}<input v-model="details.website" dir="ltr" inputmode="url" maxlength="100" autocomplete="url" placeholder="www.example.ir" /></label>
        <label>{{ t('ایمیل', 'E-mail') }}<input v-model="details.email" dir="ltr" inputmode="email" maxlength="100" autocomplete="email" placeholder="info@example.ir" /></label>
      </fieldset>
      <fieldset>
        <legend>{{ t('آدرس قانونی شرکت', 'Legal address') }}</legend>
        <label class="wide">{{ t('آدرس قانونی', 'Legal address') }}<VoiceInput v-model="details.legalAddress" maxlength="300" :locale="locale" /></label>
        <label>{{ t('استان', 'Province') }}
          <SearchSelect :model-value="provinceId" :options="provinceChoices" :empty-label="t('— همه —', '— all —')" :aria-label="t('استان', 'Province')"
                        @update:model-value="onProvince" />
        </label>
        <label class="req"><span>{{ t('شهر', 'City') }} <span class="star">*</span></span>
          <SearchSelect v-model="cityId" :options="cityChoices" required :aria-label="t('شهر', 'City')"
                        :none-text="t('شهری پیدا نشد (اطلاعات پایه ← شهر)', 'No city found (Basic information → Cities)')" />
        </label>
        <label>{{ t('کد پستی (۱۰ رقم)', 'Postal code (10 digits)') }}<input v-model="details.postalCode" dir="ltr" inputmode="numeric" maxlength="11" autocomplete="postal-code" /></label>
      </fieldset>
      <div class="tr-buttons">
        <button type="submit" :disabled="busy || !changed">{{ t('ثبت', 'Save') }}</button>
      </div>
    </form>
  </div>
</template>

<style scoped src="./organization.css"></style>
<style scoped>
fieldset { grid-template-columns: repeat(2, minmax(13rem, 22rem)); }
.tr-logo { display: flex; flex-direction: column; gap: .4rem; font-size: .85rem; }
.tr-logo-box { width: 16rem; max-width: 100%; height: 9rem; display: flex; align-items: center; justify-content: center; background: #f5f7fa; border: 1px dashed #cbd2d9; border-radius: 8px; overflow: hidden; }
.tr-logo-box img { max-width: 100%; max-height: 100%; object-fit: contain; }
.tr-logo-actions { display: flex; align-items: center; gap: .75rem; }
.tr-upload { flex-direction: row; cursor: pointer; color: #1d4ed8; font-weight: 600; }
.tr-upload input { display: none; }
.tr-msg.warn { background: #fff4e5; color: #8a5300; }
</style>
