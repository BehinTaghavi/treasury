import { describe, expect, it, vi } from 'vitest'
import { addJalaliDays, createApi, formatAmount, formatJalaliDateTime, fromJalali, gregorianText, hasTranslation, isoDayToJalali, jalaliLongText, logoFileProblem, monthLength,
  normaliseJalali, parseAmount, todayInIran, toJalali, translate, weekColumn } from './index'

describe('formatting', () => {
  it('accepts Persian digits and separators in amounts', () => {
    expect(parseAmount('۱۲٬۵۰۰٬۰۰۰')).toBe(12_500_000)
    expect(parseAmount('12,500,000')).toBe(12_500_000)
    expect(parseAmount('12a')).toBeNull()
  })
  it('formats amounts for each language', () => {
    expect(formatAmount(12500000, 'en')).toBe('12,500,000')
    expect(formatAmount(12500000, 'fa')).toBe('۱۲٬۵۰۰٬۰۰۰')
  })
  it('normalises Jalali dates typed in different ways', () => {
    expect(normaliseJalali('۱۴۰۵/۸/۱۸')).toBe('1405/08/18')
    expect(normaliseJalali('14050818')).toBe('1405/08/18')
    expect(normaliseJalali('1405/07/31')).toBeNull()
    expect(normaliseJalali('1405/13/01')).toBeNull()
  })
  // Owner's report of 28 Nov 2026, item 7: "فیلد تاریخ در درخواست وجه ارقام فارسی را نمیپذیرد".
  it('accepts the digits and separators a Persian keyboard gives', () => {
    expect(normaliseJalali('۱۴۰۵/۰۹/۰۸')).toBe('1405/09/08')
    expect(normaliseJalali('١٤٠٥/٠٩/٠٨')).toBe('1405/09/08') // Arabic digits
    expect(normaliseJalali('۱۴۰۵٫۰۹٫۰۸')).toBe('1405/09/08') // Persian decimal sign as separator
    expect(normaliseJalali('۱۴۰۵.۹.۸')).toBe('1405/09/08')
    expect(normaliseJalali('\u200f۱۴۰۵/۰۹/۰۸\u200f')).toBe('1405/09/08') // invisible direction marks
    expect(normaliseJalali('1405 9 8')).toBe('1405/09/08')
    expect(normaliseJalali('۱۴۰۵/۰۹')).toBeNull()
  })
  it('knows the length of Esfand', () => {
    expect(normaliseJalali('1403/12/30')).toBe('1403/12/30') // leap year
    expect(normaliseJalali('1404/12/30')).toBeNull()
  })
  it('shows a moment sent by the server as the Jalali date and the time in Iran', () => {
    // 15 Nov 2026 07:05 UTC is 10:35 in Tehran, 24 Aban 1405 (the moment of «ثبت صیادی شد»).
    expect(formatJalaliDateTime('2026-11-15T07:05:00+00:00', 'en')).toBe('1405/08/24 10:35')
    expect(formatJalaliDateTime('2026-11-15T07:05:00Z', 'fa')).toBe('۱۴۰۵/۰۸/۲۴ ۱۰:۳۵')
    expect(formatJalaliDateTime('2026-11-15T21:00:00Z', 'en')).toBe('1405/08/25 00:30') // after midnight in Iran: the next day
    expect(formatJalaliDateTime('not a date')).toBe('')
  })
})

