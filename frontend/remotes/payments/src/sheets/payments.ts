/**
 * What the payment screens share (new-version manual «ج-عملیات پرداخت»): the approved payment requests treasury pays, the payment sheets
 * («برگ پرداخت») as the API returns them, and the Persian and English names of their choices.
 */
import { ref } from 'vue'
import type { TreasuryApi } from '@treasury/ui-kit'
import type { NoteAttachments, NoteChecks } from '@treasury/cashflow-ui/notes'

/** A request of «فهرست درخواست وجه های تایید شده جهت پرداخت» (requests-svc), with what the payment forms need from it. */
export interface PaidRequest {
  id: string; number: number; date: string; requesterName: string; requesterDepartmentId: string | null; costCenterCode: string | null
  beneficiaryName: string; beneficiaryDetailCode: string; purposeGroupId: string; purposeGroupName: string; purpose: string
  reference1: string | null; reference2: string | null; amount: number; currency: string; method: string; priority: number; payFromKind: string | null
  payFromId: string | null; dueDate: string | null; departmentId: string | null; hasMainBeneficiaries: boolean; attachments: number; note: string | null
  state: string; paidAmount: number; files: { id: string; fileName: string }[] | null
  /** Transfer: the Sheba or account to send to; card to card: the beneficiary's card. */
  transferAccount?: string | null; cardNumber?: string | null
  /** Transfer: Paya, Satna, Pol or Internal; card to card: the company's card (report no. 3 on the cloud treasury, item 5). */
  transferKind?: string | null; sourceCard?: string | null
}

export interface IssuedLine {
  id: string; kind: string; number: string | null; amount: number; currency: string; amountInRial: number; issueDate: string; dueDate: string | null
  state: string; allowedActions: string[]; bankAccountId: string | null; sayadRegistrationRequired: boolean; sayadRegisteredAt: string | null
  sayadRegisteredBy: string | null; canChangeSayadRegistration: boolean; version: number
  details: { onDemand?: boolean; checks?: NoteChecks | null } | null
  history: { action: string; date: string; note: string | null }[]
}

export interface PaymentSigner { id: string; name: string; position: string | null }

export interface PaymentSheet {
  id: string; kind: 'Cheques' | 'Cash' | 'Notes' | 'Transfer'; fiscalYear: number; number: number; date: string; recordedAt: string; recordedBy: string
  paymentRequestId: string; requestNumber: number; requestDate: string; requestMethod: string; beneficiaryDetailCode: string; beneficiaryName: string
  purposeGroupId: string; purposeGroupName: string; purpose: string; reference1: string | null; reference2: string | null; departmentId: string | null
  requesterName: string | null; currency: string; total: number; totalRial: number; cashDeskId: string | null; rateToRial: number | null
  instrumentCount: number; state: string; note: string | null; signers: PaymentSigner[]; voucherConfirmed: boolean
  noteTerms: {
    form: string; maturity: string; commitmentSubject: string | null; returnTerms: string | null; receivedBy: string | null
    receiverNationalCode: string | null; receiverPhone: string | null; attachments: NoteAttachments
  } | null
  instruments: IssuedLine[] | null
  /** The latest state of each cheque or note, in the lists (owner, 30 Nov 2026). */
  instrumentStatuses?: { state: string; reachedDueDate: boolean; id: string; number: string | null; kind: string | null }[] | null
  collective?: { detailCode: string; name: string; purposeGroupName: string; purpose: string; amount: number; reference1: string | null; reference2: string | null }[] | null
  adjustments?: { isDebit: boolean; accountCode: string; detailCode: string | null; amount: number; description: string }[] | null
  bankAccountId?: string | null; transferMethod?: string | null; trackingNumber?: string | null; destinationAccount?: string | null; sourceCardNumber?: string | null
}

export type SheetKind = PaymentSheet['kind']

/** Requests-svc's «نوع پرداخت» and the form that pays it (manual: «نوع پرداختها»). */
export const methodNames: Record<string, [string, string]> = {
  CurrentCheque: ['چک روز (نقدی)', 'Current cheque'], PostDatedCheque: ['چک مدت‌دار', 'Post-dated cheque'],
  GuaranteeCheque: ['چک تضمینی (انتظامی)', 'Guarantee cheque'], Cash: ['پرداخت نقدی', 'Cash'], PromissoryNote: ['سفته', 'Promissory note'],
  GuaranteeNote: ['سفته تضمینی (انتظامی)', 'Guarantee note'], Transfer: ['نقل و انتقال (بین بانکی)', 'Bank transfer'], CardToCard: ['کارت به کارت', 'Card to card'],
  // Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 4.
  BankToCard: ['بانک به کارت', 'Bank to card'], CashDeskToCard: ['صندوق به کارت', 'Cash desk to card'],
}

export function kindOf(method: string): SheetKind | null {
  if (method === 'CurrentCheque' || method === 'PostDatedCheque' || method === 'GuaranteeCheque') return 'Cheques'
  // «صندوق به کارت» is cash paid into the beneficiary's card; «بانک به کارت» a transfer to it (report no. 3, items 4 and 5).
  if (method === 'Cash' || method === 'CashDeskToCard') return 'Cash'
  if (method === 'PromissoryNote' || method === 'GuaranteeNote') return 'Notes'
  if (method === 'Transfer' || method === 'CardToCard' || method === 'BankToCard') return 'Transfer'
  return null
}

