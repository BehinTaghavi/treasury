<script setup lang="ts">
/**
 * Payment requests (درخواست وجه), owner 15 Nov 2026; in two stages since 29 Nov 2026. The form is open to everyone allowed to request
 * funds: the requester registers the request without «نحوه پرداخت»; it appears in the treasurer's list «تعیین نحوه پرداخت»; the
 * treasurer completes the payment method and the request goes to «در حال تایید», where a person allowed to approve ticks «تایید
 * پرداخت»; treasury then pays from «فهرست درخواست وجه های تایید شده جهت پرداخت». Paying them (cheque, cash, transfer…) comes with the
 * payments screens.
 */
import { computed, ref } from 'vue'
import type { Locale } from '@treasury/ui-kit'
import RequestForm from './RequestForm.vue'
import RequestList from './RequestList.vue'

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined })
const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')

const tabs = [
  { id: 'new', title: ['درخواست وجه جدید', 'New request'] },
  { id: 'method', title: ['تعیین نحوهٔ پرداخت (خزانه‌دار)', 'Payment method (treasurer)'] },
  { id: 'pending', title: ['در حال تایید', 'Pending approval'] },
  { id: 'approved', title: ['تایید شده جهت پرداخت', 'Approved for payment'] },
  { id: 'returned', title: ['عودت‌شده به درخواست کننده', 'Returned to requesters'] },
  { id: 'all', title: ['همهٔ درخواست‌ها', 'All requests'] },
] as const
type ListTab = Exclude<(typeof tabs)[number]['id'], 'new'>
type Tab = (typeof tabs)[number]['id'] | 'edit'
const tab = ref<Tab>('new')
const editId = ref<string | null>(null)
const focusPayment = ref(false)
/** The list a request was opened from, to go back to it. */
const from = ref<ListTab>('all')
function edit(list: ListTab, id: string, payment: boolean) { from.value = list; editId.value = id; focusPayment.value = payment; tab.value = 'edit' }
function backToList() { editId.value = null; tab.value = from.value }
</script>

<template>
  <section class="tr-requests" :dir="fa ? 'rtl' : 'ltr'">
    <h2>{{ t('درخواست وجه', 'Payment requests') }}</h2>
    <nav class="tr-tabs" role="tablist">
      <button v-for="x in tabs" :key="x.id" type="button" role="tab" :aria-selected="tab === x.id" :class="{ active: tab === x.id }" @click="tab = x.id; editId = null">
        {{ fa ? x.title[0] : x.title[1] }}
      </button>
    </nav>
    <p v-if="tab === 'new'" class="hint">{{ t('درخواست کننده همهٔ قسمت‌ها به جز «نحوهٔ پرداخت» را تکمیل می‌کند و «ثبت درخواست وجه» را می‌زند؛ درخواست در فهرست «تعیین نحوهٔ پرداخت» در اختیار خزانه‌دار قرار می‌گیرد. هر درخواست یک ذینفع و یک نوع پرداخت دارد؛ برای پرداخت به یک ذینفع به چند روش درخواست‌های جدا ثبت کنید. اگر خزانه‌دار هر دو قسمت را تکمیل می‌کند، «ثبت نحوه پرداخت» را بزند تا درخواست یک‌جا ثبت شود.',
      'The requester fills in every part except "How to pay" and presses "Save payment request"; the request then waits in the treasurer\'s list "Payment method". One beneficiary and one payment method per request. When the treasurer fills in both parts, "Save payment method" registers the request in one go.') }}</p>
    <p v-else-if="tab === 'method'" class="hint">{{ t('درخواست‌هایی که درخواست کنندگان ثبت کرده‌اند و منتظر تعیین نحوهٔ پرداخت توسط خزانه‌دار هستند. با «تعیین نحوه پرداخت» درخواست باز می‌شود؛ پس از «ثبت نحوه پرداخت» به فهرست «در حال تایید» می‌رود.',
      'Requests registered by requesters, waiting for the treasurer. "Set payment method" opens the request; after "Save payment method" it moves to "Pending approval".') }}
      {{ t('درخواست ناقص را با «عودت به درخواست کننده» و ذکر علت برگردانید.', 'Send an incomplete request back with "Return to the requester" and the reason.') }}</p>
    <p v-else-if="tab === 'returned'" class="hint">{{ t('درخواست‌هایی که خزانه‌دار با ذکر علت عودت داده است. درخواست کننده آن را اصلاح می‌کند و «ثبت دوباره درخواست وجه» را می‌زند.',
      'Requests the treasurer returned with a reason. The requester corrects the request and registers it again.') }}</p>
    <RequestForm v-if="tab === 'new'" :key="'new' + locale" :api-base="apiBase" :locale="locale" :token="token" />
    <RequestForm v-else-if="tab === 'edit'" :key="'edit' + editId + locale" :edit-id="editId" :focus-payment="focusPayment" :api-base="apiBase" :locale="locale" :token="token" @closed="backToList" />
    <RequestList v-else :key="tab + locale" :mode="tab as ListTab" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" @edit="(id, payment) => edit(tab as ListTab, id, payment)" />
  </section>
</template>

<style scoped>
.tr-requests { font-family: Vazirmatn, Tahoma, sans-serif; color: #1f2933; }
.tr-tabs { display: flex; flex-wrap: wrap; gap: .25rem; border-bottom: 1px solid #e4e7eb; margin-bottom: .75rem; }
.tr-tabs button { padding: .55rem .9rem; border: 0; border-bottom: 3px solid transparent; background: transparent; color: #1f2933; font: inherit; cursor: pointer; }
.tr-tabs button.active { border-bottom-color: #2563eb; color: #1d4ed8; font-weight: 600; }
.hint { color: #52606d; font-size: .85rem; margin: .25rem 0 0; }
</style>
