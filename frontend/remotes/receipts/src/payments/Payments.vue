<script setup lang="ts">
/**
 * Payments (پرداخت‌ها), new-version manual «ج-عملیات پرداخت»: the list of payment requests ready for payment, and a form per kind of payment
 * — cheques, cash from a cash desk, promissory notes (the reverse of the note receipt) — plus the list of payment sheets. «پرداخت» on a
 * request of the list opens its form with the request filled in; bank transfers and card to card (owner's answer to QP11); and the petty
 * cash statement.
 */
import { computed, ref } from 'vue'
import type { Locale } from '@treasury/ui-kit'
import ApprovedRequests from './ApprovedRequests.vue'
import ChequePaymentForm from './ChequePaymentForm.vue'
import CashPaymentForm from './CashPaymentForm.vue'
import NotePaymentForm from './NotePaymentForm.vue'
import TransferPaymentForm from './TransferPaymentForm.vue'
import PaymentList from './PaymentList.vue'
import PettyCashForm from './PettyCashForm.vue'
import type { SheetKind } from './payments'

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined })
const fa = computed(() => props.locale === 'fa')

const tabs = [
  { id: 'ready', title: ['درخواست‌های وجه آماده پرداخت', 'Requests ready for payment'] },
  { id: 'Cheques', title: ['پرداخت از طریق چک', 'Pay by cheque'] },
  { id: 'Cash', title: ['پرداخت نقدی از صندوق', 'Cash from a cash desk'] },
  { id: 'Notes', title: ['پرداخت سفته', 'Pay by promissory note'] },
  { id: 'Transfer', title: ['نقل و انتقال و کارت به کارت', 'Transfer and card to card'] },
  { id: 'petty', title: ['ثبت پرداخت‌های تنخواه گردان', 'Petty cash payments'] },
  { id: 'list', title: ['فهرست برگ‌های پرداخت', 'Payment sheets'] },
] as const
type Tab = (typeof tabs)[number]['id']
const tab = ref<Tab>('ready')
/** The request the form opens with, when the user comes from «پرداخت» on the list. */
const requestId = ref('')
const savedCount = ref(0)
function openTab(id: Tab) { requestId.value = ''; tab.value = id }
function pay(kind: SheetKind, id: string) { requestId.value = id; tab.value = kind }
const hints: Record<string, [string, string]> = {
  ready: ['درخواست‌های وجهی که تایید شده‌اند به ترتیب نوع پرداخت و اولویت. با کلیک روی هر ردیف جزئیات درخواست نمایش داده می‌شود و با «پرداخت» فرم پرداخت آن با اطلاعات درخواست باز می‌شود.',
    'Approved payment requests by payment method and priority. Click a row for its details; «Pay» opens its payment form filled in from the request.'],
  Cheques: ['یک درخواست وجه ممکن است با یک یا چند چک و از یک یا چند حساب بانکی پرداخت شود. شمارهٔ هر چک برگ بعدی دستهٔ چک است مگر آن‌که شماره را وارد کنید. چک پیش از تحویل به ذینفع باید «ثبت صیادی شد» تیک بخورد.',
    'One request may be paid with one or more cheques from one or more bank accounts. Each cheque takes the next sheet of its book unless a number is typed. A cheque is ticked «recorded in Sayad» before it is handed over.'],
  Cash: ['اطلاعات از درخواست وجه می‌آید؛ کافی است صندوق پرداخت‌کننده را انتخاب کنید. مبلغ ماندهٔ درخواست است و برای پرداخت بخشی از آن کمتر می‌شود.',
    'The details come from the request; choose the cash desk that pays. The amount is what remains of the request and may be lowered for a part payment.'],
  petty: ['پرداخت‌هایی که دارندهٔ تنخواه بدون درخواست وجه انجام داده است. صورت را پیش‌نویس ذخیره و بعداً تکمیل کنید؛ با «ثبت قطعی» سند آن (بدهکار حساب هر پرداخت، بستانکار تنخواه گردان) قابل تایید می‌شود و درخواست وجه ترمیم تنخواه صادر می‌شود.',
    'Payments the holder made without a payment request. Save the statement as a draft and complete it later; once recorded, its voucher (Dr each payment\'s account, Cr the petty cash) can be confirmed and the top-up request issued.'],
  Transfer: ['پرداخت از حساب بانکی شرکت با پایا، ساتنا، پل، انتقال داخلی یا کارت به کارت. شبا یا شمارهٔ کارت ذینفع از درخواست وجه می‌آید؛ کد پیگیری بانک را وارد کنید. موجودی حساب نباید منفی شود.',
    'Paid from the company\'s bank account by Paya, Satna, Pol, an internal transfer or card to card. The beneficiary\'s Sheba or card comes from the request; enter the bank\'s tracking number. The account may not go below zero.'],
  Notes: ['سفته‌هایی که شرکت در وجه ذینفع درخواست صادر و تحویل می‌دهد (عکس فرم دریافت سفته). درخواست «سفته تضمینی» با سفتهٔ انتظامی پرداخت می‌شود.',
    'Promissory notes the company issues and hands to the request\'s beneficiary (the reverse of the note receipt). A guarantee-note request is paid with guarantee notes.'],
}
</script>

<template>
  <section class="tr-payments" :dir="fa ? 'rtl' : 'ltr'">
    <h2>{{ fa ? 'پرداخت‌ها' : 'Payments' }}</h2>
    <nav class="tr-tabs" role="tablist">
      <button v-for="x in tabs" :key="x.id" type="button" role="tab" :aria-selected="tab === x.id" :class="{ active: tab === x.id }" @click="openTab(x.id)">
        {{ fa ? x.title[0] : x.title[1] }}
      </button>
    </nav>
    <p v-if="hints[tab]" class="hint">{{ fa ? hints[tab]![0] : hints[tab]![1] }}</p>
    <ApprovedRequests v-if="tab === 'ready'" :key="'ready' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" @pay="pay" />
    <ChequePaymentForm v-else-if="tab === 'Cheques'" :key="'cheques' + locale + requestId" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                       :request-id="requestId" @saved="savedCount++" />
    <CashPaymentForm v-else-if="tab === 'Cash'" :key="'cash' + locale + requestId" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                     :request-id="requestId" @saved="savedCount++" />
    <NotePaymentForm v-else-if="tab === 'Notes'" :key="'notes' + locale + requestId" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                     :request-id="requestId" @saved="savedCount++" />
    <TransferPaymentForm v-else-if="tab === 'Transfer'" :key="'transfer' + locale + requestId" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                         :request-id="requestId" @saved="savedCount++" />
    <PettyCashForm v-else-if="tab === 'petty'" :key="'petty' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" />
    <PaymentList v-else :key="'list' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" :refresh-key="savedCount" />
  </section>
</template>

<style scoped>
/* contain: the shell's content column sizes itself to its widest child; wide tables scroll inside their box instead (ADR 0006, 768 px). */
.tr-payments { font-family: Vazirmatn, Tahoma, sans-serif; color: #1f2933; contain: inline-size; }
.tr-tabs { display: flex; flex-wrap: wrap; gap: .25rem; border-bottom: 1px solid #e4e7eb; margin-bottom: .75rem; }
.tr-tabs button { padding: .55rem .9rem; border: 0; border-bottom: 3px solid transparent; background: transparent; color: #1f2933; font: inherit; cursor: pointer; }
.tr-tabs button.active { border-bottom-color: #2563eb; color: #1d4ed8; font-weight: 600; }
.hint { color: #52606d; font-size: .85rem; margin: .25rem 0 0; }
</style>
