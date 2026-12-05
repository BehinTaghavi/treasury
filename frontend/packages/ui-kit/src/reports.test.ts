import { describe, expect, it } from 'vitest'
import { agingName, agingOrder, amountUnitName, groupRows, loadReportPrefs, saveReportPrefs, scaleAmount, toCsv } from './index'

/** The treasury report screens (docs/domain/treasury-report-filters.md, panel F). */
describe('treasury reports', () => {
  const row = (currency: string, amount: number, amountInRial: number, aging: string) => ({ currency, amount, amountInRial, aging })

  it('groups rows in the order of the aging columns with totals per currency', () => {
    const groups = groupRows([row('IRR', 10, 10, 'Due0To30'), row('USD', 2, 1_200_000, 'Overdue1To30'), row('IRR', 5, 5, 'Due0To30'), row('IRR', 1, 1, 'Odd')],
      r => r.aging, agingOrder)
    expect(groups.map(g => [g.key, g.count, g.amountInRial])).toEqual([['Overdue1To30', 1, 1_200_000], ['Due0To30', 2, 15], ['Odd', 1, 1]])
    expect(groups[1]!.byCurrency).toEqual([{ currency: 'IRR', count: 2, amount: 15, amountInRial: 15 }])
    expect(agingName('Overdue61To90', 'fa')).toBe('گذشته ۶۱ تا ۹۰ روز')
    expect(agingName('NoDueDate', 'en')).toBe('No due date')
  })

  it('remembers the user\'s own numbers and ignores values it cannot use', () => {
    const store = new Map<string, string>()
    const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => void store.set(k, v) }
    expect(loadReportPrefs(storage)).toEqual({ dueSoonReceivable: 7, dueSoonPayable: 3, largeAmount: null })
    saveReportPrefs({ dueSoonReceivable: 10, dueSoonPayable: 5, largeAmount: 500_000_000 }, storage)
    expect(loadReportPrefs(storage)).toEqual({ dueSoonReceivable: 10, dueSoonPayable: 5, largeAmount: 500_000_000 })
    store.set('treasury.reportPrefs', '{"dueSoonReceivable":-4,"dueSoonPayable":2.5,"largeAmount":"x"}')
    expect(loadReportPrefs(storage)).toEqual({ dueSoonReceivable: 7, dueSoonPayable: 3, largeAmount: null })
    store.set('treasury.reportPrefs', 'not json')
    expect(loadReportPrefs(storage).dueSoonReceivable).toBe(7)
  })

  it('shows amounts in Rials or Tomans, in thousands or millions', () => {
    expect(scaleAmount(12_500_000)).toBe(12_500_000)
    expect(scaleAmount(12_500_000, 'toman')).toBe(1_250_000)
    expect(scaleAmount(12_500_000, 'rial', 1_000_000)).toBe(12.5)
    expect(scaleAmount(12_345_678, 'toman', 1000)).toBe(1234.6)
    expect(amountUnitName('toman', 1_000_000, 'fa')).toBe('میلیون تومان')
    expect(amountUnitName('rial', 1, 'en')).toBe('Rial')
  })

  it('writes an Excel file that keeps Persian text, commas and quotes, and does not run formulas', () => {
    const csv = toCsv(['شماره', 'شرح'], [['100', 'فروش، "نقد"'], [-5, '=SUM(A1)'], [null, undefined]], ['گزارش چک‌ها'])
    expect(csv.startsWith('﻿')).toBe(true)
    expect(csv.slice(1).split('\r\n')).toEqual(['گزارش چک‌ها', 'شماره,شرح', '100,"فروش، ""نقد"""', "-5,'=SUM(A1)", ',', ''])
  })
})
