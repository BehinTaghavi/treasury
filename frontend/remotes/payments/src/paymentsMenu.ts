import type { MenuGroup } from '@treasury/ui-kit'

/**
 * The screens of «پرداخت‌ها» built so far. Owner, 29 Nov 2026: the payment forms are a micro-frontend of their own, with the two ways of
 * paying already built — «ثبت انتقال (خرج چک)» (a received cheque handed on to pay an approved request, owner, 19 Nov 2026) and the
 * transfers between the company's own bank accounts (report no. 7, 20 Nov 2026: «آثار پرداخت نقل و انتقال را در بخش پرداخت هم
 * پیاده‌سازی فرمایید»): the payment side of a transfer by Sayad cheque and the electronic transfer. The other payment screens (cheques to
 * beneficiaries, bank transfers to others, cash) come with Phase E and take their places in these groups.
 */
export type PaymentScreen = 'chequeHandOn' | 'transferCheque' | 'electronicTransfer'

export const paymentsMenu: readonly MenuGroup<PaymentScreen>[] = [
  { title: ['چک', 'Cheques'], items: [
    { id: 'chequeHandOn', title: ['ثبت انتقال (خرج چک)', 'Handing on a received cheque'] },
    { id: 'transferCheque', title: ['پرداخت چک – نقل و انتقال (انتقال دهنده)', 'Cheque payment – transfer (the payer)'] },
  ] },
  { title: ['نقل و انتقال بانکی', 'Bank transfers'], items: [
    { id: 'electronicTransfer', title: ['انتقال الکترونیکی بین بانک‌های شرکت', 'Electronic transfer between company accounts'] },
  ] },
]
