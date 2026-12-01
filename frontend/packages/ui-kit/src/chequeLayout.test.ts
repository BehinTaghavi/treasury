import { describe, expect, it } from 'vitest'
import { fieldsToAdd, moveBox, newBox, resizeBox, type ChequeLayout } from './chequeLayout'

const layout: ChequeLayout = { widthMm: 175, heightMm: 80, fields: [{ field: 'DateDigits', x: 20, y: 9, width: 38, height: 6, fontSize: 12, bold: true, align: 'Center' }] }

// The layout screen of cheque printing (owner's answers to Q12–Q14, 1 Dec 2026): boxes stay inside the cheque, in tenths of a millimetre.
describe('cheque layout', () => {
  it('moves a box by half millimetres and keeps it inside the cheque', () => {
    const b = layout.fields[0]!
    expect(moveBox(b, 0.5, -0.5, layout)).toMatchObject({ x: 20.5, y: 8.5 })
    expect(moveBox(b, 500, 500, layout)).toMatchObject({ x: 137, y: 74 })
    expect(moveBox(b, -50, -50, layout)).toMatchObject({ x: 0, y: 0 })
    expect(moveBox(b, 0.333, 0, layout).x).toBe(20.3)
  })
  it('resizes a box from its lower-left corner, at least 2 mm and inside the cheque', () => {
    const b = layout.fields[0]!
    expect(resizeBox(b, 10, 2, layout)).toMatchObject({ width: 48, height: 8 })
    expect(resizeBox(b, -100, -100, layout)).toMatchObject({ width: 2, height: 2 })
    expect(resizeBox(b, 500, 0, layout).width).toBe(155)
  })
  it('offers each field once and free texts as often as wanted', () => {
    expect(fieldsToAdd(layout)).not.toContain('DateDigits')
    expect(fieldsToAdd(layout)).toContain('FreeText')
    expect(newBox('FreeText').text).toBe('')
    expect(newBox('AmountInWords').width).toBe(90)
  })
})
