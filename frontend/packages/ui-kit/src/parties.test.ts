import { describe, expect, it } from 'vitest'
import { f2Target, PartyRoles, RequesterRoles, typeChoices, type DetailType } from './index'

const types: DetailType[] = [
  { type: 'بانكها', activeCount: 40, role: null },
  { type: 'مشتريان', activeCount: 30, role: 'Customer' },
  { type: 'اشخاص وشركتها', activeCount: 20, role: 'PersonOrCompany' },
  { type: 'همکاران', activeCount: 15, role: null },
  { type: 'كاركنان دفتر', activeCount: 10, role: 'Staff' },
]

// Owner, 30 Nov 2026: every type is offered, whatever its name; the usual ones come first.
describe('types of تفصیل on the forms of persons', () => {
  it('offers every type, the usual ones of a requester first', () => {
    expect(typeChoices(types, RequesterRoles, String).map(c => c.value)).toEqual(['كاركنان دفتر', 'اشخاص وشركتها', 'بانكها', 'مشتريان', 'همکاران'])
  })
  it('offers every type, the usual ones of a beneficiary first', () => {
    expect(typeChoices(types, PartyRoles, String).map(c => c.value)).toEqual(['اشخاص وشركتها', 'مشتريان', 'كاركنان دفتر', 'بانكها', 'همکاران'])
    expect(typeChoices(types, PartyRoles, String)[0]!.hint).toBe('20')
  })
})

describe('F2', () => {
  const inField = (name: string | null) => ({ closest: () => (name ? { getAttribute: () => name } : null) })
  it('opens the «جدید» of the field the cursor is in, else the form’s own', () => {
    expect(f2Target({ key: 'F2', target: inField('requester') as unknown as EventTarget }, 'beneficiary')).toBe('requester')
    expect(f2Target({ key: 'F2', target: inField(null) as unknown as EventTarget }, 'beneficiary')).toBe('beneficiary')
    expect(f2Target({ key: 'F2', target: inField(null) as unknown as EventTarget })).toBeNull()
    expect(f2Target({ key: 'Enter', target: inField('requester') as unknown as EventTarget }, 'beneficiary')).toBeNull()
  })
})
