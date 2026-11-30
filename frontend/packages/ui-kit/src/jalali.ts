/**
 * Jalali (Shamsi) calendar arithmetic for the date picker and the date at the top of every screen (owner's report of 28 Nov 2026,
 * items 5 and 6). It uses the browser's own Persian calendar (Intl, as `todayJalali` does), so no calendar library is needed and
 * the result agrees with the server's .NET PersianCalendar.
 */
import type { Locale } from './format'

export interface JalaliDate { year: number; month: number; day: number }

const DAY = 86_400_000
const partsOf = new Intl.DateTimeFormat('en-US-u-ca-persian', { timeZone: 'UTC', year: 'numeric', month: 'numeric', day: 'numeric' })

export const jalaliMonthNames: readonly (readonly [string, string])[] = [
  ['فروردین', 'Farvardin'], ['اردیبهشت', 'Ordibehesht'], ['خرداد', 'Khordad'], ['تیر', 'Tir'], ['مرداد', 'Mordad'], ['شهریور', 'Shahrivar'],
  ['مهر', 'Mehr'], ['آبان', 'Aban'], ['آذر', 'Azar'], ['دی', 'Dey'], ['بهمن', 'Bahman'], ['اسفند', 'Esfand'],
]
/** Saturday first, as on an Iranian calendar; Friday (the weekend) last. */
export const weekDayNames: readonly (readonly [string, string, string])[] = [
  ['ش', 'شنبه', 'Sat'], ['ی', 'یکشنبه', 'Sun'], ['د', 'دوشنبه', 'Mon'], ['س', 'سه‌شنبه', 'Tue'], ['چ', 'چهارشنبه', 'Wed'], ['پ', 'پنجشنبه', 'Thu'], ['ج', 'جمعه', 'Fri'],
]

/** A moment (read as a UTC calendar day) in the Jalali calendar. */
export function toJalali(utcDay: Date): JalaliDate {
  const p = partsOf.formatToParts(utcDay)
  const get = (t: string) => Number((p.find(x => x.type === t)?.value ?? '').replace(/\D/g, ''))
  return { year: get('year'), month: get('month'), day: get('day') }
}

const dayOfYear = (month: number, day: number) => (month <= 6 ? (month - 1) * 31 : 186 + (month - 7) * 30) + day - 1

/** The Gregorian day (midnight UTC) of a Jalali date; the date is assumed valid. */
export function fromJalali(year: number, month: number, day: number): Date {
  let t = Date.UTC(year + 621, 2, 20) + dayOfYear(month, day) * DAY
  for (let i = 0; i < 6; i++) {
    const j = toJalali(new Date(t))
    if (j.year === year && j.month === month && j.day === day) break
    // Years have 365 or 366 days: an estimate that lands on Esfand 30 for 1 Farvardin is one day off.
    const diff = (year - j.year) * 365 + dayOfYear(month, day) - dayOfYear(j.month, j.day)
    t += (diff || Math.sign(year - j.year)) * DAY
  }
  return new Date(t)
}

/** 31 days in the first six months, 30 in the next five, Esfand 30 in a leap year and 29 otherwise. */
export function monthLength(year: number, month: number): number {
  if (month <= 6) return 31
  if (month <= 11) return 30
  return toJalali(new Date(fromJalali(year, 12, 29).getTime() + DAY)).month === 12 ? 30 : 29
}

/** Column of a day in a calendar that starts on Saturday: 0 = Saturday … 6 = Friday. */
export function weekColumn(year: number, month: number, day: number): number {
  return (fromJalali(year, month, day).getUTCDay() + 1) % 7
}

/** "1405/09/08" → its parts; null when the text is not in that form. */
export function parseJalaliText(text: string): JalaliDate | null {
  const m = /^(\d{4})\/(\d{2})\/(\d{2})$/.exec(text)
  return m ? { year: Number(m[1]), month: Number(m[2]), day: Number(m[3]) } : null
}

export const jalaliText = (d: JalaliDate) => `${d.year}/${String(d.month).padStart(2, '0')}/${String(d.day).padStart(2, '0')}`

/** Today in Iran (UTC+03:30), as the server's IranClock reads it. */
export function todayInIran(now: Date = new Date()): JalaliDate {
  return toJalali(new Date(now.getTime() + 3.5 * 3_600_000))
}

/** "1405/12/29" plus `days` → "1406/01/01"; null when the text is not a date in that form. */
export function addJalaliDays(text: string, days: number): string | null {
  const d = parseJalaliText(text)
  return d ? jalaliText(toJalali(new Date(fromJalali(d.year, d.month, d.day).getTime() + days * DAY))) : null
}

const faDigits = (n: number) => n.toLocaleString('fa-IR', { useGrouping: false })

/** "شنبه ۸ آذر ۱۴۰۵" (fa) or "Saturday 8 Azar 1405" (en): the date at the top of every screen (item 5). */
export function jalaliLongText(d: JalaliDate, locale: Locale = 'fa'): string {
  const w = weekDayNames[weekColumn(d.year, d.month, d.day)]!
  const m = jalaliMonthNames[d.month - 1]!
  return locale === 'fa' ? `${w[1]} ${faDigits(d.day)} ${m[0]} ${faDigits(d.year)}` : `${w[2]} ${d.day} ${m[1]} ${d.year}`
}

/** The same day in the Gregorian calendar, "29 November 2026" (item 5: "تاریخ میلادی هم میتواند در گوشه دیگر فرم قرار گیرد"). */
export function gregorianText(d: JalaliDate, locale: Locale = 'fa'): string {
  const g = fromJalali(d.year, d.month, d.day)
  return new Intl.DateTimeFormat(locale === 'fa' ? 'fa-IR-u-ca-gregory' : 'en-GB', { timeZone: 'UTC', day: 'numeric', month: 'long', year: 'numeric' }).format(g)
}

/** A Gregorian calendar day "2026-11-21" (e.g. the version stamp) as Jalali text "1405/08/30"; the text itself when it is not such a day. */
export function isoDayToJalali(iso: string): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso)
  return m ? jalaliText(toJalali(new Date(Date.UTC(Number(m[1]), Number(m[2]) - 1, Number(m[3]))))) : iso
}
