import type { Locale } from './format'

/**
 * Shared by the treasury report screens (docs/domain/treasury-report-filters.md): the aging columns, the user's own numbers
 * («چند روز جلوتر», «مبلغ بیش از …»), grouping with sub-totals, Rial or Toman, and the Excel file.
 */

/** Aging columns in the order they are printed (panel F, the design's default buckets); the keys are cashflow-svc's AgingBucket. */
export const agingOrder = ['OverdueOver90', 'Overdue61To90', 'Overdue31To60', 'Overdue1To30', 'Due0To30', 'Due31To60', 'Due61To90', 'DueOver90', 'NoDueDate'] as const
export type AgingKey = (typeof agingOrder)[number]

const agingNames: Record<AgingKey, [string, string]> = {
  OverdueOver90: ['گذشته بیش از ۹۰ روز', 'Overdue over 90 days'],
  Overdue61To90: ['گذشته ۶۱ تا ۹۰ روز', 'Overdue 61–90 days'],
  Overdue31To60: ['گذشته ۳۱ تا ۶۰ روز', 'Overdue 31–60 days'],
  Overdue1To30: ['گذشته ۱ تا ۳۰ روز', 'Overdue 1–30 days'],
  Due0To30: ['تا ۳۰ روز آینده', 'Due in 0–30 days'],
  Due31To60: ['۳۱ تا ۶۰ روز آینده', 'Due in 31–60 days'],
  Due61To90: ['۶۱ تا ۹۰ روز آینده', 'Due in 61–90 days'],
  DueOver90: ['بیش از ۹۰ روز آینده', 'Due in over 90 days'],
  NoDueDate: ['بدون سررسید', 'No due date'],
}

export const agingName = (key: string, locale: Locale) => (key in agingNames ? agingNames[key as AgingKey][locale === 'fa' ? 0 : 1] : key)

/**
 * The user's own numbers (owner, QR12 and QR13): «چند روز جلوتر» for receivables and for payables, and «مبلغ بیش از …» (Rials) of
 * sensitive items. Each user's last choice is remembered; until the Keycloak login exists the browser keeps it.
 */
export interface ReportPrefs { dueSoonReceivable: number; dueSoonPayable: number; largeAmount: number | null }

export const defaultReportPrefs: ReportPrefs = { dueSoonReceivable: 7, dueSoonPayable: 3, largeAmount: null }
const prefsKey = 'treasury.reportPrefs'

function wholeNumber(value: unknown, min: number, max: number): number | null {
  return typeof value === 'number' && Number.isInteger(value) && value >= min && value <= max ? value : null
}

export function loadReportPrefs(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): ReportPrefs {
  try {
    const saved = JSON.parse(storage?.getItem(prefsKey) ?? '{}') as Partial<Record<keyof ReportPrefs, unknown>>
    return {
      dueSoonReceivable: wholeNumber(saved.dueSoonReceivable, 0, 366) ?? defaultReportPrefs.dueSoonReceivable,
      dueSoonPayable: wholeNumber(saved.dueSoonPayable, 0, 366) ?? defaultReportPrefs.dueSoonPayable,
      largeAmount: typeof saved.largeAmount === 'number' && saved.largeAmount > 0 ? saved.largeAmount : null,
    }
  } catch {
    return { ...defaultReportPrefs }
  }
}

export function saveReportPrefs(prefs: ReportPrefs, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): void {
  try {
    storage?.setItem(prefsKey, JSON.stringify(prefs))
  } catch { /* private mode or full: the numbers are simply not remembered */ }
}

/** «ریال یا تومان» (owner, QR9) and «هزار · میلیون» (the old reports' ÷1000 and millions). */
export type AmountUnit = 'rial' | 'toman'
export type AmountScale = 1 | 1000 | 1_000_000

export function scaleAmount(rials: number, unit: AmountUnit = 'rial', scale: AmountScale = 1): number {
  const value = rials / (unit === 'toman' ? 10 : 1) / scale
  return scale === 1 ? value : Math.round(value * 10) / 10
}

export function amountUnitName(unit: AmountUnit, scale: AmountScale, locale: Locale): string {
  const u = unit === 'toman' ? (locale === 'fa' ? 'تومان' : 'Toman') : locale === 'fa' ? 'ریال' : 'Rial'
  if (scale === 1) return u
  const s = scale === 1000 ? (locale === 'fa' ? 'هزار' : 'thousand') : locale === 'fa' ? 'میلیون' : 'million'
  return locale === 'fa' ? `${s} ${u}` : `${u} (${s})`
}

/** Count and amount of one currency inside a group. */
export interface CurrencySum { currency: string; count: number; amount: number; amountInRial: number }

export interface RowGroup<T> { key: string; rows: T[]; count: number; amountInRial: number; byCurrency: CurrencySum[] }

/**
 * Rows grouped by a key, groups in the order given by `order` (keys not in it come after, in the order met) — e.g. the aging columns.
 * Totals per currency (rule 3 of the report screen) and the Rial equivalent of the group.
 */
export function groupRows<T extends { currency: string; amount: number; amountInRial: number }>(rows: readonly T[], key: (row: T) => string,
  order: readonly string[] = []): RowGroup<T>[] {
  const groups = new Map<string, RowGroup<T>>()
  for (const row of rows) {
    const k = key(row)
    let g = groups.get(k)
    if (!g) groups.set(k, g = { key: k, rows: [], count: 0, amountInRial: 0, byCurrency: [] })
    g.rows.push(row)
    g.count++
    g.amountInRial += row.amountInRial
    let c = g.byCurrency.find(x => x.currency === row.currency)
    if (!c) g.byCurrency.push(c = { currency: row.currency, count: 0, amount: 0, amountInRial: 0 })
    c.count++
    c.amount += row.amount
    c.amountInRial += row.amountInRial
  }
  const rank = (k: string) => (order.includes(k) ? order.indexOf(k) : order.length)
  return [...groups.values()].sort((a, b) => rank(a.key) - rank(b.key))
}

/**
 * The Excel file of a report (owner, QR7: for every user): CSV in UTF-8 with a byte-order mark, so Excel opens Persian text
 * correctly. The first lines are the report's title and conditions (rule 5: a printed report can be produced again).
 */
export function toCsv(head: readonly string[], rows: readonly (readonly (string | number | null | undefined)[])[], preamble: readonly string[] = []): string {
  const cell = (v: string | number | null | undefined) => {
    if (v === null || v === undefined) return ''
    // A text that starts like a formula is kept as text (CSV injection); numbers, negative ones included, stay numbers.
    const s = typeof v !== 'number' && /^[=+\-@\t\r]/.test(v) ? `'${v}` : String(v)
    return /[",\r\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s
  }
  const lines = [...preamble.filter(p => p.trim()).map(p => cell(p)), head.map(cell).join(','), ...rows.map(r => r.map(cell).join(','))]
  return `﻿${lines.join('\r\n')}\r\n`
}
