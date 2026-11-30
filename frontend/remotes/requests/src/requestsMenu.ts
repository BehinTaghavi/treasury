import type { MenuGroup } from '@treasury/ui-kit'

/**
 * The screens of «درخواست وجه», in the white side menu of the look the owner approved on 20 Nov 2026 (as «دریافت‌ها», «پرداخت‌ها» and
 * «اطلاعات پایه»); until 30 Nov 2026 this area still had its row of tabs (owner: «چرا … شکل منوها به قبل برگشته است؟»). Same order as the tabs.
 */
export type RequestScreen = 'new' | 'list' | 'approved'

export const requestsMenu: readonly MenuGroup<RequestScreen>[] = [
  { title: ['ثبت', 'Entry'], items: [
    { id: 'new', title: ['درخواست وجه جدید', 'New request'] },
  ] },
  { title: ['فهرست‌ها', 'Lists'], items: [
    { id: 'list', title: ['فهرست درخواست‌ها و تایید', 'Requests and approval'] },
    { id: 'approved', title: ['تایید شده جهت پرداخت', 'Approved for payment'] },
  ] },
]
