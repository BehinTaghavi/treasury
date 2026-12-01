import { describe, expect, it } from 'vitest'
import { sayadLayout } from './chequeLayout'
import { chequeValue, chequeValues, type ChequeData } from './chequeValues'

const cheque: ChequeData = { dueDate: '1405/11/30', amount: 663_000_000, currency: 'IRR', unit: 'Rial', payee: 'شرکت پارس', nationalId: '10101010103',
  purpose: 'خرید ورق', sheba: 'IR460120000000003123456789', texts: ['غیرقابل انتقال', 'حامل'] }

// Cheque printing, step 3: every box of the layout gets its text as the owner writes his cheques.
describe('cheque values', () => {
  it('fills the uniform Sayad layout', () => {
    expect(chequeValues(sayadLayout, cheque)).toEqual([
      '۱۴۰۵/۱۱/۳۰', 'سی‌ام بهمن ماه ۱۴۰۵', 'ششصد و شصت و سه میلیون ریال تمام', 'شرکت پارس', '۱۰۱۰۱۰۱۰۱۰۳', 'بابت خرید ورق', '***۶۶۳٬۰۰۰٬۰۰۰***',
    ])
  })
  it('writes Toman, the fixed texts, the Sheba and a free text', () => {
    expect(chequeValue('AmountInWords', { ...cheque, unit: 'Toman' })).toBe('شصت و شش میلیون و سیصد هزار تومان تمام')
    expect(chequeValue('FixedTexts', cheque)).toBe('غیرقابل انتقال – حامل')
    expect(chequeValue('PayeeAccount', cheque)).toBe('IR46 0120 0000 0000 3123 4567 89')
    expect(chequeValue('FreeText', cheque, 'مهر شرکت')).toBe('مهر شرکت')
  })
  it('writes a foreign-currency cheque in English with the Gregorian date (Q18)', () => {
    const usd = { ...cheque, amount: 12_500, currency: 'USD', currencyName: 'US dollars' }
    expect([chequeValue('AmountInWords', usd), chequeValue('AmountInEnglish', usd), chequeValue('GregorianDate', usd), chequeValue('AmountDigits', usd)])
      .toEqual(['', 'Twelve thousand five hundred US dollars only', '2027/02/19', '***12,500***'])
  })
  it('leaves the date of a guarantee cheque empty', () => {
    expect(chequeValue('DateDigits', { ...cheque, dueDate: null })).toBe('')
  })
})
