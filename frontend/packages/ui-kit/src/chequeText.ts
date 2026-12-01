/**
 * The texts printed on a cheque (docs/domain/cheque-printing.md, section 3; owner's answers to Q13–Q18 of 1 Dec 2026), as the company
 * writes them by hand on its Sayad cheques today:
 * - the date in figures with Persian digits, «۱۴۰۵/۱۱/۳۰», and in words: the day as an ordinal, the month's name and the year in figures,
 *   «سی‌ام بهمن ماه ۱۴۰۵»;
 * - the amount in words in Rial or Toman (Q15: chosen by the user, Rial by default), ending «تمام» (owner: «عبارت تمام گذاشته شود»);
 * - the amount in figures between guard marks, so nothing can be added before or after it: «***۶۶۳٬۰۰۰٬۰۰۰***»;
 * - for the cheques of foreign-currency accounts (Q18): the Gregorian date and the amount in English words.
 */
import { amountInWords } from './words'
import { fromJalali, jalaliMonthNames, parseJalaliText as parseStrict } from './jalali'
import { normaliseJalali } from './format'

/** Any typed Jalali date (Persian digits, one-digit month or day) as year, month and day. */
const parseJalaliText = (text: string) => { const n = normaliseJalali(text); return n ? parseStrict(n) : null }

export type ChequeUnit = 'Rial' | 'Toman'

const fa = (s: string) => s.replace(/\d/g, d => '۰۱۲۳۴۵۶۷۸۹'[Number(d)]!)

/** «۱۴۰۵/۱۱/۳۰» from "1405/11/30" (Persian or Latin digits accepted); '' when it is not a date. */
export function chequeDateDigits(jalali: string): string {
  const d = parseJalaliText(jalali)
  return d ? fa(`${d.year}/${String(d.month).padStart(2, '0')}/${String(d.day).padStart(2, '0')}`) : ''
}

/** The ordinal of a day: یکم، دوم، سوم … دهم … بیست و سوم … سی‌ام، سی و یکم. */
export function dayOrdinal(day: number): string {
  const words = amountInWords(day)
  if (words.endsWith('سه')) return `${words.slice(0, -2)}سوم`
  if (words.endsWith('ی')) return `${words}‌ام`
  return `${words}م`
}

/** «سی‌ام بهمن ماه ۱۴۰۵» from "1405/11/30"; '' when it is not a date. */
export function chequeDateInWords(jalali: string): string {
  const d = parseJalaliText(jalali)
  return d ? `${dayOrdinal(d.day)} ${jalaliMonthNames[d.month - 1]![0]} ماه ${fa(String(d.year))}` : ''
}

/**
 * «ششصد و شصت و سه میلیون ریال تمام». In Toman the Rial amount is divided by ten; a Rial amount that is not a whole number of Toman keeps
 * its last Rials: «… تومان و پنج ریال تمام».
 */
export function chequeAmountInWords(rial: number, unit: ChequeUnit = 'Rial'): string {
  const n = Math.floor(Math.abs(rial))
  if (!n) return ''
  if (unit === 'Rial') return `${amountInWords(n)} ریال تمام`
  const toman = Math.floor(n / 10)
  const rest = n % 10
  if (!toman) return `${amountInWords(rest)} ریال تمام`
  return `${amountInWords(toman)} تومان${rest ? ` و ${amountInWords(rest)} ریال` : ''} تمام`
}

/** «***۶۶۳٬۰۰۰٬۰۰۰***»: the amount with Persian digits and separators between guard marks; in Toman the amount divided by ten. */
export function chequeAmountDigits(rial: number, unit: ChequeUnit = 'Rial'): string {
  const n = Math.floor(Math.abs(rial))
  if (!n) return ''
  const value = unit === 'Toman' && n % 10 === 0 ? n / 10 : n
  return `***${fa(value.toLocaleString('en-US')).replace(/,/g, '٬')}***`
}

/** The Gregorian date of a Jalali day, "2027/02/19" (Q18). */
export function chequeGregorianDate(jalali: string): string {
  const d = parseJalaliText(jalali)
  if (!d) return ''
  const g = fromJalali(d.year, d.month, d.day)
  return `${g.getUTCFullYear()}/${String(g.getUTCMonth() + 1).padStart(2, '0')}/${String(g.getUTCDate()).padStart(2, '0')}`
}

const enOnes = ['', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten', 'eleven', 'twelve', 'thirteen', 'fourteen',
  'fifteen', 'sixteen', 'seventeen', 'eighteen', 'nineteen']
const enTens = ['', '', 'twenty', 'thirty', 'forty', 'fifty', 'sixty', 'seventy', 'eighty', 'ninety']
const enScales = ['', 'thousand', 'million', 'billion', 'trillion']

function enBelow1000(n: number): string {
  const h = Math.floor(n / 100)
  const r = n % 100
  const rest = r < 20 ? enOnes[r]! : `${enTens[Math.floor(r / 10)]}${r % 10 ? `-${enOnes[r % 10]}` : ''}`
  return [h ? `${enOnes[h]} hundred` : '', rest].filter(Boolean).join(' and ')
}

/**
 * The amount of a foreign-currency cheque in English words (Q18): "One thousand two hundred and fifty US dollars and 5/100 only". The
 * currency's name is given by the caller.
 */
export function chequeAmountInEnglish(amount: number, currencyName: string): string {
  const whole = Math.floor(Math.abs(amount))
  const cents = Math.round((Math.abs(amount) - whole) * 100)
  if (!whole && !cents) return ''
  const groups: string[] = []
  for (let i = 0, rest = whole; rest > 0; i++, rest = Math.floor(rest / 1000)) {
    if (rest % 1000) groups.unshift(`${enBelow1000(rest % 1000)}${enScales[i] ? ` ${enScales[i]}` : ''}`)
  }
  const words = groups.length ? groups.join(' ') : 'zero'
  const text = `${words} ${currencyName}${cents ? ` and ${cents}/100` : ''} only`
  return text.charAt(0).toUpperCase() + text.slice(1)
}
