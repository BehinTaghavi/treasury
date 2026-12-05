/**
 * The report «چک و سفته‌های دریافتی» (subject S2 of docs/domain/treasury-report-filters.md): the conditions the screen keeps, what it
 * sends to cashflow-svc, the conditions printed with the report (rule 5), and the ready reports of section 6 that use this subject.
 * Which rows meet the conditions is decided by cashflow-svc (ReceivedInstrumentReport); this file only collects and names.
 */
import { chequeActionName, chequeStateName, normaliseJalali, parseAmount, todayJalali, type AmountScale, type AmountUnit, type Locale } from '@treasury/ui-kit'

export type Tri = '' | 'true' | 'false'
export type Layout = 'list' | 'grouped' | 'aging'
export type GroupKey = 'payer' | 'state' | 'bank' | 'kind' | 'dueMonth' | 'receivedMonth'

export interface ReceivedForm {
  years: number[]
  asOf: string
  dateBasis: 'None' | 'Received' | 'Due' | 'Step'
  stepAction: string
  from: string
  to: string
  numberFrom: string
  numberTo: string
  words: string
  payersOnly: string
  payersExcept: string
  bank: string
  city: string
  outOfTown: Tri
  collectionAccountId: string
  currency: string
  minAmount: string
  maxAmount: string
  kinds: string[]
  postDated: Tri
  states: string[]
  dueChoices: string[]
  dueFrom: string
  dueTo: string
  special: string[]
  sayadRegistered: Tri
  sayadId: string
  layout: Layout
  groupBy: GroupKey
  unit: AmountUnit
  scale: AmountScale
}

export interface ReportRow {
  id: string; kind: string; number: string | null; bankName: string | null; branch: string | null; city: string | null; outOfTown: boolean
  sayadId: string | null; amount: number; currency: string; amountInRial: number; receivedOn: string; dueDate: string | null; isPostDated: boolean
  payer: string; payerDetailCode: string | null; purpose: string; destination: string | null; state: string; currentState: string
  lastStepDate: string | null; daysToDue: number | null; aging: string; reachedDueDate: boolean; receiptId: string | null; originFiscalYear: number
}

export interface ReportView {
  reportDate: string
  rows: ReportRow[]
  totals: { currency: string; count: number; amount: number; amountInRial: number }[]
}

export function emptyForm(year: number): ReceivedForm {
  return {
    years: [year], asOf: '', dateBasis: 'None', stepAction: 'DepositForCollection', from: '', to: '', numberFrom: '', numberTo: '', words: '',
    payersOnly: '', payersExcept: '', bank: '', city: '', outOfTown: '', collectionAccountId: '', currency: '', minAmount: '', maxAmount: '',
    kinds: [], postDated: '', states: [], dueChoices: [], dueFrom: '', dueTo: '', special: [], sayadRegistered: '', sayadId: '',
    layout: 'list', groupBy: 'state', unit: 'rial', scale: 1,
  }
}

type Names = Record<string, [string, string]>
const pick = (m: Names, k: string, locale: Locale) => (m[k] ? m[k][locale === 'fa' ? 0 : 1] : k)

export const kindNames: Names = {
  OrdinaryCheque: ['چک', 'Cheque'], BankCheque: ['چک بانکی', 'Bank cheque'], GuaranteeCheque: ['چک تضمینی', 'Guarantee cheque'],
  PromissoryNote: ['سفته', 'Note'], GuaranteeNote: ['سفته تضمینی', 'Guarantee note'], Instalment: ['اقساط', 'Instalment'], Other: ['سایر', 'Other'],
}
/** Received states in the order of panel D «آخرین وضعیت». */
export const receivedStates = ['InCashDesk', 'SayadRegistered', 'DepositedForCollection', 'Cleared', 'ReturnedFromBank', 'Bounced', 'InLegal', 'Replaced',
  'Endorsed', 'ReturnedToIssuer', 'Cancelled']
/** Steps whose date the range may apply to («تاریخ مرحله»). */
export const stepActions = ['RegisterSayad', 'DepositForCollection', 'RecordCleared', 'ReturnFromBank', 'RecordBounced', 'SendToLegal', 'Replace', 'Endorse',
  'ReturnToIssuer', 'Cancel']
