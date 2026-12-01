<script setup lang="ts">
/**
 * Payment requests (درخواست وجه), owner 15 Nov 2026; in two stages since 29 Nov 2026. The form is open to everyone allowed to request
 * funds: the requester registers the request without «نحوه پرداخت»; it appears in the treasurer's list «تعیین نحوه پرداخت»; the
 * treasurer completes the payment method and the request goes to «در حال تایید», where a person allowed to approve ticks «تایید
 * پرداخت»; treasury then pays from «فهرست درخواست وجه های تایید شده جهت پرداخت». A transfer between the company's own bank accounts is
 * registered by the treasurer with both parts at once (answer to QJ1).
 * Since 30 Nov 2026 the screens are in the side menu of the approved look (requestsMenu.ts) instead of a row of tabs.
 */
import { computed, ref } from 'vue'
import '@treasury/ui-kit/required.css'
import { menuItems, type Locale } from '@treasury/ui-kit'
import SectionMenu from '@treasury/ui-kit/SectionMenu.vue'
import RequestForm from './RequestForm.vue'
import RequestList from './RequestList.vue'
import { requestsMenu, type RequestScreen } from './requestsMenu'

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')

const screen = ref<RequestScreen>('new')
/** A request opened for correction (or for its payment method) from a list; the menu keeps that list chosen. */
const editId = ref<string | null>(null)
const focusPayment = ref(false)
const title = computed(() => {
  if (editId.value) return focusPayment.value ? t('تعیین نحوهٔ پرداخت', 'Set the payment method') : t('مشاهده و اصلاح درخواست وجه', 'View or correct a payment request')
  const x = menuItems(requestsMenu).find(i => i.id === screen.value)!.title
  return fa.value ? x[0] : x[1]
})
function open(id: string) { screen.value = id as RequestScreen; editId.value = null }
function edit(id: string, payment = false) { editId.value = id; focusPayment.value = payment }
function backToList() { editId.value = null; if (screen.value === 'new') screen.value = 'list' }
/** The list each menu entry shows (RequestList `mode`). */
const listMode = { method: 'method', pending: 'pending', approved: 'approved', returned: 'returned', list: 'all' } as const
/** Owner's report of 28 Nov 2026, items 10 and 12: the year's requests under the form, newest first, the one just saved marked. */
const savedCount = ref(0)
const lastSaved = ref<string | null>(null)
function onSaved(id: string) { lastSaved.value = id; savedCount.value++ }
const hints: Record<RequestScreen, [string, string]> = {
  new: ['درخواست کننده همهٔ قسمت‌ها به جز «نحوهٔ پرداخت» را تکمیل می‌کند و «ثبت درخواست وجه» را می‌زند؛ درخواست در فهرست «تعیین نحوهٔ پرداخت» در اختیار خزانه‌دار قرار می‌گیرد. هر درخواست یک ذینفع و یک نوع پرداخت دارد؛ برای پرداخت به یک ذینفع به چند روش درخواست‌های جدا ثبت کنید. اگر خزانه‌دار هر دو قسمت را تکمیل می‌کند، «ثبت نحوه پرداخت» را بزند تا درخواست یک‌جا ثبت شود؛ نقل و انتقال بین بانک‌های شرکت همیشه این‌گونه ثبت می‌شود.',
    'The requester fills in every part except "How to pay" and presses "Save payment request"; the request then waits in the treasurer\'s list "Payment method". One beneficiary and one payment method per request. When the treasurer fills in both parts, "Save payment method" registers the request in one go; a transfer between the company\'s accounts is always registered that way.'],
  method: ['درخواست‌هایی که درخواست کنندگان ثبت کرده‌اند و منتظر تعیین نحوهٔ پرداخت توسط خزانه‌دار هستند. با «تعیین نحوه پرداخت» درخواست باز می‌شود؛ پس از «ثبت نحوه پرداخت» به فهرست «در حال تایید» می‌رود. درخواست ناقص را با «عودت به درخواست کننده» و ذکر علت برگردانید.',
    'Requests registered by requesters, waiting for the treasurer. "Set payment method" opens the request; after "Save payment method" it moves to "Pending approval". Send an incomplete request back with "Return to the requester" and the reason.'],
  pending: ['درخواست‌هایی که نحوهٔ پرداخت آن‌ها تعیین شده و منتظر «تایید» هستند.', 'Requests whose payment method is set, waiting for approval.'],
  approved: ['درخواست‌های تاییدشده که منتظر پرداخت‌اند، به ترتیب اولویت و تاریخ.', 'Approved requests waiting for payment, by priority and date.'],
  returned: ['درخواست‌هایی که خزانه‌دار با ذکر علت عودت داده است. درخواست کننده آن را اصلاح می‌کند و «ثبت دوباره درخواست وجه» را می‌زند.',
    'Requests the treasurer returned with a reason. The requester corrects the request and registers it again.'],
  list: ['درخواست‌های وجه سال با وضعیت هر کدام؛ تایید، برداشتن تایید، عودت، ابطال و اصلاح درخواست تأییدنشده.', 'The year\'s requests with their state; approve, withdraw an approval, return, cancel, or correct one not yet approved.'],
}
</script>

<template>
  <SectionMenu class="tr-requests" :dir="fa ? 'rtl' : 'ltr'" :title="t('درخواست وجه', 'Payment requests')" :groups="requestsMenu" :model-value="screen" :locale="locale"
               storage-key="requests" @update:model-value="open($event)">
    <template #default="{ closed, path }">
      <header class="tr-head">
        <div v-if="!closed && path.length > 2" class="tr-crumb">{{ path.slice(0, -1).join(' ‹ ') }}</div>
        <h2>{{ title }}</h2>
        <p v-if="!editId" class="hint">{{ fa ? hints[screen][0] : hints[screen][1] }}</p>
      </header>
      <RequestForm v-if="editId" :key="'edit' + editId + locale" :edit-id="editId" :focus-payment="focusPayment" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" @closed="backToList" />
      <template v-else-if="screen === 'new'">
        <RequestForm :key="'new' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" @saved="onSaved" />
        <h3 class="under">{{ t('درخواست‌های وجه صادره از ابتدای سال تا امروز (جدیدترین در ابتدا)', 'Payment requests of the year so far (newest first)') }}</h3>
        <RequestList :key="'under' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                     :refresh-key="savedCount" :highlight-id="lastSaved" @edit="(id, payment) => edit(id, payment)" />
      </template>
      <RequestList v-else :key="screen + locale" :mode="listMode[screen as Exclude<RequestScreen, 'new'>]" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                   @edit="(id, payment) => edit(id, payment)" />
    </template>
  </SectionMenu>
</template>

<style scoped>
/* The measures of the boxes in this area, as in «دریافت‌ها» and «پرداخت‌ها». */
.tr-requests { --tr-field-pad: .5rem .65rem; --tr-field-radius: 8px; --tr-field-border: #c9d1dd; --tr-field-h: 2.5rem; }
.tr-head { margin-bottom: 1rem; }
.tr-crumb { font-size: .78rem; color: #5b6779; }
.tr-head h2 { margin: .1rem 0 .2rem; font-size: 1.5rem; line-height: 1.4; }
.hint { color: #5b6779; font-size: .85rem; margin: 0; }
.under { margin: 1.5rem 0 .5rem; padding-top: 1rem; border-top: 1px solid #e4e7eb; font-size: 1rem; }
</style>
