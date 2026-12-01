<script setup lang="ts">
/**
 * Two optional parts at the bottom of a payment form (owner's answers to QE7 and QE8, 29 Nov 2026):
 * - «ثبت پرداختهای جمعی»: what the beneficiary passes on to each main beneficiary; the rows add up to what the sheet debits, and each
 *   debits its purpose group with its main beneficiary. The tick «پرداخت جمعی دارد» is the sheet's own: it starts as the request says
 *   and can be changed on each payment, and the main beneficiaries are chosen from the beneficiaries of Basic Information (owner's
 *   report no. 2 on the cloud treasury, items 10 and 11).
 * - «کسورات و اضافات»: extra voucher lines (e.g. 9 % VAT debited, 3 % withholding tax credited); the purpose group's debit takes the rest.
 * The parent sends both with the sheet; the voucher under the form shows the result.
 * Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 10: «برای تعریف ذینفعان جدید به کلید فانکشن کی اف۲ نیاز است» — F2 in a
 * main-beneficiary box (or its button) opens the beneficiary form of Basic Information; the new beneficiary is chosen in that row.
 */
import VoiceInput from '@treasury/ui-kit/VoiceInput.vue'
import { computed, ref, watch, watchEffect } from 'vue'
import { formatAmount, parseAmount, type Locale } from '@treasury/ui-kit'
import QuickAdd from '@treasury/ui-kit/QuickAdd.vue'
import PartyForm from '@treasury/ui-kit/PartyForm.vue'
import AmountInput from '@treasury/ui-kit/AmountInput.vue'
import SearchSelect, { type Choice } from '@treasury/ui-kit/SearchSelect.vue'
import type { LedgerAccount, Party, PurposeGroup } from '@treasury/cashflow-ui/lookups'

export interface CollectiveRow { key: number; detailCode: string; groupId: string; purpose: string; amount: string; ref1: string; ref2: string }
export interface AdjustmentRow { key: number; isDebit: boolean; accountCode: string; detailCode: string; amount: string; description: string }

const props = withDefaults(defineProps<{
  locale?: Locale; total: number; groups: PurposeGroup[]; ledger: LedgerAccount[]; beneficiaries: Party[]
  apiBase?: string; token?: () => string | undefined
}>(), { locale: 'fa', apiBase: '', token: undefined })
/** A beneficiary was defined with F2: the parent reloads the beneficiaries of Basic Information. */
const emit = defineEmits<{ added: [] }>()
const collective = defineModel<CollectiveRow[]>('collective', { required: true })
/** «پرداخت جمعی دارد» on this sheet; the parent starts it from the request's tick. */
const hasCollective = defineModel<boolean>('hasCollective', { required: true })
const adjustments = defineModel<AdjustmentRow[]>('adjustments', { required: true })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
let nextKey = 1
const amount = (s: string) => parseAmount(s) ?? 0
/** What the purpose group (or the collective rows) is debited: the payment less the debit adjustments plus the credit ones. */
const mainDebit = computed(() => props.total - adjustments.value.filter(a => a.isDebit).reduce((s, a) => s + amount(a.amount), 0)
  + adjustments.value.filter(a => !a.isDebit).reduce((s, a) => s + amount(a.amount), 0))
const collectiveTotal = computed(() => collective.value.reduce((s, c) => s + amount(c.amount), 0))
const groupChoices = computed<Choice[]>(() => props.groups.filter(g => g.direction === 'Payment' && g.isActive).map(g => ({ value: g.id, label: g.name, hint: g.ledgerAccountCode ?? '' })))
const accountChoices = computed<Choice[]>(() => props.ledger.map(a => ({ value: a.code, label: a.name, hint: a.code })))
/** The active beneficiaries of Basic Information, and one already chosen even if it was switched off since. */
const detailChoices = (c: CollectiveRow): Choice[] => props.beneficiaries.filter(b => b.isActive || b.detailCode === c.detailCode)
  .map(b => ({ value: b.detailCode, label: b.legalName, hint: b.detailCode, muted: !b.isActive }))
