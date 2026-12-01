/**
 * The layout of a cheque type as cashflow-svc keeps it (Domain ChequeLayout; docs/domain/cheque-printing.md, section 3): the cheque's size
 * and its boxes, in millimetres from the cheque's top-right corner. Shared by the layout screen (Basic Information) and printing (payments).
 */
export type ChequeFieldKey = 'DateDigits' | 'DateInWords' | 'AmountInWords' | 'Payee' | 'PayeeNationalId' | 'AmountDigits' | 'Purpose' | 'PayeeAccount'
  | 'FixedTexts' | 'GregorianDate' | 'AmountInEnglish' | 'FreeText'
export interface ChequeFieldBox { field: ChequeFieldKey; x: number; y: number; width: number; height: number; fontSize: number; bold: boolean; align: 'Right' | 'Center' | 'Left'; text?: string | null }
export interface ChequeLayout { widthMm: number; heightMm: number; fields: ChequeFieldBox[] }

/** The names of the fields on the layout screen, in the order of section 3. */
export const chequeFieldNames: Record<ChequeFieldKey, [string, string]> = {
  DateDigits: ['تاریخ (عددی)', 'Date (figures)'],
  DateInWords: ['تاریخ به حروف', 'Date in words'],
  AmountInWords: ['مبلغ به حروف', 'Amount in words'],
  Payee: ['در وجه', 'Pay to'],
  PayeeNationalId: ['کد ملی / شناسه ملی ذینفع', "Payee's national code / ID"],
  AmountDigits: ['مبلغ (عددی)', 'Amount (figures)'],
  Purpose: ['بابت', 'Purpose'],
  PayeeAccount: ['واریز به حساب / شبا', 'To account / Sheba'],
  FixedTexts: ['عبارت‌های ثابت', 'Fixed texts'],
  GregorianDate: ['تاریخ میلادی', 'Gregorian date'],
  AmountInEnglish: ['مبلغ به انگلیسی', 'Amount in English'],
  FreeText: ['متن آزاد', 'Free text'],
}

/** Every field may be placed once, a free text as often as wanted (Domain: ChequeLayout.Validated). */
export function fieldsToAdd(layout: ChequeLayout): ChequeFieldKey[] {
  return (Object.keys(chequeFieldNames) as ChequeFieldKey[]).filter(k => k === 'FreeText' || !layout.fields.some(f => f.field === k))
}

/** A box moved by (dx, dy) millimetres stays inside the cheque; positions are kept to tenths of a millimetre. */
export function moveBox(box: ChequeFieldBox, dx: number, dy: number, layout: ChequeLayout): ChequeFieldBox {
  const round = (v: number) => Math.round(v * 10) / 10
  return {
    ...box,
    x: round(Math.min(Math.max(0, box.x + dx), layout.widthMm - box.width)),
    y: round(Math.min(Math.max(0, box.y + dy), layout.heightMm - box.height)),
  }
}

/** A box resized by (dw, dh) millimetres, at least 2 mm and still inside the cheque (its top-right corner stays). */
export function resizeBox(box: ChequeFieldBox, dw: number, dh: number, layout: ChequeLayout): ChequeFieldBox {
  const round = (v: number) => Math.round(v * 10) / 10
  return {
    ...box,
    width: round(Math.min(Math.max(2, box.width + dw), layout.widthMm - box.x)),
    height: round(Math.min(Math.max(2, box.height + dh), layout.heightMm - box.y)),
  }
}

/** A new box near the top-right corner, sized for its field. */
export function newBox(field: ChequeFieldKey): ChequeFieldBox {
  const wide: ChequeFieldKey[] = ['AmountInWords', 'DateInWords', 'AmountInEnglish', 'PayeeAccount']
  return { field, x: 10, y: 10, width: wide.includes(field) ? 90 : 45, height: 6, fontSize: field === 'Purpose' || field === 'FixedTexts' ? 9 : 11, bold: false,
    align: 'Right', text: field === 'FreeText' ? '' : null }
}

/** The starting layout of a new cheque type, the uniform Sayad cheque (the same as cashflow-svc's ChequeLayout.Sayad). */
export const sayadLayout: ChequeLayout = {
  widthMm: 175, heightMm: 80, fields: [
    { field: 'DateDigits', x: 20, y: 9, width: 38, height: 6, fontSize: 12, bold: true, align: 'Center' },
    { field: 'DateInWords', x: 23, y: 19, width: 100, height: 6, fontSize: 11, bold: false, align: 'Right' },
    { field: 'AmountInWords', x: 41, y: 28, width: 114, height: 7, fontSize: 11, bold: false, align: 'Right' },
    { field: 'Payee', x: 20, y: 37, width: 52, height: 7, fontSize: 11, bold: false, align: 'Right' },
    { field: 'PayeeNationalId', x: 73, y: 37, width: 25, height: 7, fontSize: 10, bold: false, align: 'Center' },
    { field: 'Purpose', x: 99, y: 37, width: 38, height: 7, fontSize: 8, bold: false, align: 'Right' },
    { field: 'AmountDigits', x: 98, y: 52, width: 62, height: 6, fontSize: 12, bold: true, align: 'Center' },
  ],
}
