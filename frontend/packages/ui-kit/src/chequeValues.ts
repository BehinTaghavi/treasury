/**
 * The text of every box of a cheque layout for one cheque (cheque printing, step 3; the layout screen uses the same with sample values),
 * written as the company writes its Sayad cheques by hand (owner, 1 Dec 2026): Persian digits, the date in words, the amount in words in
 * Rial or Toman ending «تمام», the guarded amount, «بابت» from the payment sheet, the fixed texts chosen for the cheque.
 */
import type { ChequeFieldKey, ChequeLayout } from './chequeLayout'
import {
  chequeAmountDigits, chequeAmountInEnglish, chequeAmountInWords, chequeDateDigits, chequeDateInWords, chequeGregorianDate, type ChequeUnit,
} from './chequeText'

export interface ChequeData {
  /** Jalali due date ("1405/11/30"); empty for a guarantee cheque. */
  dueDate: string | null
  amount: number
  currency: string
  unit: ChequeUnit
  payee: string
  nationalId: string | null
  purpose: string
  sheba: string | null
  texts: string[]
  /** The currency's English name for a foreign-currency cheque ("US dollars"). */
  currencyName?: string
}

const fa = (s: string) => s.replace(/\d/g, d => '۰۱۲۳۴۵۶۷۸۹'[Number(d)]!)
const shebaText = (s: string) => s.replace(/\s/g, '').replace(/(.{4})(?!$)/g, '$1 ')

export function chequeValue(field: ChequeFieldKey, d: ChequeData, freeText?: string | null): string {
  const rial = d.currency === 'IRR'
  switch (field) {
    case 'DateDigits': return d.dueDate ? chequeDateDigits(d.dueDate) : ''
    case 'DateInWords': return d.dueDate ? chequeDateInWords(d.dueDate) : ''
    // A foreign-currency cheque writes its amount in English (Q18); a Rial cheque in Persian words, in Rial or Toman (Q15).
    case 'AmountInWords': return rial ? chequeAmountInWords(d.amount, d.unit) : ''
    case 'AmountDigits': return rial ? chequeAmountDigits(d.amount, d.unit) : `***${d.amount.toLocaleString('en-US')}***`
    case 'Payee': return d.payee
    case 'PayeeNationalId': return d.nationalId ? fa(d.nationalId) : ''
    case 'Purpose': return d.purpose ? `بابت ${d.purpose}` : ''
    case 'PayeeAccount': return d.sheba ? shebaText(d.sheba) : ''
    case 'FixedTexts': return d.texts.join(' – ')
    case 'GregorianDate': return d.dueDate && !rial ? chequeGregorianDate(d.dueDate) : ''
    case 'AmountInEnglish': return rial ? '' : chequeAmountInEnglish(d.amount, d.currencyName ?? d.currency)
    case 'FreeText': return freeText ?? ''
  }
}

/** The text of each box of `layout`, by its index. */
export function chequeValues(layout: ChequeLayout, d: ChequeData): string[] {
  return layout.fields.map(f => chequeValue(f.field, d, f.text))
}