function toggle(on: boolean) {
  hasCollective.value = on
  if (on && !collective.value.length) addCollective()
  if (!on) collective.value = []
}
const open = ref(false)
function addCollective() {
  collective.value.push({ key: nextKey++, detailCode: '', groupId: collective.value[0]?.groupId ?? '', purpose: '', amount: String(Math.max(mainDebit.value - collectiveTotal.value, 0) || ''), ref1: '', ref2: '' })
}
// With the tick on, the table has at least one row to fill in (also when the request proposes it).
watchEffect(() => { if (hasCollective.value && collective.value.length === 0) addCollective() })
/** F2 (report no. 3, item 10): the row whose main beneficiary is being defined, and the new entry until the parent's list has it. */
const adding = ref<CollectiveRow | null>(null)
let pending: { row: CollectiveRow; id: string } | null = null
function onF2(e: KeyboardEvent, c: CollectiveRow) {
  if (e.key !== 'F2') return
  e.preventDefault()
  e.stopPropagation()
  adding.value = c
}
function added(id: string) {
  if (adding.value) pending = { row: adding.value, id }
  adding.value = null
  emit('added')
}
watch(() => props.beneficiaries, list => {
  const b = pending && list.find(x => x.id === pending!.id)
  if (b && pending) { pending.row.detailCode = b.detailCode; pending = null }
})
function addAdjustment() { open.value = true; adjustments.value.push({ key: nextKey++, isDebit: false, accountCode: '', detailCode: '', amount: '', description: '' }) }
</script>

