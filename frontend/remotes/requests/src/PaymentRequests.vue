<script setup lang="ts">
/**
 * Payment requests (درخواست وجه), owner 15 Nov 2026. New-version manual «ب-صدور درخواست وجه»: a department enters the request,
 * a person allowed to approve ticks «تایید پرداخت», and treasury pays from «فهرست درخواست وجه های تایید شده جهت پرداخت».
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
/** A request opened for correction from a list; the menu keeps that list chosen. */
const editId = ref<string | null>(null)
const title = computed(() => {
  if (editId.value) return t('اصلاح درخواست وجه', 'Correct a payment request')
  const x = menuItems(requestsMenu).find(i => i.id === screen.value)!.title
  return fa.value ? x[0] : x[1]
})
function open(id: string) { screen.value = id as RequestScreen; editId.value = null }
function edit(id: string) { editId.value = id }
function backToList() { editId.value = null; if (screen.value === 'new') screen.value = 'list' }
/** Owner's report of 28 Nov 2026, items 10 and 12: the year's requests under the form, newest first, the one just saved marked. */
const savedCount = ref(0)
const lastSaved = ref<string | null>(null)
function onSaved(id: string) { lastSaved.value = id; savedCount.value++ }
const hints: Record<RequestScreen, [string, string]> = {
  new: ['هر درخواست یک ذینفع و یک نوع پرداخت دارد؛ برای پرداخت به یک ذینفع به چند روش (نقد، چک…) درخواست‌های جدا ثبت کنید. درخواست ثبت‌شده با وضعیت «ثبت شده» در فهرست زیر فرم دیده می‌شود و پس از «تایید» به فهرست «تایید شده جهت پرداخت» می‌رود.',
    'One beneficiary and one payment method per request; to pay one beneficiary in several ways, enter separate requests. A saved request is listed under the form as "Registered"; once approved it moves to "Approved for payment".'],
  list: ['درخواست‌های وجه سال با وضعیت هر کدام؛ تایید، برداشتن تایید، ابطال و اصلاح درخواست تأییدنشده.', 'The year\'s requests with their state; approve, withdraw an approval, cancel, or correct one not yet approved.'],
  approved: ['درخواست‌های تاییدشده که منتظر پرداخت‌اند، به ترتیب اولویت و تاریخ.', 'Approved requests waiting for payment, by priority and date.'],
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
      <RequestForm v-if="editId" :key="'edit' + editId + locale" :edit-id="editId" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" @closed="backToList" />
      <template v-else-if="screen === 'new'">
        <RequestForm :key="'new' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" @saved="onSaved" />
        <h3 class="under">{{ t('درخواست‌های وجه صادره از ابتدای سال تا امروز (جدیدترین در ابتدا)', 'Payment requests of the year so far (newest first)') }}</h3>
        <RequestList :key="'under' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                     :refresh-key="savedCount" :highlight-id="lastSaved" @edit="edit" />
      </template>
      <RequestList v-else-if="screen === 'list'" :key="'list' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" @edit="edit" />
      <RequestList v-else :key="'approved' + locale" approved :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" @edit="edit" />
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
