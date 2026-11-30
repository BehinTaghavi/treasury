<script setup lang="ts">
/**
 * Payments (پرداخت‌ها), a micro-frontend of its own since 29 Nov 2026 (owner: «فرم‌های پرداخت‌ها را به‌صورت یک micro-frontend جداگانه
 * اضافه فرمایید»), exposed to the shell as `payments/Payments`. New-version manual «ج-عملیات پرداخت»: the requests ready for payment
 * and a form per kind of payment (cheques, cash, promissory notes, bank transfers and card to card), with the list of payment sheets;
 * «پرداخت» on a request of the list opens its form with the request filled in. Also «ثبت انتقال (خرج چک)» — a received cheque handed
 * on to pay an approved request (owner, 19 Nov 2026) — the transfers between the company's own bank accounts (report no. 7, 20 Nov
 * 2026: a transfer is a payment of the source bank and a receipt of the destination bank, so it stands in both areas) and the petty
 * cash statement. Both areas belong to cashflow-svc; the screens they share are in @treasury/cashflow-ui. The look is the one the owner
 * approved on 20 Nov 2026 (side menu, heading, one line of help).
 */
import { computed, ref } from 'vue'
import { menuItems, type Locale } from '@treasury/ui-kit'
import SectionMenu from '@treasury/ui-kit/SectionMenu.vue'
import '@treasury/ui-kit/required.css'
import { paymentsMenu, type PaymentScreen, type SheetScreen } from './paymentsMenu'
import ElectronicTransfer from '@treasury/cashflow-ui/ElectronicTransfer.vue'
import TransferChequePay from './TransferChequePay.vue'
import ChequeTransferPayment from './ChequeTransferPayment.vue'
import ApprovedRequests from './sheets/ApprovedRequests.vue'
import ChequePaymentForm from './sheets/ChequePaymentForm.vue'
import CashPaymentForm from './sheets/CashPaymentForm.vue'
import NotePaymentForm from './sheets/NotePaymentForm.vue'
import TransferPaymentForm from './sheets/TransferPaymentForm.vue'
import PaymentList from './sheets/PaymentList.vue'
import PettyCashForm from './sheets/PettyCashForm.vue'

const props = withDefaults(defineProps<{ apiBase?: string; locale?: Locale; token?: () => string | undefined; fiscalYear?: number }>(),
  { apiBase: '', locale: 'fa', token: undefined, fiscalYear: undefined })
const fa = computed(() => props.locale === 'fa')

