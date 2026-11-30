/** A petty cash statement («ثبت پرداخت های تنخواه گردان») as cashflow-svc returns it. */
export interface PettyCashLine {
  paymentDate: string; purposeGroupId: string; purposeGroupName: string; purpose: string; amount: number; ledgerAccountCode: string | null
  detail1Code: string | null; detail2Code: string | null; reference1: string | null; reference2: string | null; approved: boolean; aboveCeiling: boolean
}

export interface PettyCashStatement {
  id: string; fiscalYear: number; number: number; date: string; fundId: string; holderDetailCode: string; holderName: string; fundLedgerAccountCode: string | null
  fundAmount: number; payCeiling: number; recordedBy: string; note: string | null; lines: PettyCashLine[]; total: number; approvedTotal: number; rejectedTotal: number
  remaining: number; state: 'Draft' | 'Recorded'; finalisedBy: string | null; finalisedAt: string | null; replenishmentRequestId: string | null
  replenishmentRequestNumber: number | null; voucherConfirmed: boolean; version: number
  /** Each «خروج از ثبت قطعی» (owner's answer to QE14). */
  reopenings?: { by: string; at: string; reason: string }[] | null
}
