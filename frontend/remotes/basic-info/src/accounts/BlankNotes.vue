<script setup lang="ts">
/**
 * «دفتر سفته‌های سفید» (owner's answer to QE10, 29 Nov 2026), the twin of «دسته چک‌ها»: the batches of blank promissory notes the company
 * bought, with the serials printed on them («شماره خزانه»), how many, the ceiling printed on them («سقف مبلغ»: a note is never written for
 * more) and when and where they were bought. The note payment form offers the next unused note of a batch; a note is used once; a spoiled or
 * lost one is voided here with its reason. A batch is corrected or deleted only while none of its notes was used, and switched off and on.
 * Saved by cashflow-svc.
 */
import { computed, onMounted, reactive, ref } from 'vue'
import { createApi, formatAmount, normaliseJalali, parseAmount, searchKey, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'

interface Sheet { serial: number; serialText: string; use: 'Issued' | 'Voided'; reason: string | null }
interface Batch {
  id: string; firstSerial: number; lastSerial: number; serialDigits: number; firstText: string; lastText: string; ceiling: number; purchasedOn: string
  purchasedFrom: string | null; isActive: boolean; isInUse: boolean; count: number; used: number; remaining: number; nextSerial: number | null
  nextText: string | null; sheets: Sheet[]; version: number
}

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined }>(), { apiBase: '', locale: 'fa', token: undefined })
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const num = (n: number) => n.toLocaleString(fa.value ? 'fa-IR' : 'en-US', { useGrouping: false })
const money = (n: number) => formatAmount(n, props.locale)
const base = '/api/cashflow/blank-notes'

const batches = ref<Batch[]>([])
const search = ref('')
const editing = ref<Batch | null>(null)
const showForm = ref(false)
const busy = ref(false)
const message = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)
const form = reactive({ firstSerial: '', count: '', ceiling: '', purchasedOn: '', purchasedFrom: '' })
const opened = ref<string | null>(null)
const voiding = reactive({ serial: '', reason: '' })

const fail = (code: string) => { message.value = { kind: 'error', text: translate(code, props.locale) } }
const digitsOnly = (s: string) => searchKey(s).replace(/\D/g, '')
const firstNumber = computed(() => { const d = digitsOnly(form.firstSerial); return d ? Number(d) : null })
const countNumber = computed(() => { const d = digitsOnly(form.count); return d ? Number(d) : null })
/** The last serial follows from the first and the number of notes, with the digits typed (leading zeros kept). */
const lastText = computed(() => (firstNumber.value !== null && countNumber.value
  ? String(firstNumber.value + countNumber.value - 1).padStart(digitsOnly(form.firstSerial).length, '0') : ''))
const shown = computed(() => {
  const q = searchKey(search.value)
  return batches.value.filter(b => !q || [b.firstText, b.lastText, b.purchasedFrom ?? '', b.purchasedOn, ...b.sheets.map(s => s.serialText)].some(f => searchKey(f).includes(q)))
})

async function load() {
  const r = await api.get<Batch[]>(`${base}?includeInactive=true`)
  if (r.ok) batches.value = r.value
  else fail(r.code)
}

function startNew() {
  Object.assign(form, { firstSerial: '', count: '', ceiling: '', purchasedOn: todayJalali(), purchasedFrom: '' })
  editing.value = null
  showForm.value = true
  message.value = null
}

function startEdit(b: Batch) {
  Object.assign(form, { firstSerial: b.firstText, count: String(b.count), ceiling: String(b.ceiling), purchasedOn: b.purchasedOn, purchasedFrom: b.purchasedFrom ?? '' })
  editing.value = b
  showForm.value = true
  message.value = null
}

async function save() {
  if (busy.value) return
  const first = firstNumber.value
  const count = countNumber.value
  if (first === null || !count) return fail('BlankNotes.InvalidRange')
  const body = {
    firstSerial: first, lastSerial: first + count - 1, serialDigits: digitsOnly(form.firstSerial).length, ceiling: parseAmount(form.ceiling) ?? 0,
    purchasedOn: normaliseJalali(form.purchasedOn) ?? form.purchasedOn, purchasedFrom: form.purchasedFrom.trim() || null,
  }
  busy.value = true
  const r = editing.value ? await api.put<string>(`${base}/${editing.value.id}`, { ...body, version: editing.value.version }) : await api.post<string>(base, body)
  busy.value = false
  if (!r.ok) return fail(r.code)
  message.value = { kind: 'ok', text: t('دفتر سفته ثبت شد.', 'Batch saved.') }
  showForm.value = false
  await load()
}

async function change(b: Batch, what: 'activate' | 'deactivate' | 'delete') {
  if (what === 'delete' && !window.confirm(t('این دفتر سفته حذف شود؟', 'Delete this batch?'))) return
  const r = await api.post<string>(`${base}/${b.id}/${what}`, { version: b.version })
  if (!r.ok) return fail(r.code)
  message.value = { kind: 'ok', text: what === 'delete' ? t('دفتر سفته حذف شد.', 'Batch deleted.') : what === 'activate' ? t('فعال شد.', 'Switched on.') : t('غیرفعال شد.', 'Switched off.') }
  await load()
}

