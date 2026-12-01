import { describe, expect, it } from 'vitest'
import { chequeAmountDigits, chequeAmountInEnglish, chequeAmountInWords, chequeDateDigits, chequeDateInWords, chequeGregorianDate, dayOrdinal } from './chequeText'

// Cheque printing (owner's answers to Q13–Q18 and his hand-filled Sayad cheques, 1 Dec 2026).
describe('cheque texts', () => {
  it('writes the date in figures and in words as on the owner’s cheques', () => {
    expect(chequeDateDigits('1405/11/30')).toBe('۱۴۰۵/۱۱/۳۰')
    expect(chequeDateDigits('۱۴۰۶/۵/۳')).toBe('۱۴۰۶/۰۵/۰۳')
    expect(chequeDateInWords('1405/11/30')).toBe('سی‌ام بهمن ماه ۱۴۰۵')
    expect(chequeDateInWords('1406/05/03')).toBe('سوم مرداد ماه ۱۴۰۶')
    expect([1, 2, 3, 10, 13, 20, 21, 23, 30, 31].map(dayOrdinal))
      .toEqual(['یکم', 'دوم', 'سوم', 'دهم', 'سیزدهم', 'بیستم', 'بیست و یکم', 'بیست و سوم', 'سی‌ام', 'سی و یکم'])
    expect(chequeDateInWords('x')).toBe('')
  })
  it('ends the amount in words with «تمام», in Rial by default or Toman (Q15)', () => {
    expect(chequeAmountInWords(663_000_000)).toBe('ششصد و شصت و سه میلیون ریال تمام')
    expect(chequeAmountInWords(1_000_000_000)).toBe('یک میلیارد ریال تمام')
    expect(chequeAmountInWords(663_000_000, 'Toman')).toBe('شصت و شش میلیون و سیصد هزار تومان تمام')
    expect(chequeAmountInWords(1_005, 'Toman')).toBe('یکصد تومان و پنج ریال تمام')
  })
  it('guards the amount in figures', () => {
    expect(chequeAmountDigits(663_000_000)).toBe('***۶۶۳٬۰۰۰٬۰۰۰***')
    expect(chequeAmountDigits(663_000_000, 'Toman')).toBe('***۶۶٬۳۰۰٬۰۰۰***')
  })
  it('writes the Gregorian date and the amount in English for foreign-currency cheques (Q18)', () => {
    expect(chequeGregorianDate('1405/11/30')).toBe('2027/02/19')
    expect(chequeAmountInEnglish(1_250.05, 'US dollars')).toBe('One thousand two hundred and fifty US dollars and 5/100 only')
    expect(chequeAmountInEnglish(2_000_000, 'euros')).toBe('Two million euros only')
  })
})
