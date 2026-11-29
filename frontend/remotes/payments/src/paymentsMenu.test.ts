import { describe, expect, it } from 'vitest'
import { menuItems } from '@treasury/ui-kit'
import { paymentsMenu } from './paymentsMenu'

describe('menu of «پرداخت‌ها» (its own micro-frontend since 29 Nov 2026)', () => {
  it('offers «ثبت انتقال (خرج چک)» and the two transfer screens of report no. 7', () => {
    expect(menuItems(paymentsMenu).map(i => i.title[0])).toEqual([
      'ثبت انتقال (خرج چک)', 'پرداخت چک – نقل و انتقال (انتقال دهنده)', 'انتقال الکترونیکی بین بانک‌های شرکت',
    ])
    expect(new Set(menuItems(paymentsMenu).map(i => i.id)).size).toBe(3)
  })
  it('names every group and screen in both languages', () => {
    for (const g of paymentsMenu) {
      expect(g.title?.every(x => x.length > 0)).toBe(true)
      for (const i of g.items) expect(i.title.every(x => x.length > 0)).toBe(true)
    }
  })
})