function toggle(b: Batch) {
  opened.value = opened.value === b.id ? null : b.id
  Object.assign(voiding, { serial: b.nextText ?? '', reason: '' })
}

async function voidNote(b: Batch) {
  const serial = Number(digitsOnly(voiding.serial))
  if (!serial) return fail('BlankNotes.SerialOutOfRange')
  const r = await api.post<string>(`${base}/${b.id}/void`, { serial, reason: voiding.reason, version: b.version })
  if (!r.ok) return fail(r.code)
  message.value = { kind: 'ok', text: t('سفته باطل شد.', 'Note voided.') }
  voiding.reason = ''
  await load()
}

onMounted(load)
</script>

<template>
  <div>
    <h3>{{ t('دفتر سفته‌های سفید', 'Blank promissory notes') }}</h3>
    <p class="muted small">{{ t('سفته‌های سفیدی که شرکت خریده است. فرم «پرداخت سفته» سفتهٔ بعدی هر دفتر را پیشنهاد می‌کند؛ هر سفته یک بار مصرف می‌شود و مبلغ آن از «سقف مبلغ» چاپ‌شده بیشتر نمی‌شود.',
      'Blank notes the company bought. The note payment form offers the next unused note of a batch; a note is used once and never written above the ceiling printed on it.') }}</p>
    <button type="button" class="tr-new" @click="startNew">{{ t('دفتر سفته جدید', 'New batch') }}</button>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>

    <form v-if="showForm" class="tr-form" @submit.prevent="save">
      <fieldset>
        <legend>{{ editing ? t('اصلاح دفتر سفته', 'Correct batch') : t('دفتر سفته جدید', 'New batch') }}</legend>
        <label class="req"><span>{{ t('شماره خزانه اولین سفته', 'Serial of the first note') }} <span class="star">*</span></span>
          <input v-model="form.firstSerial" maxlength="12" dir="ltr" inputmode="numeric" autocomplete="off" placeholder="0004501" />
        </label>
        <label class="req"><span>{{ t('تعداد سفته', 'Number of notes') }} <span class="star">*</span></span>
          <input v-model="form.count" maxlength="3" dir="ltr" inputmode="numeric" autocomplete="off" placeholder="10" />
        </label>
        <label>{{ t('شماره خزانه آخرین سفته', 'Serial of the last note') }}<input :value="lastText" dir="ltr" readonly tabindex="-1" class="ro" /></label>
        <label class="req"><span>{{ t('سقف مبلغ (ریال)', 'Ceiling (Rial)') }} <span class="star">*</span></span><AmountInput v-model="form.ceiling" :decimals="0" /></label>
        <label class="req"><span>{{ t('تاریخ خرید', 'Bought on') }} <span class="star">*</span></span><input v-model="form.purchasedOn" dir="ltr" placeholder="1405/09/01" /></label>
        <label>{{ t('محل خرید (بانک و شعبه)', 'Bought from (bank and branch)') }}<input v-model="form.purchasedFrom" maxlength="200" /></label>
      </fieldset>
      <div class="tr-buttons">
        <button type="submit" :disabled="busy">{{ t('ذخیره', 'Save') }}</button>
        <button type="button" class="tr-link" @click="showForm = false">{{ t('انصراف', 'Cancel') }}</button>
      </div>
    </form>

    <template v-if="batches.length">
      <div class="tr-search">
        <label>{{ t('جستجو (شماره خزانه، محل خرید)', 'Search (serial, bought from)') }}<input v-model="search" type="search" autocomplete="off" /></label>
      </div>
      <div class="tr-scroll">
        <table class="tr-table">
          <thead>
            <tr>
              <th>{{ t('شماره خزانه', 'Serials') }}</th><th>{{ t('سقف مبلغ', 'Ceiling') }}</th><th>{{ t('تاریخ خرید', 'Bought on') }}</th><th>{{ t('محل خرید', 'From') }}</th>
              <th>{{ t('تعداد', 'Notes') }}</th><th>{{ t('مصرف‌شده', 'Used') }}</th><th>{{ t('باقی‌مانده', 'Left') }}</th><th>{{ t('سفتهٔ بعدی', 'Next') }}</th>
              <th>{{ t('وضعیت', 'Status') }}</th><th />
            </tr>
          </thead>
          <tbody>
            <template v-for="b in shown" :key="b.id">
              <tr :class="{ inactive: !b.isActive }">
                <td dir="ltr">{{ b.firstText }} – {{ b.lastText }}</td>
                <td>{{ money(b.ceiling) }}</td>
                <td dir="ltr">{{ b.purchasedOn }}</td>
                <td>{{ b.purchasedFrom }}</td>
                <td>{{ num(b.count) }}</td><td>{{ num(b.used) }}</td><td>{{ num(b.remaining) }}</td>
                <td dir="ltr">{{ b.nextText }}</td>
                <td>{{ b.isActive ? t('فعال', 'Active') : t('غیرفعال', 'Inactive') }}</td>
                <td class="tr-actions">
                  <button type="button" class="tr-link" :aria-expanded="opened === b.id" @click="toggle(b)">{{ t('سفته‌ها', 'Notes') }}</button>
                  <button v-if="!b.isInUse" type="button" class="tr-link" @click="startEdit(b)">{{ t('اصلاح', 'Correct') }}</button>
                  <button type="button" class="tr-link" :disabled="!b.isActive && !b.remaining" @click="change(b, b.isActive ? 'deactivate' : 'activate')">{{ b.isActive ? t('غیرفعال کردن', 'Switch off') : t('فعال کردن', 'Switch on') }}</button>
                  <button v-if="!b.isInUse" type="button" class="tr-link danger" @click="change(b, 'delete')">{{ t('حذف', 'Delete') }}</button>
                </td>
              </tr>
              <tr v-if="opened === b.id" class="detail">
                <td colspan="10">
                  <p v-if="!b.sheets.length" class="muted small">{{ t('هنوز سفته‌ای از این دفتر مصرف نشده است.', 'No note of this batch was used yet.') }}</p>
                  <ul v-else class="sheets">
                    <li v-for="s in b.sheets" :key="s.serial"><span dir="ltr">{{ s.serialText }}</span>:
                      {{ s.use === 'Issued' ? t('صادر و تحویل شد', 'issued and handed over') : t(`باطل شد (${s.reason})`, `voided (${s.reason})`) }}</li>
                  </ul>
                  <form v-if="b.remaining" class="void" @submit.prevent="voidNote(b)">
                    <label>{{ t('ابطال سفتهٔ شمارهٔ', 'Void note') }}<input v-model="voiding.serial" dir="ltr" inputmode="numeric" maxlength="12" /></label>
                    <label class="grow">{{ t('علت ابطال (مخدوش، مفقود…)', 'Reason (spoiled, lost…)') }}<input v-model="voiding.reason" maxlength="300" /></label>
                    <button type="submit" class="tr-secondary">{{ t('باطل شود', 'Void') }}</button>
                  </form>
                </td>
              </tr>
            </template>
            <tr v-if="!shown.length"><td colspan="10" class="muted">{{ t('دفتری پیدا نشد.', 'No batch found.') }}</td></tr>
          </tbody>
        </table>
      </div>
    </template>
    <p v-else-if="!showForm" class="muted">{{ t('هنوز دفتر سفته‌ای ثبت نشده است.', 'No batch yet.') }}</p>
  </div>