const tab = ref<PaymentScreen>('ready')
const title = computed(() => { const x = menuItems(paymentsMenu).find(i => i.id === tab.value)!.title; return fa.value ? x[0] : x[1] })
/** The request a payment form opens with, when the user comes from «پرداخت» on the list of requests ready for payment. */
const requestId = ref('')
const savedCount = ref(0)
const sheetScreens: readonly PaymentScreen[] = ['Cheques', 'Cash', 'Notes', 'Transfer']
const isSheet = computed(() => sheetScreens.includes(tab.value))
const underTitles: Record<SheetScreen, [string, string]> = {
  Cheques: ['فهرست برگ‌های پرداخت چک', 'Cheque payment sheets'], Cash: ['فهرست برگ‌های پرداخت نقدی', 'Cash payment sheets'],
  Notes: ['فهرست برگ‌های پرداخت سفته', 'Note payment sheets'], Transfer: ['فهرست برگ‌های نقل و انتقال و کارت به کارت', 'Transfer and card-to-card sheets'],
}
function openScreen(id: PaymentScreen) { requestId.value = ''; tab.value = id }
function pay(kind: SheetScreen, id: string) { requestId.value = id; tab.value = kind }
const hints: Record<PaymentScreen, [string, string]> = {
  ready: ['درخواست‌های وجهی که تایید شده‌اند به ترتیب نوع پرداخت و اولویت. با کلیک روی هر ردیف جزئیات درخواست نمایش داده می‌شود و با «پرداخت» فرم پرداخت آن با اطلاعات درخواست باز می‌شود.',
    'Approved payment requests by payment method and priority. Click a row for its details; «Pay» opens its payment form filled in from the request.'],
  Cheques: ['یک درخواست وجه ممکن است با یک یا چند چک و از یک یا چند حساب بانکی پرداخت شود. شمارهٔ هر چک برگ بعدی دستهٔ چک است مگر آن‌که شماره را وارد کنید. چک پیش از تحویل به ذینفع باید «ثبت صیادی شد» تیک بخورد.',
    'One request may be paid with one or more cheques from one or more bank accounts. Each cheque takes the next sheet of its book unless a number is typed. A cheque is ticked «recorded in Sayad» before it is handed over.'],
  Cash: ['اطلاعات از درخواست وجه می‌آید؛ کافی است صندوق پرداخت‌کننده را انتخاب کنید. مبلغ ماندهٔ درخواست است و برای پرداخت بخشی از آن کمتر می‌شود.',
    'The details come from the request; choose the cash desk that pays. The amount is what remains of the request and may be lowered for a part payment.'],
  Notes: ['سفته‌هایی که شرکت در وجه ذینفع درخواست صادر و تحویل می‌دهد (عکس فرم دریافت سفته). درخواست «سفته تضمینی» با سفتهٔ انتظامی پرداخت می‌شود.',
    'Promissory notes the company issues and hands to the request\'s beneficiary (the reverse of the note receipt). A guarantee-note request is paid with guarantee notes.'],
  Transfer: ['پرداخت از حساب بانکی شرکت با پایا، ساتنا، پل، انتقال داخلی یا کارت به کارت. شبا یا شمارهٔ کارت ذینفع از درخواست وجه می‌آید؛ کد پیگیری بانک را وارد کنید. موجودی حساب نباید منفی شود.',
    'Paid from the company\'s bank account by Paya, Satna, Pol, an internal transfer or card to card. The beneficiary\'s Sheba or card comes from the request; enter the bank\'s tracking number. The account may not go below zero.'],
  chequeHandOn: ['پرداخت درخواست وجه تأییدشده با انتقال یک چک دریافتیِ «ثبت صیادی شد» به ذینفع در سامانهٔ صیاد؛ با کد رهگیری انتقال، وضعیت چک «ثبت انتقال شد (خرج چک شد)» می‌شود و برگ پرداخت چاپ می‌شود.',
    'An approved payment request paid by handing a received cheque, registered in Sayad, on to the beneficiary in Sayad; with the tracking code the cheque becomes "transferred" and the payment sheet is printed.'],
  list: ['برگ‌های پرداخت سال، با سند هر برگ، چاپ و «تایید سند».', 'The payment sheets of the year, each with its voucher, print and «confirm voucher».'],
  transferCheque: ['چکی که شرکت از یک حساب خود برای انتقال به حساب دیگرش صادر و در صیاد ثبت می‌کند؛ با یک دگمه در بخش دریافت (انتقال گیرنده) هم ثبت می‌شود.',
    'A cheque the company issues from one of its accounts to move money to another, registered in Sayad; one button records it on the receipts side too.'],
  electronicTransfer: ['جابجایی وجه بین دو حساب بانکی شرکت بدون چک: انتقال داخلی، پل، پایا یا ساتنا، در سقف‌هایی که در اطلاعات پایه تعیین شده است.',
    'Money moved between two bank accounts of the company without a cheque: internal, Pol, Paya or Satna, within the limits kept in Basic Information.'],
  petty: ['پرداخت‌هایی که دارندهٔ تنخواه بدون درخواست وجه انجام داده است. صورت را پیش‌نویس ذخیره و بعداً تکمیل کنید؛ با «ثبت قطعی» سند آن (بدهکار حساب هر پرداخت، بستانکار تنخواه گردان) قابل تایید می‌شود و درخواست وجه ترمیم تنخواه صادر می‌شود.',
    'Payments the holder made without a payment request. Save the statement as a draft and complete it later; once recorded, its voucher (Dr each payment\'s account, Cr the petty cash) can be confirmed and the top-up request issued.'],
}
</script>

