/**
 * What the forms of persons share (Basic Information «ذینفعان / متعهدین / ضامنین» and «درخواست کنندگان وجوه», and their F2 dialogs).
 *
 * Owner, 30 Nov 2026: companies in Iran name their types of تفصیل in their own way, so the list box «نوع حساب تفصیل» offers **every**
 * type of the accounting system's list and the user chooses one; the list box of the person's تفصیل then offers that type. The types
 * usually chosen on a form (read from their names, as far as the names allow) come first.
 */

export interface DetailType { type: string; activeCount: number; role: string | null }
export interface TypeChoice { value: string; label: string; hint?: string }

/** Types usually chosen for a beneficiary, obligor or guarantor: staff, customers, persons and companies, suppliers (19 Nov 2026). */
export const PartyRoles = ['PersonOrCompany', 'Customer', 'Supplier', 'Staff']

/** Types usually chosen for a requester of funds: «معمولا کارکنان و ندرتا اشخاص» (owner, 30 Nov 2026). */
export const RequesterRoles = ['Staff', 'PersonOrCompany']

/** Every type, the usual ones first in the order of <paramref name="usualRoles"/>, then the others as the server lists them (most used first). */
export function typeChoices(types: DetailType[], usualRoles: string[], count: (n: number) => string): TypeChoice[] {
  const rank = (t: DetailType) => {
    const i = t.role === null ? -1 : usualRoles.indexOf(t.role)
    return i < 0 ? usualRoles.length : i
  }
  return types
    .map((t, i) => ({ t, i }))
    .sort((a, b) => rank(a.t) - rank(b.t) || a.i - b.i)
    .map(({ t }) => ({ value: t.type, label: t.type, hint: count(t.activeCount) }))
}

/**
 * F2 on a form with several «… جدید» buttons: the field the cursor is in says which (its wrapper carries `data-f2="…"`); elsewhere on
 * the form, <paramref name="fallback"/>. Null for any other key.
 */
export function f2Target(e: Pick<KeyboardEvent, 'key' | 'target'>, fallback: string | null = null): string | null {
  if (e.key !== 'F2') return null
  const el = e.target as { closest?: (s: string) => { getAttribute(n: string): string | null } | null } | null
  return el?.closest?.('[data-f2]')?.getAttribute('data-f2') ?? fallback
}
