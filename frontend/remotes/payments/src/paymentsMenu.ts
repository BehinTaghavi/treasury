import type { MenuGroup } from '@treasury/ui-kit'

/**
 * The screens of «پرداخت‌ها». New-version manual «ج-عملیات پرداخت»: the requests ready for payment and a form per kind of payment —
 * cheques, cash, promissory notes, bank transfers and card to card (owner's answers QE1–QE17, 29 Nov 2026) — with the list of payment
 * sheets; «ثبت انتقال (خرج چک)», a received cheque handed on to pay an approved request (owner, 19 Nov 2026); the transfers between
 * the company's own bank accounts (report no. 7, 20 Nov 2026); and the petty cash statement. The payment forms joined this
 * micro-frontend when pull requests #23 and #24 were joined (owner, 30 Nov 2026).
 */
export type PaymentScreen =
  | 'ready' | 'Cheques' | 'Cash' | 'Notes' | 'Transfer' | 'chequeHandOn' | 'list'
  | 'transferCheque' | 'electronicTransfer' | 'petty'

/** The screens that are payment forms of a request: «پرداخت» on the list of requests ready for payment opens one of them. */
export type SheetScreen = 'Cheques' | 'Cash' | 'Notes' | 'Transfer'

export const paymentsMenu: readonly MenuGroup<PaymentScreen>[] = [
  { title: ['پرداخت درخواست‌های وجه', 'Paying payment requests'], items: [
    { id: 'ready', title: ['درخواست‌های وجه آماده پرداخت', 'Requests ready for payment'] },
    { id: 'Cheques', title: ['پرداخت از طریق چک', 'Pay by cheque'] },
    { id: 'Cash', title: ['پرداخت نقدی از صندوق', 'Cash from a cash desk'] },
    { id: 'Notes', title: ['پرداخت سفته', 'Pay by promissory note'] },
    { id: 'Transfer', title: ['نقل و انتقال و کارت به کارت', 'Transfer and card to card'] },
    { id: 'chequeHandOn', title: ['ثبت انتقال (خرج چک)', 'Handing on a received cheque'] },
    { id: 'list', title: ['فهرست برگ‌های پرداخت', 'Payment sheets'] },
  ] },
  { title: ['نقل و انتقال بین بانک‌های شرکت', 'Transfers between company accounts'], items: [
    { id: 'transferCheque', title: ['پرداخت چک – نقل و انتقال (انتقال دهنده)', 'Cheque payment – transfer (the payer)'] },
    { id: 'electronicTransfer', title: ['انتقال الکترونیکی بین بانک‌های شرکت', 'Electronic transfer between company accounts'] },
  ] },
  { title: ['تنخواه گردان', 'Petty cash'], items: [
    { id: 'petty', title: ['ثبت پرداخت‌های تنخواه گردان', 'Petty cash payments'] },
  ] },
]
