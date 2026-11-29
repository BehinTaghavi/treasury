import { COMPANY_LOGO_PATH, COMPANY_PATH, type CompanyProfile, type TreasuryApi } from '@treasury/ui-kit'

/**
 * What the payment sheet of a cheque transfer shows («برگ پرداخت – رسید واگذاری چک», owner, 19 Nov 2026, item 6 of «ثبت انتقال (خرج
 * چک)»), and its two fixed texts in the owner's words.
 */
export interface TransferSheet {
  company: { name: string; logoUrl: string | null }
  /** Serial number of the payment sheet, from 1 each fiscal year (owner's answer to Q57); null on a transfer recorded before 19 Nov 2026. */
  sheetNumber: number | null
  /** Who signs besides the two parties (owner's answer to Q57), chosen among the permission holders of the transfer (report no. 8). */
  signers: { id: string; name: string; position: string | null }[]
  /** Number of the approved payment request the transfer pays; null when it could not be read. */
  requestNumber: number | null
  /** Date of the transfer in Sayad. */
  date: string
  /** Tracking code of the transfer in the Sayad system. */
  sayadTracking: string
  receiverName: string
  receiverDetailCode: string | null
  purposeGroupName: string | null
  purpose: string | null
  cheque: {
    sayadId: string | null; number: string; bankName: string | null; branchName: string | null; accountNumber: string | null
    dueDate: string | null; amount: number; currency: string
    /** The holder of the account written on the cheque, when it is not the payer («اگر چک شخص دیگری است»). */
    accountHolder: string | null
    /** Who gave the cheque to the company. */
    payerName: string
  }
  recordedBy: string
  note: string | null
}

/** The owner's words (19 Nov 2026), printed as given. */
export const deliverySentence: [string, string] = ['چک جهت وصول بابت بدهی تحویل می‌شود.', 'The cheque is handed over for collection, on account of a debt.']
export const footText: [string, string] = [
  'چک با مشخصات بالا پس از ثبت و تایید انتقال در سامانه صیاد بابت بدهی شرکت واگذار شد. تسویه بدهی به میزان وجه وصول شده از چک خواهد بود و صرف تحویل و انتقال چک به معنای برائت ذمه از شرکت نیست.',
  'The cheque described above was handed over on account of the company\'s debt after its transfer was registered and confirmed in the Sayad system. The debt is settled to the extent of the money collected from the cheque; handing over and transferring the cheque does not by itself discharge the company.',
]

/** What the sheet reads of a cheque (cashflow-svc `InstrumentView`). */
interface SheetCheque {
  number: string | null; bankName: string | null; amount: number; currency: string; dueDate: string | null; counterparty: string
  destination: string | null
  details: { branchName: string | null; sayadId: string | null; accountNumber?: string | null; accountHolder?: string | null } | null
  history: {
    action: string; date: string; userId: string; reference: string | null; note: string | null
    details: { partyName: string | null; partyDetailCode?: string | null; purpose: string | null; sayadTracking: string | null; paymentRequestId?: string | null
      sheetNumber?: number | null; signers?: { id: string; name: string; position: string | null }[] | null } | null
  }[]
}

/**
 * Builds the payment sheet of the latest transfer of a received cheque from cashflow-svc (the cheque and its step), requests-svc (the
 * request it paid) and reference-svc (the company's name). Used by «عملیات چک‌های دریافتی» and by «پرداخت‌ها → ثبت انتقال (خرج چک)», so
 * both print the same sheet. `logoUrl` gives the company's logo as the caller reads it (with the login token once there is one).
 */
export async function loadTransferSheet(
  api: TreasuryApi, chequeId: string, logoUrl: () => Promise<string | null>,
): Promise<{ ok: true; sheet: TransferSheet } | { ok: false; code: string }> {
  const full = await api.get<SheetCheque>(`/api/cashflow/instruments/${chequeId}`)
  if (!full.ok) return { ok: false, code: full.code }
  const step = [...full.value.history].reverse().find(h => h.action === 'Endorse')
  if (!step) return { ok: false, code: 'Instrument.InvalidTransition' }
  const [request, company] = await Promise.all([
    step.details?.paymentRequestId
      ? api.get<{ number: number; purposeGroupName: string }>(`/api/requests/payment-requests/${step.details.paymentRequestId}`)
      : Promise.resolve(null),
    api.get<CompanyProfile>(COMPANY_PATH),
  ])
  const c = full.value
  const d = c.details
  return {
    ok: true,
    sheet: {
      company: { name: company.ok ? company.value.name ?? '' : '', logoUrl: company.ok && company.value.hasLogo ? await logoUrl() : null },
      sheetNumber: step.details?.sheetNumber ?? null, signers: step.details?.signers ?? [],
      requestNumber: request?.ok ? request.value.number : null,
      date: step.date, sayadTracking: step.details?.sayadTracking ?? step.reference ?? '',
      receiverName: step.details?.partyName ?? c.destination ?? '', receiverDetailCode: step.details?.partyDetailCode ?? null,
      purposeGroupName: request?.ok ? request.value.purposeGroupName : null, purpose: step.details?.purpose ?? null,
      cheque: {
        sayadId: d?.sayadId ?? null, number: c.number ?? '', bankName: c.bankName, branchName: d?.branchName ?? null, accountNumber: d?.accountNumber ?? null,
        dueDate: c.dueDate, amount: c.amount, currency: c.currency, accountHolder: d?.accountHolder ?? null, payerName: c.counterparty,
      },
      recordedBy: step.userId, note: step.note,
    },
  }
}

/** Reads the company's logo once for the sheets of a screen; `token` is the login token once there is one. */
export function companyLogoReader(apiBase: string, token?: () => string | undefined): () => Promise<string | null> {
  let logo: string | null | undefined
  return async () => {
    if (logo !== undefined) return logo
    try {
      const t = token?.()
      const res = await fetch(`${apiBase}${COMPANY_LOGO_PATH}`, { cache: 'no-store', headers: t ? { Authorization: `Bearer ${t}` } : {} })
      logo = res.ok ? URL.createObjectURL(await res.blob()) : null
    } catch { logo = null }
    return logo
  }
}

/** Opens the browser's print window once the sheet's logo has loaded (or after a moment); only the sheet is printed. */
export async function printSheetWhenReady(): Promise<void> {
  const img = document.querySelector<HTMLImageElement>('.tr-print-root .logo')
  if (img && !img.complete) await new Promise(done => { img.onload = img.onerror = () => done(null); setTimeout(() => done(null), 1500) })
  window.print()
}