</template>

<style scoped>
h3 { margin-top: 0; }
.tr-form { display: grid; gap: .75rem; margin: 1rem 0; }
fieldset { border: 1px solid #e4e7eb; border-radius: 8px; display: grid; grid-template-columns: repeat(auto-fill, minmax(12rem, 1fr)); gap: .75rem; align-items: start; padding: .75rem; min-width: 0; }
legend { font-weight: 600; padding: 0 .25rem; }
label { display: flex; flex-direction: column; gap: .25rem; font-size: .85rem; }
input { padding: .45rem .5rem; border: 1px solid #cbd2d9; border-radius: 6px; font: inherit; background: #fff; min-width: 0; }
input.ro { background: #f5f7fa; color: #52606d; }
.req > input, .req :deep(input) { border-color: #d64545; box-shadow: inset 0 0 0 1px #f5c2c2; }
.star { color: #d64545; font-weight: 700; }
button { padding: .5rem .9rem; border-radius: 6px; border: 1px solid #1d4ed8; background: #2563eb; color: #fff; font: inherit; cursor: pointer; }
button:disabled { opacity: .5; cursor: default; }
.tr-secondary { background: #fff; color: #1d4ed8; }
.tr-link { background: transparent; color: #1d4ed8; border-color: transparent; padding: .2rem .4rem; }
.tr-link.danger { color: #b42318; }
.tr-buttons { display: flex; gap: .5rem; }
.tr-msg { padding: .5rem .75rem; border-radius: 6px; }
.tr-msg.error { background: #fdecea; color: #8a1c1c; }
.tr-msg.ok { background: #e6f4ea; color: #1e5631; }
.tr-search { display: flex; flex-wrap: wrap; gap: .75rem; align-items: end; margin-top: 1rem; }
.tr-search label { width: 18rem; max-width: 100%; }
.tr-scroll { overflow-x: auto; }
.tr-table { width: 100%; border-collapse: collapse; margin-top: .75rem; }
.tr-table th, .tr-table td { padding: .4rem .5rem; border-bottom: 1px solid #e4e7eb; text-align: start; }
.tr-table tr.inactive td { color: #9aa5b1; }
.tr-table tr.detail td { background: #f8fafc; }
.tr-actions { white-space: nowrap; }
.sheets { margin: 0 0 .5rem; padding-inline-start: 1.2rem; font-size: .85rem; }
.void { display: flex; flex-wrap: wrap; gap: .5rem; align-items: end; }
.void .grow { flex: 1 1 14rem; }
.muted { color: #7b8794; }
.small { font-size: .8rem; }
</style>
