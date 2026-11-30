import type { MenuGroup } from '@treasury/ui-kit'

/**
 * The screens of «درخواست وجه», in the white side menu of the look the owner approved on 20 Nov 2026 (as «دریافت‌ها», «پرداخت‌ها» and
 * «اطلاعات پایه»); until 30 Nov 2026 this area still had its row of tabs (owner: «چرا … شکل منوها به قبل برگشته است؟»).
 * Owner, 29 Nov 2026: requests in two stages, so the lists follow them — waiting for the treasurer's «نحوه پرداخت», pending approval,
 * approved for payment, returned to the requester (QR4) — and one list of all requests.
 */
export type RequestScreen = 'new' | 'method' | 'pending' | 'approved' | 'returned' | 'list'

export const requestsMenu: readonly MenuGroup<RequestScreen>[] = [
  { title: ['ثبت', 'Entry'], items: [
    { id: 'new', title: ['درخواست وجه جدید', 'New request'] },
  ] },
  { title: ['فهرست‌ها', 'Lists'], items: [
    { id: 'method', title: ['تعیین نحوهٔ پرداخت (خزانه‌دار)', 'Payment method (treasurer)'] },
    { id: 'pending', title: ['در حال تایید', 'Pending approval'] },
    { id: 'approved', title: ['تایید شده جهت پرداخت', 'Approved for payment'] },
    { id: 'returned', title: ['عودت‌شده به درخواست کننده', 'Returned to requesters'] },
    { id: 'list', title: ['همهٔ درخواست‌ها', 'All requests'] },
  ] },
]