// Owner's report of 28 Nov 2026, items 5 and 6: the date picker and the date at the top of every screen.
describe('Jalali calendar', () => {
  it('converts both ways, also around Nowruz', () => {
    expect(fromJalali(1405, 9, 8).toISOString().slice(0, 10)).toBe('2026-11-29')
    expect(fromJalali(1404, 1, 1).toISOString().slice(0, 10)).toBe('2025-03-21')
    expect(fromJalali(1403, 12, 30).toISOString().slice(0, 10)).toBe('2025-03-20')
    for (let t = Date.UTC(2020, 0, 1); t < Date.UTC(2032, 0, 1); t += 86_400_000) {
      const j = toJalali(new Date(t))
      expect(fromJalali(j.year, j.month, j.day).getTime()).toBe(t)
    }
  })
  it('gives month lengths and Saturday-first week columns', () => {
    expect([monthLength(1405, 1), monthLength(1405, 7), monthLength(1403, 12), monthLength(1405, 12)]).toEqual([31, 30, 30, 29])
    expect(weekColumn(1405, 9, 8)).toBe(1) // Sunday
    expect(weekColumn(1405, 9, 13)).toBe(6) // Friday
  })
  it('writes today at the top of the screen in both calendars', () => {
    const d = { year: 1405, month: 9, day: 8 }
    expect(jalaliLongText(d)).toBe('یکشنبه ۸ آذر ۱۴۰۵')
    expect(jalaliLongText(d, 'en')).toBe('Sun 8 Azar 1405')
    expect(gregorianText(d, 'en')).toBe('29 November 2026')
    expect(isoDayToJalali('2026-11-21')).toBe('1405/08/30')
    // 29 Nov 2026 21:00 UTC is already 9 Azar in Tehran.
    expect(todayInIran(new Date(Date.UTC(2026, 10, 29, 21, 0)))).toEqual({ year: 1405, month: 9, day: 9 })
  })
  it('adds days across months and years (report no. 2 on the cloud treasury, item 1: due dates of cheques)', () => {
    expect(addJalaliDays('1405/09/08', 1)).toBe('1405/09/09')
    expect(addJalaliDays('1405/06/31', 1)).toBe('1405/07/01')
    expect(addJalaliDays('1405/12/29', 1)).toBe('1406/01/01')
    expect(addJalaliDays('1403/12/29', 1)).toBe('1403/12/30')
    expect(addJalaliDays('1405/09/08', 2)).toBe('1405/09/10')
    expect(addJalaliDays('not a date', 1)).toBeNull()
  })
})

describe('translations', () => {
  it('translates API error codes in both languages', () => {
    expect(translate('ChequeBook.SheetAlreadyUsed', 'fa')).toBe('شماره چک تکراری است.')
    expect(translate('No.Such.Code', 'en')).toBe('An unexpected error occurred.')
    expect(hasTranslation('Instrument.InvalidTransition')).toBe(true)
  })
})