<template>
  <fieldset class="tr-block">
    <legend>{{ t('ثبت پرداخت‌های جمعی (ذینفعان اصلی)', 'Collective payments (main beneficiaries)') }}</legend>
    <label class="tr-check"><input type="checkbox" :checked="hasCollective" @change="toggle(($event.target as HTMLInputElement).checked)" />
      {{ t('پرداخت جمعی دارد (ذینفعان اصلی دارد)', 'Paid on to main beneficiaries') }}</label>
    <p v-if="hasCollective" class="muted small" style="margin: .25rem 0 .4rem">{{ t('آنچه ذینفع به هر ذینفع اصلی پرداخت می‌کند را وارد کنید؛ ذینفعان اصلی از «ذینفعان» اطلاعات پایه انتخاب می‌شوند. جمع ردیف‌ها باید برابر مبلغ بدهکار سند باشد.',
      'Enter what the beneficiary pays each main beneficiary, chosen from the beneficiaries of Basic Information. The rows must add up to what the voucher debits.') }}</p>
    <div v-if="hasCollective" class="tr-scroll">
      <table class="tr-table">
        <thead><tr><th>{{ t('ذینفع اصلی (تفصیل)', 'Main beneficiary') }}</th><th>{{ t('گروه بابت', 'Purpose group') }}</th><th>{{ t('بابت', 'Purpose') }}</th>
          <th>{{ t('مبلغ (ریال)', 'Amount') }}</th><th>{{ t('عطف ۱', 'Ref. 1') }}</th><th>{{ t('عطف ۲', 'Ref. 2') }}</th><th /></tr></thead>
        <tbody>
          <tr v-for="(c, i) in collective" :key="c.key">
            <td style="min-width: 15rem" class="req" @keydown="onF2($event, c)">
              <span class="tr-f2">
                <SearchSelect v-model="c.detailCode" :options="detailChoices(c)" required :aria-label="t(`ذینفع اصلی ردیف ${i + 1}`, `Main beneficiary ${i + 1}`)"
                              :none-text="t('ذینفعی پیدا نشد؛ با کلید F2 تعریف کنید', 'Not found; define it with F2')" />
                <button type="button" class="tr-link" :title="t('تعریف ذینفع جدید (F2)', 'New beneficiary (F2)')" @click="adding = c">{{ t('جدید (F2)', 'New (F2)') }}</button>
              </span>
            </td>
            <td style="min-width: 11rem" class="req"><SearchSelect v-model="c.groupId" :options="groupChoices" required :aria-label="t(`گروه بابت ردیف ${i + 1}`, `Purpose group ${i + 1}`)" /></td>
            <td class="req" style="min-width: 12rem"><VoiceInput v-model="c.purpose" maxlength="300" :locale="locale" :aria-label="t(`بابت پرداخت جمعی ${i + 1}`, `Purpose ${i + 1}`)" /></td>
            <td class="req" style="min-width: 9rem"><AmountInput v-model="c.amount" :decimals="0" :aria-label="t(`مبلغ پرداخت جمعی ${i + 1}`, `Amount ${i + 1}`)" /></td>
            <td><input v-model="c.ref1" :aria-label="t('عطف ۱', 'Ref. 1')" /></td>
            <td><input v-model="c.ref2" :aria-label="t('عطف ۲', 'Ref. 2')" /></td>
            <td><button type="button" class="tr-link danger" @click="collective.splice(i, 1)">{{ t('حذف', 'Remove') }}</button></td>
          </tr>
        </tbody>
      </table>
    </div>
    <div v-if="hasCollective" class="tr-buttons" style="margin-top: .5rem">
      <button type="button" class="tr-secondary" @click="addCollective">{{ t('+ ذینفع اصلی', '+ Main beneficiary') }}</button>
      <span :class="['small', collectiveTotal === mainDebit ? 'muted' : 'tr-red']">{{ t(`جمع: ${money(collectiveTotal)} از ${money(mainDebit)} ریال`, `Total ${money(collectiveTotal)} of ${money(mainDebit)}`) }}</span>
    </div>
  </fieldset>

  <QuickAdd v-if="adding" :title="t('تعریف ذینفع جدید', 'New beneficiary')"
            :note="t('همان فرم اطلاعات پایه ← «ذینفعان»؛ ذینفع در آنجا هم ثبت می‌شود و در این ردیف انتخاب می‌شود.', 'The form of Basic Information → Beneficiaries; the beneficiary is saved there too and chosen in this row.')"
            @close="adding = null">
    <PartyForm :api-base="apiBase" :locale="locale" :token="token" :groups="{ isBeneficiary: true }" @saved="added" @cancel="adding = null" />
  </QuickAdd>

  <fieldset class="tr-block">
    <legend>{{ t('کسورات و اضافات سند', 'Deductions and additions on the voucher') }}</legend>
    <p v-if="!adjustments.length" class="muted small" style="margin: 0">{{ t('مثلاً ۹٪ ارزش افزوده (بدهکار) یا ۳٪ مالیات تکلیفی و ۵٪ حسن انجام کار (بستانکار). بدهکار گروه بابت باقیمانده را می‌گیرد تا سند تراز بماند.',
      'E.g. 9 % VAT (debit) or 3 % withholding tax (credit). The purpose group is debited with the rest, so the voucher balances.') }}</p>
    <div v-if="adjustments.length" class="tr-scroll">
      <table class="tr-table">
        <thead><tr><th>{{ t('بدهکار / بستانکار', 'Side') }}</th><th>{{ t('حساب معین', 'Account') }}</th><th>{{ t('تفصیل', 'Detail') }}</th><th>{{ t('مبلغ (ریال)', 'Amount') }}</th>
          <th>{{ t('شرح', 'Description') }}</th><th /></tr></thead>
        <tbody>
          <tr v-for="(a, i) in adjustments" :key="a.key">
            <td><select v-model="a.isDebit" :aria-label="t(`طرف ردیف ${i + 1}`, `Side ${i + 1}`)"><option :value="true">{{ t('بدهکار (اضافه)', 'Debit') }}</option><option :value="false">{{ t('بستانکار (کسر)', 'Credit') }}</option></select></td>
            <td style="min-width: 13rem" class="req"><SearchSelect v-model="a.accountCode" :options="accountChoices" required :aria-label="t(`حساب ردیف ${i + 1}`, `Account ${i + 1}`)" /></td>
            <td><input v-model="a.detailCode" dir="ltr" style="min-width: 6rem" :aria-label="t(`تفصیل ردیف ${i + 1}`, `Detail ${i + 1}`)" /></td>
            <td class="req" style="min-width: 9rem"><AmountInput v-model="a.amount" :decimals="0" :aria-label="t(`مبلغ ردیف ${i + 1}`, `Amount ${i + 1}`)" /></td>
            <td class="req" style="min-width: 12rem"><VoiceInput v-model="a.description" maxlength="300" :locale="locale" :aria-label="t(`شرح ردیف ${i + 1}`, `Description ${i + 1}`)" /></td>
            <td><button type="button" class="tr-link danger" @click="adjustments.splice(i, 1)">{{ t('حذف', 'Remove') }}</button></td>
          </tr>
        </tbody>
      </table>
    </div>
    <div class="tr-buttons" style="margin-top: .5rem">
      <button type="button" class="tr-secondary" @click="addAdjustment">{{ t('+ کسر یا اضافه', '+ Deduction or addition') }}</button>
      <span v-if="adjustments.length" class="small muted">{{ t(`بدهکار گروه بابت: ${money(mainDebit)} ریال`, `Purpose group debit: ${money(mainDebit)}`) }}</span>
    </div>
  </fieldset>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
<style scoped>
.tr-f2 { display: flex; gap: .25rem; align-items: center; }
.tr-f2 > :first-child { flex: 1 1 auto; min-width: 0; }
.tr-red { color: #b42318; font-weight: 600; }
</style>
