/**
 * Lists the payment request screens take from Basic Information (reference-svc and accounts-svc), loaded once per screen.
 */
import { ref } from 'vue'
import type { TreasuryApi } from '@treasury/ui-kit'

export interface Entry { id: string; name: string; code?: string | null; isActive?: boolean }
export interface Requester { id: string; number: number; fullName: string; departmentId: string | null; costCenterCode: string; isActive: boolean; personDetailCode: string | null }
/** An entry of «ذینفعان / متعهدین / ضامنین»; only the group «ذینفعان» is paid (owner, 19 Nov 2026). */
/** Bank details are optional (report no. 3 on the cloud treasury, item 3); the card is the beneficiary's own (item 6). */
export interface Beneficiary {
  id: string; detailCode: string; legalName: string; sheba: string | null; isActive: boolean; isBeneficiary?: boolean
  bankId?: string | null; accountNumber?: string | null; cardNumber?: string | null
}
/** A received cheque that may be transferred: in the cash desk with the status «ثبت صیادی شد» (cashflow-svc). */
export interface TransferableCheque {
  id: string; kind: string; number: string | null; bankName: string | null; amount: number; currency: string; dueDate: string | null; counterparty: string
  allowedActions: string[]; details: { sayadId: string | null; transferId?: string | null } | null
}
export interface PurposeGroup { id: string; number: number; direction: 'Receipt' | 'Payment'; name: string; reference1Id: string | null; reference2Id: string | null; isActive: boolean }
export interface Purpose { id: string; groupId: string; name: string; isActive: boolean }
export interface Department { id: string; number: number; name: string; isActive: boolean }
export interface CashDesk { id: string; name: string; currencyCode: string; isActive: boolean }
export interface BankAccount {
  id: string; accountNumber: string; bankId: string; branchName: string | null; currencyCode: string; isActive: boolean
  /** The company's bank cards on this account (card to card is paid from one of them). */
  cards?: { number: string; holderName?: string | null }[] | null
}

export function useLookups(api: TreasuryApi) {
  const requesters = ref<Requester[]>([])
  const beneficiaries = ref<Beneficiary[]>([])
  const groups = ref<PurposeGroup[]>([])
  const references = ref<Entry[]>([])
  const departments = ref<Department[]>([])
  const currencies = ref<Entry[]>([])
  const banks = ref<Entry[]>([])
  const desks = ref<CashDesk[]>([])
  const bankAccounts = ref<BankAccount[]>([])

  async function load() {
    const [rq, bf, g, rf, d, c, b, k, a] = await Promise.all([
      api.get<Requester[]>('/api/reference/requesters?includeInactive=true'),
      api.get<Beneficiary[]>('/api/reference/beneficiaries?includeInactive=true&role=Beneficiary'),
      api.get<PurposeGroup[]>('/api/reference/purpose-groups'),
      api.get<Entry[]>('/api/reference/references?includeInactive=true'),
      api.get<Department[]>('/api/reference/departments'),
      api.get<Entry[]>('/api/reference/currencies'),
      api.get<Entry[]>('/api/reference/banks?includeInactive=true'),
      api.get<CashDesk[]>('/api/accounts/cash-desks?includeInactive=true'),
      api.get<BankAccount[]>('/api/accounts/bank-accounts?includeInactive=true'),
    ])
    if (rq.ok) requesters.value = rq.value
    if (bf.ok) beneficiaries.value = bf.value
    if (g.ok) groups.value = g.value
    if (rf.ok) references.value = rf.value
    if (d.ok) departments.value = d.value
    if (c.ok) currencies.value = c.value
    if (b.ok) banks.value = b.value
    if (k.ok) desks.value = k.value
    if (a.ok) bankAccounts.value = a.value
  }

  const bankName = (id: string | null | undefined) => banks.value.find(b => b.id === id)?.name ?? ''
  const accountTitle = (a: BankAccount) => `${bankName(a.bankId)} – ${a.accountNumber}${a.branchName ? ` (${a.branchName})` : ''}`

  return { requesters, beneficiaries, groups, references, departments, currencies, banks, desks, bankAccounts, load, bankName, accountTitle }
}