export const isGuarantee = (method: string) => method === 'GuaranteeCheque' || method === 'GuaranteeNote'

export const sheetNames: Record<SheetKind, [string, string]> = {
  Cheques: ['برگ پرداخت چک', 'Cheque payment sheet'], Cash: ['برگ پرداخت نقدی', 'Cash payment sheet'], Notes: ['برگ پرداخت (تحویل) سفته', 'Note payment sheet'],
  Transfer: ['برگ پرداخت انتقال وجه', 'Transfer payment sheet'],
}

/** How the money leaves the bank account on a transfer sheet (owner's answer to QE11). */
export const transferMethodNames: Record<string, [string, string]> = {
  Paya: ['پایا', 'Paya'], Satna: ['ساتنا', 'Satna'], Pol: ['پل', 'Pol'], Internal: ['انتقال داخلی (همان بانک)', 'Internal (same bank)'], CardToCard: ['کارت به کارت', 'Card to card'],
  BankToCard: ['بانک به کارت', 'Bank to card'], CashDeskToCard: ['صندوق به کارت', 'Cash desk to card'],
}

/** Kinds of a cheque on the cheque payment form (manual «نوع چک»). */
export const chequeKindNames: Record<string, [string, string]> = {
  Current: ['چک روز (نقدی)', 'Current'], PostDated: ['چک مدت‌دار', 'Post-dated'], Guarantee: ['چک انتظامی', 'Guarantee'],
}

export const issuedStateNames: Record<string, [string, string]> = {
  Issued: ['صادر شده – نزد خزانه', 'Issued – at treasury'], Delivered: ['تحویل شده به ذینفع', 'Handed to the beneficiary'], Cancelled: ['ابطال شده', 'Cancelled'],
  PaidByBank: ['وصول شده', 'Paid by the bank'], BouncedAtBank: ['برگشت شده', 'Bounced'],
}

/** «تعهد پرداخت …»: the text of the note payment sheet, the reverse of the note receipt's confirmation. */
export const noteHandOverText: [string, string] = [
  'سفته‌های فوق با مشخصات و بابت درج‌شده از طرف شرکت صادر و به ذینفع تحویل شد و تحویل‌گیرنده دریافت آن‌ها را تأیید می‌کند.',
  'The notes above, with the particulars and purpose stated, were issued by the company and handed to the beneficiary; the receiver confirms receiving them.',
]

/** Added for guarantee notes. */
export const guaranteeReturnText: [string, string] = [
  'این سفته‌ها صرفاً برای تضمین تعهد مذکور است و پس از انجام تعهد باید به شرکت مسترد شود.',
  'These notes only secure the commitment stated and are to be returned to the company once it is met.',
]

/** The approved requests of a year, and those a form of one kind pays (requests-svc: sorted by payment method, then priority). */
export function useApproved(api: TreasuryApi) {
  const approved = ref<PaidRequest[]>([])
  const error = ref<string | null>(null)
  async function load(year: number | string) {
    const r = await api.get<PaidRequest[]>(`/api/requests/payment-requests?year=${year}&state=Approved`)
    if (r.ok) { approved.value = r.value; error.value = null } else error.value = r.code
  }
  const ofKind = (kind: SheetKind) => approved.value.filter(r => kindOf(r.method) === kind)
  return { approved, error, load, ofKind }
}

export const remainingOf = (r: PaidRequest) => r.amount - r.paidAmount

/**
 * Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 13: a request of 1,200,000,000 Rial paid with two cheques — the first
 * cheque starts with the whole amount and is changed to 1,000,000,000; the second must then take the 200,000,000 left by itself, and «اگر
 * مبلغ نهایی کمتر ... اصلاح شود مبلغ مابقی بهمین ترتیب به چکهای بعدی ... منتقل میشود»; together they make the request's amount.
 * After cheque `edited` is changed, the cheques before it and itself stay as typed; the next cheque takes what is left of `target` less
 * the cheques after it (never below zero). When there is no next cheque and something is left, `add` is the amount of a new cheque.
 */
export function rebalance(amounts: number[], edited: number, target: number): { amounts: number[]; add: number } {
  const out = [...amounts]
  const sum = (from: number, to: number) => out.slice(from, to).reduce((s, a) => s + a, 0)
  const left = target - sum(0, edited + 1)
  if (edited + 1 < out.length) {
    out[edited + 1] = Math.max(0, left - sum(edited + 2, out.length))
    return { amounts: out, add: 0 }
  }
  return { amounts: out, add: Math.max(0, left) }
}

/** The collective rows and adjustments of PaymentExtras.vue as the API takes them (Rial amounts). */
export function extrasBody(
  collective: { detailCode: string; groupId: string; purpose: string; amount: string; ref1: string; ref2: string }[],
  adjustments: { isDebit: boolean; accountCode: string; detailCode: string; amount: string; description: string }[],
  parse: (s: string) => number | null,
) {
  return {
    collective: collective.map(c => ({ detailCode: c.detailCode, purposeGroupId: c.groupId || null, purpose: c.purpose.trim(), amount: parse(c.amount) ?? 0,
      reference1: c.ref1.trim() || null, reference2: c.ref2.trim() || null })),
    adjustments: adjustments.map(a => ({ isDebit: a.isDebit, accountCode: a.accountCode, detailCode: a.detailCode.trim() || null, amount: parse(a.amount) ?? 0,
      description: a.description.trim() })),
  }
}