describe('api client', () => {
  it('sends an idempotency key on writes and returns the error code of a problem response', async () => {
    const fetchImpl = vi.fn(async (_url: string, init?: RequestInit) => {
      expect((init!.headers as Record<string, string>)['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
      return new Response(JSON.stringify({ code: 'Instrument.InvalidTransition' }), { status: 422 })
    })
    const api = createApi({ fetchImpl: fetchImpl as unknown as typeof fetch })
    const result = await api.post('/api/x', {})
    expect(result).toEqual({ ok: false, code: 'Instrument.InvalidTransition', status: 422 })
  })
  it('reads a bare number as the value (the تفصیل count, owner report no. 2)', async () => {
    const api = createApi({ fetchImpl: (async () => new Response('250', { status: 200 })) as unknown as typeof fetch })
    expect(await api.get<number>('/x')).toEqual({ ok: true, value: 250, warnings: [] })
  })

  it('reports network failures as a code, not an exception', async () => {
    const api = createApi({ fetchImpl: (async () => { throw new TypeError('offline') }) as unknown as typeof fetch })
    expect(await api.get('/api/x')).toEqual({ ok: false, code: 'Network.Error', status: 0 })
  })

  it('sends an idempotency key on updates too', async () => {
    let seen: RequestInit | undefined
    const fetchImpl = async (_: string, init: RequestInit) => { seen = init; return new Response(JSON.stringify({ value: 'x' }), { status: 201 }) }
    const api = createApi({ fetchImpl: fetchImpl as unknown as typeof fetch })
    const r = await api.put('/api/reference/banks/1', { name: 'ملت', version: 1 })
    expect(r.ok).toBe(true)
    expect(seen?.method).toBe('PUT')
    expect((seen?.headers as Record<string, string>)['Idempotency-Key']).toBeTruthy()
  })

  it('uploads a file as form data with an idempotency key and no JSON content type', async () => {
    let seen: RequestInit | undefined
    const fetchImpl = async (_: string, init: RequestInit) => { seen = init; return new Response(JSON.stringify({ value: { added: 3 } }), { status: 200 }) }
    const api = createApi({ fetchImpl: fetchImpl as unknown as typeof fetch })
    const r = await api.upload<{ added: number }>('/api/reference/ledger/chart/import?preview=true', new Blob(['x']), 'chart.xls')
    expect(r.ok && r.value.added).toBe(3)
    const h = seen?.headers as Record<string, string>
    expect(seen?.body).toBeInstanceOf(FormData)
    expect(h['Idempotency-Key']).toBeTruthy()
    expect(h['Content-Type']).toBeUndefined()
  })
})

describe('company logo', () => {
  // Owner, 16 Nov 2026: the logo scanned by the user is a PNG or JPEG picture; the domain allows at most 1 MB (CompanyProfile).
  it('accepts a PNG or JPEG picture of at most 1 MB', () => {
    expect(logoFileProblem({ size: 20_000, type: 'image/png' })).toBeNull()
    expect(logoFileProblem({ size: 1024 * 1024, type: 'image/jpeg' })).toBeNull()
  })
  it('names the problem of any other file with an error code that has a text', () => {
    expect(logoFileProblem({ size: 20_000, type: 'application/pdf' })).toBe('Company.LogoInvalid')
    expect(logoFileProblem({ size: 0, type: 'image/png' })).toBe('Company.LogoInvalid')
    expect(logoFileProblem({ size: 1024 * 1024 + 1, type: 'image/png' })).toBe('Company.LogoTooLarge')
    expect(hasTranslation('Company.LogoInvalid') && hasTranslation('Company.LogoTooLarge')).toBe(true)
  })
})

import { receiptNumber } from './index'

describe('the receipt number box of the receipts lists (report no. 6, item 9)', () => {
  it('reads Persian digits and spaces, and tells an empty box from text that is no number', () => {
    expect(receiptNumber('۱۲')).toBe(12)
    expect(receiptNumber(' 0012 ')).toBe(12)
    expect(receiptNumber('')).toBeNull()
    expect(receiptNumber('۱۲الف')).toBeNaN()
  })
})

import { cardCheckDigitFits, cardNumberHint, groupSheba, shebaCheckDigitsFit, shebaDigits } from './index'

describe('Sheba and card numbers (report no. 6, items 16 and 17)', () => {
  it('reads the digits of a Sheba typed or pasted with IR, spaces or Persian digits', () => {
    expect(shebaDigits('IR06 2960 0000 0010 0324 2000 01')).toBe('062960000000100324200001')
    expect(shebaDigits(' ir۰۶۲۹۶۰۰۰۰۰۰۰۱۰۰۳۲۴۲۰۰۰۰۱')).toBe('062960000000100324200001')
    expect(shebaDigits('0629-6000')).toBe('06296000')
    expect(shebaDigits('0629600000001003242000019999')).toHaveLength(24)
    expect(shebaDigits(null)).toBe('')
  })
  it('groups the digits as banks print them after IR', () => {
    expect(groupSheba('062960000000100324200001')).toBe('06 2960 0000 0010 0324 2000 01')
    expect(groupSheba('0629')).toBe('06 29')
    expect(groupSheba('')).toBe('')
  })
  it('tells a complete number with wrong check digits from a right one', () => {
    expect(shebaCheckDigitsFit('062960000000100324200001')).toBe(true)
    expect(shebaCheckDigitsFit('062960000000100324200002')).toBe(false)
    expect(shebaCheckDigitsFit('123456789012345678901234')).toBe(false)
    expect(shebaCheckDigitsFit('0629600000001003242')).toBe(false)
    expect(cardCheckDigitFits('6037991234567893')).toBe(true)
    expect(cardCheckDigitFits('6037991234567890')).toBe(false)
    expect(cardCheckDigitFits('603799123456789')).toBe(false)
  })
  it('says under a card box whether the length or the check digit is wrong', () => {
    expect(cardNumberHint('')).toBeNull()
    expect(cardNumberHint('6037-9912', 'en')).toEqual({ bad: true, text: '8 of 16 digits' })
    expect(cardNumberHint('۶۰۳۷-۹۹۱۲-۳۴۵۶-۷۸۹۳')?.bad).toBe(false)
    expect(cardNumberHint('6037991234567890', 'en')?.text).toContain('check digit does not fit')
  })
})