/** Payment methods in the manual's order («نوع پرداخت»). */
export const methods: { value: string; fa: string; en: string }[] = [
  { value: 'CurrentCheque', fa: 'چک روز (نقدی)', en: 'Current cheque' },
  { value: 'PostDatedCheque', fa: 'چک مدت‌دار', en: 'Post-dated cheque' },
  { value: 'GuaranteeCheque', fa: 'چک تضمینی (انتظامی)', en: 'Guarantee cheque' },
  { value: 'Cash', fa: 'پرداخت نقدی', en: 'Cash' },
  { value: 'PromissoryNote', fa: 'سفته', en: 'Promissory note' },
  { value: 'GuaranteeNote', fa: 'سفته تضمینی (انتظامی)', en: 'Guarantee note' },
  { value: 'Transfer', fa: 'نقل و انتقال (بین بانکی)', en: 'Bank transfer' },
  { value: 'CardToCard', fa: 'کارت به کارت', en: 'Card to card' },
  // Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 4: two more under «کارت به کارت».
  { value: 'BankToCard', fa: 'بانک به کارت', en: 'Bank to card' },
  { value: 'CashDeskToCard', fa: 'صندوق به کارت', en: 'Cash desk to card' },
  // Owner, 19 Nov 2026: a received cheque registered in Sayad is handed on to the beneficiary.
  { value: 'ChequeTransfer', fa: 'ثبت انتقال (خرج چک)', en: 'Cheque transfer (endorsement)' },
  // Owner, 21 Nov 2026 (answer to Q82): every transfer between the company's own bank accounts needs a request and its approval.
  { value: 'OwnAccountTransfer', fa: 'نقل و انتقال بین بانک‌های شرکت', en: "Transfer between the company's accounts" },
]

/** The methods paid to the beneficiary's bank card (report no. 3, item 5). */
export const CARD_METHODS = ['CardToCard', 'BankToCard', 'CashDeskToCard']
/** The methods paid from a cash desk. */
export const DESK_METHODS = ['Cash', 'CashDeskToCard']

/** How a «نقل و انتقال (بین بانکی)» is sent (report no. 3, item 5); Paya, Satna and Pol go to a Sheba. */
export const transferKinds: { value: string; fa: string; en: string }[] = [
  { value: 'Paya', fa: 'پایا', en: 'Paya' },
  { value: 'Satna', fa: 'ساتنا', en: 'Satna' },
  { value: 'Pol', fa: 'پل', en: 'Pol' },
  { value: 'Internal', fa: 'انتقال داخلی همان بانک', en: 'Internal transfer (same bank)' },
]

/** The payment method of a request that moves money between two bank accounts of the company (no beneficiary, no purpose group). */
export const OWN_TRANSFER = 'OwnAccountTransfer'
/** What is sent in place of the beneficiary and the purpose group of such a request: requests-svc does not ask for them. */
export const NO_ID = '00000000-0000-0000-0000-000000000000'


/** States of a request (owner, 29 Nov 2026: registered by the requester, payment method by the treasurer, then approval). */
export const stateNames: Record<string, [string, string]> = {
  Registered: ['در انتظار تعیین نحوهٔ پرداخت', 'Waiting for payment method'], PendingApproval: ['در حال تایید', 'Pending approval'],
  Returned: ['عودت به درخواست کننده', 'Returned to the requester'],
  Approved: ['تایید شده', 'Approved'], Paid: ['پرداخت شده', 'Paid'], Cancelled: ['ابطال شده', 'Cancelled'],
}

/**
 * Priority 1 is the highest (owner's report of 28 Nov 2026, item 9, and his answer the same day); a new request is «۳ – عادی».
 * The list waiting for payment shows priority 1 first, then the oldest date.
 */
export const priorityNames: Record<number, [string, string]> = { 1: ['خیلی فوری', 'very urgent'], 2: ['فوری', 'urgent'], 3: ['عادی', 'normal'] }
export const NORMAL_PRIORITY = '3'
export function priorityText(p: number, fa: boolean): string {
  const n = priorityNames[p]
  return `${fa ? p.toLocaleString('fa-IR') : p}${n ? ` – ${fa ? n[0] : n[1]}` : ''}`
}
