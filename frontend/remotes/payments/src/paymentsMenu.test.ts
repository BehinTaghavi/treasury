import { describe, expect, it } from 'vitest'
import { menuItems } from '@treasury/ui-kit'
import { paymentsMenu } from './paymentsMenu'

describe('menu of «پرداخت‌ها» (its own micro-frontend since 29 Nov 2026)', () => {
  it('offers the payment of requests, the transfers between the company accounts and the petty cash', () => {
    expect(menuItems(paymentsMenu).map(i => i.title[0])).toEqual([
      'درخواست‌های وجه آماده پرداخت', 'پرداخت از طریق چک', 'پرداخت نقدی از صندوق', 'پرداخت سفته', 'نقل و انتقال و کارت به کارت',
      'ثبت انتقال (خرج چک)', 'فهرست برگ‌های پرداخت',
      'پرداخت چک – نقل و انتقال (انتقال دهنده)', 'انتقال الکترونیکی بین بانک‌های شرکت',
      'ثبت پرداخت‌های تنخواه گردان',
    ])
    expect(new Set(menuItems(paymentsMenu).map(i => i.id)).size).toBe(10)
  })
  it('names every group and screen in both languages', () => {
    for (const g of paymentsMenu) {
      expect(g.title?.every(x => x.length > 0)).toBe(true)
      for (const i of g.items) expect(i.title.every(x => x.length > 0)).toBe(true)
    }
  })
})