export const dueChoiceNames: Names = {
  Overdue: ['سررسید گذشته', 'Overdue'], DueSoon: ['سررسید تا «چند روز جلوتر»', 'Due within the days ahead'],
  NoDueDate: ['بدون سررسید (تضمینی / عندالمطالبه)', 'No due date (guarantee / on demand)'], ReachedDueDate: ['علامت «سررسید چک»', 'Marked «due date reached»'],
}
export const specialNames: Names = {
  OverdueNotCollected: ['سررسید گذشته و وصول‌نشده', 'Overdue, not collected'], OverdueInCashDesk: ['سررسید گذشته و نزد صندوق', 'Overdue, in the cash desk'],
  OverdueAtBank: ['سررسید گذشته و در جریان وصول', 'Overdue, at the bank'], ClearedByDueDate: ['وصول شده تا سررسید', 'Collected by the due date'],
  ClearedAfterDueDate: ['وصول شده پس از سررسید', 'Collected after the due date'], BouncedNotReturned: ['برگشتی و عودت‌نشده', 'Bounced, not returned'],
}
export const groupNames: Record<GroupKey, [string, string]> = {
  state: ['آخرین وضعیت', 'Latest status'], payer: ['طرف حساب', 'Payer'], bank: ['بانک', 'Bank'], kind: ['نوع سند', 'Kind'],
  dueMonth: ['ماه سررسید', 'Month due'], receivedMonth: ['ماه دریافت', 'Month received'],
}
export const kindName = (k: string, locale: Locale) => pick(kindNames, k, locale)

const months: [string, string][] = [['فروردین', 'Farvardin'], ['اردیبهشت', 'Ordibehesht'], ['خرداد', 'Khordad'], ['تیر', 'Tir'], ['مرداد', 'Mordad'],
  ['شهریور', 'Shahrivar'], ['مهر', 'Mehr'], ['آبان', 'Aban'], ['آذر', 'Azar'], ['دی', 'Dey'], ['بهمن', 'Bahman'], ['اسفند', 'Esfand']]
const monthOf = (date: string | null, locale: Locale) =>
  date ? `${months[Number(date.slice(5, 7)) - 1]?.[locale === 'fa' ? 0 : 1] ?? ''} ${date.slice(0, 4)}` : locale === 'fa' ? 'بدون سررسید' : 'No due date'

/** The key a row is grouped by, and the key's title. Month keys sort as dates ("1405/09"). */
export function groupKey(row: ReportRow, by: GroupKey): string {
  switch (by) {
    case 'payer': return `${row.payerDetailCode ?? ''}\u0000${row.payer}`
    case 'state': return row.state
    case 'bank': return row.bankName ?? ''
    case 'kind': return row.kind
    case 'dueMonth': return row.dueDate?.slice(0, 7) ?? '9999'
    case 'receivedMonth': return row.receivedOn.slice(0, 7)
  }
}

export function groupTitle(key: string, by: GroupKey, locale: Locale): string {
  switch (by) {
    case 'payer': { const [code, name] = key.split('\u0000'); return code ? `${name} (${code})` : name ?? '' }
    case 'state': return chequeStateName(key, locale)
    case 'bank': return key || (locale === 'fa' ? 'بدون بانک (سفته)' : 'No bank (notes)')
    case 'kind': return kindName(key, locale)
    case 'dueMonth': return key === '9999' ? monthOf(null, locale) : monthOf(`${key}/01`, locale)
    case 'receivedMonth': return monthOf(`${key}/01`, locale)
  }
}

/** The order of the groups: states as in panel D, months by date, others by title. */
export function groupOrder(keys: string[], by: GroupKey, locale: Locale): string[] {
  if (by === 'state') return receivedStates
  if (by === 'dueMonth' || by === 'receivedMonth') return [...keys].sort()
  return [...keys].sort((a, b) => groupTitle(a, by, locale).localeCompare(groupTitle(b, by, locale), locale === 'fa' ? 'fa' : 'en'))
}

const tri = (v: Tri) => (v === '' ? null : v === 'true')