<template>
  <SectionMenu class="tr-payments" :dir="fa ? 'rtl' : 'ltr'" :title="fa ? 'پرداخت‌ها' : 'Payments'" :groups="paymentsMenu" :model-value="tab" :locale="locale" storage-key="payments"
               @update:model-value="openScreen($event as PaymentScreen)">
    <template #default="{ closed, path }">
      <header class="tr-head">
        <div class="tr-head-text">
          <div v-if="!closed && path.length > 2" class="tr-crumb">{{ path.slice(0, -1).join(' ‹ ') }}</div>
          <h2>{{ title }}</h2>
          <p class="hint">{{ fa ? hints[tab][0] : hints[tab][1] }}</p>
        </div>
      </header>
      <ApprovedRequests v-if="tab === 'ready'" :key="'ready' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" @pay="pay" />
      <ChequePaymentForm v-else-if="tab === 'Cheques'" :key="'cheques' + locale + requestId" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                         :request-id="requestId" @saved="savedCount++" />
      <CashPaymentForm v-else-if="tab === 'Cash'" :key="'cash' + locale + requestId" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                       :request-id="requestId" @saved="savedCount++" />
      <NotePaymentForm v-else-if="tab === 'Notes'" :key="'notes' + locale + requestId" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                       :request-id="requestId" @saved="savedCount++" />
      <TransferPaymentForm v-else-if="tab === 'Transfer'" :key="'transfer' + locale + requestId" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear"
                           :request-id="requestId" @saved="savedCount++" />
      <!-- Owner, 30 Nov 2026: under each payment form, the list of its own kind of sheets («فهرست مربوطه»); the kind can still be changed. -->
      <section v-if="isSheet" class="tr-under">
        <h3>{{ fa ? underTitles[tab as SheetScreen][0] : underTitles[tab as SheetScreen][1] }}</h3>
        <PaymentList :key="'under' + tab + locale" :kind="tab" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" :refresh-key="savedCount" />
      </section>
      <ChequeTransferPayment v-if="tab === 'chequeHandOn'" :key="'handOn' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" />
      <PaymentList v-else-if="tab === 'list'" :key="'list' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" :refresh-key="savedCount" />
      <TransferChequePay v-else-if="tab === 'transferCheque'" :key="'cheque' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" />
      <ElectronicTransfer v-else-if="tab === 'electronicTransfer'" :key="'electronic' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" />
      <PettyCashForm v-else-if="tab === 'petty'" :key="'petty' + locale" :api-base="apiBase" :locale="locale" :token="token" :fiscal-year="fiscalYear" />
    </template>
  </SectionMenu>
</template>

<style scoped>
/* The measures of the boxes in this area, as in «دریافت‌ها». */
.tr-payments { --tr-field-pad: .5rem .65rem; --tr-field-radius: 8px; --tr-field-border: #c9d1dd; --tr-field-h: 2.5rem; }
.tr-head { display: flex; align-items: flex-end; flex-wrap: wrap; gap: .75rem 1rem; margin-bottom: 1rem; }
.tr-head-text { flex: 1 1 20rem; min-width: 0; }
.tr-crumb { font-size: .78rem; color: #5b6779; }
.tr-head h2 { margin: .1rem 0 .2rem; font-size: 1.5rem; line-height: 1.4; }
.hint { color: #5b6779; font-size: .85rem; margin: 0; }
.tr-under { margin-top: 1.5rem; padding-top: 1rem; border-top: 1px solid #dfe4ec; }
.tr-under h3 { margin: 0 0 .6rem; font-size: 1.1rem; color: #1b2f55; }
</style>