/** What the screen sends to POST /api/cashflow/reports/received-instruments; a date that cannot be read gives `Report.DateInvalid`. */
export function toRequest(f: ReceivedForm, dueSoonDays: number): { ok: true; body: Record<string, unknown> } | { ok: false; code: string } {
  const dates: Record<string, string | null> = {}
  for (const k of ['asOf', 'from', 'to', 'dueFrom', 'dueTo'] as const) {
    const text = f[k].trim()
    if (!text) { dates[k] = null; continue }
    const d = normaliseJalali(text)
    if (!d) return { ok: false, code: 'Report.DateInvalid' }
    dates[k] = d
  }
  const amount = (text: string) => (text.trim() ? parseAmount(text) : null)
  const min = amount(f.minAmount)
  const max = amount(f.maxAmount)
  if ((f.minAmount.trim() && min === null) || (f.maxAmount.trim() && max === null)) return { ok: false, code: 'Report.AmountInvalid' }
  const text = (s: string) => (s.trim() ? s.trim() : null)
  return {
    ok: true,
    body: {
      fiscalYears: f.years,
      asOf: dates.asOf,
      dateBasis: f.dateBasis,
      from: f.dateBasis === 'None' ? null : dates.from,
      to: f.dateBasis === 'None' ? null : dates.to,
      stepAction: f.dateBasis === 'Step' ? f.stepAction : null,
      kinds: f.kinds,
      postDated: tri(f.postDated),
      states: f.states,
      dueChoices: f.dueChoices,
      dueSoonDays,
      dueFrom: dates.dueFrom,
      dueTo: dates.dueTo,
      payersOnly: text(f.payersOnly),
      payersExcept: text(f.payersExcept),
      bank: text(f.bank),
      city: text(f.city),
      outOfTown: tri(f.outOfTown),
      sayadRegistered: tri(f.sayadRegistered),
      sayadId: text(f.sayadId),
      minAmount: min,
      maxAmount: max,
      currency: text(f.currency),
      numberFrom: text(f.numberFrom),
      numberTo: text(f.numberTo),
      words: text(f.words),
      special: f.special,
      collectionAccountId: f.collectionAccountId || null,
    },
  }
}

/** Rule 5 of the report screen: the conditions printed with the report, one "title: value" per condition that was set. */
export function conditionLines(f: ReceivedForm, dueSoonDays: number, locale: Locale, accountTitle: (id: string) => string = id => id): string[] {
  const t = (fa: string, en: string) => (locale === 'fa' ? fa : en)
  const yes = (v: Tri) => (v === 'true' ? t('بله', 'yes') : t('خیر', 'no'))
  const list = (keys: string[], name: (k: string) => string) => keys.map(name).join(t('، ', ', '))
  const lines: string[] = [`${t('سال مالی', 'Fiscal years')}: ${f.years.join(t('، ', ', '))}`]
  // «وضعیت در تاریخ» is the report date, printed in the report's heading.
  if (f.dateBasis !== 'None' && (f.from.trim() || f.to.trim())) {
    const basis = f.dateBasis === 'Received' ? t('تاریخ دریافت', 'Date received') : f.dateBasis === 'Due' ? t('تاریخ سررسید', 'Due date')
      : `${t('تاریخ مرحلهٔ', 'Date of step')} ${chequeActionName(f.stepAction, locale)}`
    lines.push(`${basis}: ${t('از', 'from')} ${f.from.trim() || '…'} ${t('تا', 'to')} ${f.to.trim() || '…'}`)
  } else if (f.dateBasis === 'Step') lines.push(`${t('مرحلهٔ انجام‌شده', 'Step done')}: ${chequeActionName(f.stepAction, locale)}`)
  if (f.numberFrom.trim() || f.numberTo.trim()) lines.push(`${t('شمارهٔ چک / سفته', 'Number')}: ${f.numberFrom.trim() || '…'} – ${f.numberTo.trim() || '…'}`)
  if (f.words.trim()) lines.push(`${t('شامل یکی از کلمات', 'Any of the words')}: ${f.words.trim()}`)
  if (f.payersOnly.trim()) lines.push(`${t('فقط این تفصیل‌ها', 'Only these payers')}: ${f.payersOnly.trim()}`)
  if (f.payersExcept.trim()) lines.push(`${t('به‌جز این تفصیل‌ها', 'Except these payers')}: ${f.payersExcept.trim()}`)
  if (f.bank.trim()) lines.push(`${t('بانک', 'Bank')}: ${f.bank.trim()}`)
  if (f.city.trim()) lines.push(`${t('شهر', 'City')}: ${f.city.trim()}`)
  if (f.outOfTown) lines.push(`${t('خارج از مرکز', 'Out of town')}: ${yes(f.outOfTown)}`)
  if (f.collectionAccountId) lines.push(`${t('حساب واگذاری', 'Deposited to')}: ${accountTitle(f.collectionAccountId)}`)
  if (f.currency) lines.push(`${t('ارز', 'Currency')}: ${f.currency}`)
  if (f.minAmount.trim() || f.maxAmount.trim()) lines.push(`${t('مبلغ', 'Amount')}: ${f.minAmount.trim() || '…'} – ${f.maxAmount.trim() || '…'}`)
  if (f.kinds.length) lines.push(`${t('نوع سند', 'Kind')}: ${list(f.kinds, k => kindName(k, locale))}`)
  if (f.postDated) lines.push(f.postDated === 'true' ? t('فقط مدت‌دار', 'Post-dated only') : t('فقط روز', 'Current only'))
  if (f.states.length) lines.push(`${t('آخرین وضعیت', 'Latest status')}: ${list(f.states, s => chequeStateName(s, locale))}`)
  if (f.dueChoices.length) {
    lines.push(`${t('سررسید', 'Due')}: ${list(f.dueChoices, c => pick(dueChoiceNames, c, locale))}`
      + (f.dueChoices.includes('DueSoon') ? ` (${t('چند روز جلوتر', 'days ahead')}: ${dueSoonDays})` : ''))
  }
  if (f.dueFrom.trim() || f.dueTo.trim()) lines.push(`${t('سررسید', 'Due')}: ${t('از', 'from')} ${f.dueFrom.trim() || '…'} ${t('تا', 'to')} ${f.dueTo.trim() || '…'}`)
  if (f.special.length) lines.push(`${t('حالت‌های ویژه', 'Special states')}: ${list(f.special, s => pick(specialNames, s, locale))}`)
  if (f.sayadRegistered) lines.push(`${t('ثبت صیادی', 'Sayad registration')}: ${f.sayadRegistered === 'true' ? t('انجام شده', 'done') : t('انجام نشده', 'not done')}`)
  if (f.sayadId.trim()) lines.push(`${t('شناسهٔ صیاد', 'Sayad ID')}: ${f.sayadId.trim()}`)
  return lines
}

/** The first day of the Jalali month of a date, and the last day of the month before it ("1405/09/14" → "1405/08/30"). */
export function endOfLastMonth(date: string): string {
  const y = Number(date.slice(0, 4))
  const m = Number(date.slice(5, 7))
  if (m === 1) return `${y - 1}/12/29`
  return `${y}/${String(m - 1).padStart(2, '0')}/${m - 1 <= 6 ? 31 : 30}`
}

/** «گزارش‌های آماده» (section 6 of the design) that use this subject: each is a set of conditions put on the screen. */
export interface ReadyReport { id: string; title: [string, string]; source: string; apply: (f: ReceivedForm) => void }

const open = ['InCashDesk', 'SayadRegistered', 'DepositedForCollection', 'ReturnedFromBank', 'Bounced', 'InLegal']

export const readyReports: ReadyReport[] = [
  { id: 'receivables', title: ['چک‌ها و اسناد دریافتنی', 'Cheques and notes receivable'], source: '10-8',
    apply: f => { f.states = [...open]; f.layout = 'grouped'; f.groupBy = 'state' } },
  { id: 'due', title: ['گزارش سررسید چک‌ها', 'Cheques by due date'], source: '10-6',
    apply: f => { f.states = open.filter(s => s !== 'Bounced' && s !== 'InLegal'); f.layout = 'grouped'; f.groupBy = 'dueMonth' } },
  { id: 'dueSoon', title: ['سررسید تا «چند روز جلوتر»', 'Due within the days ahead'], source: '10-7',
    apply: f => { f.dueChoices = ['DueSoon'] } },
  { id: 'overdue', title: ['سررسید گذشته و وصول‌نشده', 'Overdue, not collected'], source: 'HepcoRep',
    apply: f => { f.special = ['OverdueNotCollected']; f.layout = 'aging' } },
  { id: 'bounced', title: ['چک‌های برگشتی و اقدام حقوقی', 'Bounced cheques and legal action'], source: '',
    apply: f => { f.states = ['Bounced', 'InLegal']; f.layout = 'grouped'; f.groupBy = 'payer' } },
  { id: 'aging', title: ['سنی چک‌های دریافتنی', 'Aging of receivables'], source: '',
    apply: f => { f.states = [...open]; f.layout = 'aging' } },
  { id: 'audit', title: ['کنترل چک‌ها در تاریخ (حسابرسی)', 'Cheques on a date (audit)'], source: 'D_Check_audit',
    apply: f => { f.asOf = endOfLastMonth(todayJalali()); f.states = ['InCashDesk', 'SayadRegistered', 'DepositedForCollection', 'ReturnedFromBank']; f.layout = 'grouped'; f.groupBy = 'state' } },
  { id: 'guarantee', title: ['اسناد تضمینی (انتظامی)', 'Guarantee cheques and notes'], source: '10-11',
    apply: f => { f.kinds = ['GuaranteeCheque', 'GuaranteeNote']; f.states = [...open]; f.layout = 'grouped'; f.groupBy = 'payer' } },
]
