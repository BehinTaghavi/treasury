<script setup lang="ts">
/**
 * The result of a report as it is shown and printed: the company's name, the title, the report date and the conditions it was run with
 * (rule 5 of the report screen), then the rows — a plain list, groups with sub-totals, or aging columns — and the totals per currency
 * (rule 3). Panel F of docs/domain/treasury-report-filters.md.
 */
import { computed } from 'vue'
import { agingName, agingOrder, amountUnitName, chequeStateName, dueMark, formatAmount, groupRows, scaleAmount, type AmountScale, type AmountUnit,
  type Locale } from '@treasury/ui-kit'
import { groupKey, groupNames, groupOrder, groupTitle, kindName, type GroupKey, type Layout, type ReportRow, type ReportView } from './receivedReport'

const props = withDefaults(defineProps<{
  view: ReportView; title: string; conditions: string[]; companyName?: string; locale?: Locale
  layout: Layout; groupBy: GroupKey; unit: AmountUnit; scale: AmountScale
}>(), { companyName: '', locale: 'fa' })

const t = (f: string, e: string) => (props.locale === 'fa' ? f : e)
const fa = computed(() => props.locale === 'fa')
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR', { useGrouping: false }) : String(n))
/** Rial amounts in the chosen unit; foreign amounts as they are. */
const rial = (n: number) => formatAmount(scaleAmount(n, props.unit, props.scale), props.locale)
const foreign = (n: number) => formatAmount(n, props.locale)
const unitName = computed(() => amountUnitName(props.unit, props.scale, props.locale))
const hasForeign = computed(() => props.view.rows.some(r => r.currency !== 'IRR'))

const groups = computed(() => {
  if (props.layout === 'list') return [{ key: '', title: '', rows: props.view.rows, count: props.view.rows.length, amountInRial: 0, byCurrency: [] }]
  if (props.layout === 'aging') {
    return groupRows(props.view.rows, r => r.aging, agingOrder).map(g => ({ ...g, title: agingName(g.key, props.locale) }))
  }
  const keyOf = (r: ReportRow) => groupKey(r, props.groupBy)
  const order = groupOrder([...new Set(props.view.rows.map(keyOf))], props.groupBy, props.locale)
  return groupRows(props.view.rows, keyOf, order).map(g => ({ ...g, title: groupTitle(g.key, props.groupBy, props.locale) }))
})
const layoutName = computed(() =>
  props.layout === 'aging' ? t('سررسیدی / سنی', 'Aging') : props.layout === 'grouped' ? `${t('گروه‌بندی بر اساس', 'Grouped by')} ${groupNames[props.groupBy][fa.value ? 0 : 1]}` : '')
const columns = computed(() => 12 + (hasForeign.value ? 2 : 0))
</script>

<template>
  <section class="rp-result">
    <header class="rp-head">
      <div>
        <b v-if="companyName">{{ companyName }}</b>
        <h2>{{ title }}</h2>
      </div>
      <div class="rp-head-side">
        <div>{{ t('وضعیت در تاریخ', 'Status as of') }}: <span class="num">{{ view.reportDate }}</span></div>
        <div>{{ t('مبالغ به', 'Amounts in') }} {{ unitName }}</div>
        <div v-if="layoutName">{{ layoutName }}</div>
      </div>
    </header>
    <p class="rp-conds"><b>{{ t('شرط‌ها', 'Conditions') }}:</b> {{ conditions.join(t(' · ', ' · ')) }}</p>

    <!-- Aging: the columns at a glance before the rows. -->
    <div v-if="layout === 'aging' && view.rows.length" class="rp-aging">
      <div v-for="g in groups" :key="g.key" :class="['rp-aging-cell', { late: g.key.startsWith('Overdue') }]">
        <span>{{ g.title }}</span>
        <b class="num">{{ rial(g.amountInRial) }}</b>
        <small>{{ num(g.count) }} {{ t('فقره', 'items') }}</small>
      </div>
    </div>

    <p v-if="!view.rows.length" class="muted">{{ t('موردی با این شرط‌ها پیدا نشد.', 'Nothing meets these conditions.') }}</p>
    <div v-else class="tr-scroll">
      <table class="rp-table">
        <thead>
          <tr>
            <th>{{ t('ردیف', '#') }}</th><th>{{ t('نوع', 'Kind') }}</th><th>{{ t('شماره', 'Number') }}</th><th>{{ t('بانک / شعبه', 'Bank / branch') }}</th>
            <th>{{ t('پرداخت کننده', 'Payer') }}</th><th>{{ t('تاریخ دریافت', 'Received') }}</th><th>{{ t('سررسید', 'Due') }}</th>
            <th :title="t('روز مانده تا سررسید؛ منفی یعنی گذشته', 'Days to the due date; negative means overdue')">{{ t('مهلت', 'Days') }}</th>
            <template v-if="hasForeign"><th>{{ t('مبلغ ارزی', 'Amount') }}</th><th>{{ t('ارز', 'Cur.') }}</th></template>
            <th>{{ t('مبلغ', 'Amount') }} ({{ unitName }})</th><th>{{ t('وضعیت', 'Status') }}</th><th>{{ t('بابت', 'Purpose') }}</th><th>{{ t('سال', 'Year') }}</th>
          </tr>
        </thead>
        <tbody v-for="g in groups" :key="g.key">
          <tr v-if="layout !== 'list'" class="rp-grouprow"><td :colspan="columns">{{ g.title }}</td></tr>
          <tr v-for="(r, i) in g.rows" :key="r.id">
            <td class="num">{{ num(i + 1) }}</td>
            <td>{{ kindName(r.kind, locale) }}<span v-if="r.isPostDated" class="muted small"> · {{ t('مدت‌دار', 'post-dated') }}</span></td>
            <td class="num">{{ r.number }}</td>
            <td>{{ r.bankName }}<span v-if="r.branch" class="muted small"> – {{ r.branch }}</span>
              <span v-if="r.outOfTown" class="tr-tag">{{ t('خارج از مرکز', 'out of town') }}</span></td>
            <td>{{ r.payer }} <span class="muted small">{{ r.payerDetailCode }}</span></td>
            <td class="num">{{ r.receivedOn }}</td>
            <td class="num">{{ r.dueDate ?? '—' }}</td>
            <td :class="['num', { late: (r.daysToDue ?? 0) < 0 }]">{{ r.daysToDue === null ? '' : num(r.daysToDue) }}</td>
            <template v-if="hasForeign">
              <td class="num">{{ r.currency === 'IRR' ? '' : foreign(r.amount) }}</td><td>{{ r.currency === 'IRR' ? '' : r.currency }}</td>
            </template>
            <td class="num">{{ rial(r.amountInRial) }}</td>
            <td>{{ chequeStateName(r.state, locale) }}
              <span v-if="r.reachedDueDate" class="tr-tag due">{{ dueMark(locale) }}</span>
              <span v-if="r.state !== r.currentState" class="muted small"> ({{ t('امروز', 'today') }}: {{ chequeStateName(r.currentState, locale) }})</span></td>
            <td>{{ r.purpose }}</td>
            <td class="num">{{ num(r.originFiscalYear) }}</td>
          </tr>
          <tr v-if="layout !== 'list'" class="rp-sub">
            <td :colspan="hasForeign ? 10 : 8">{{ t('جمع', 'Total') }} {{ g.title }} — {{ num(g.count) }} {{ t('فقره', 'items') }}</td>
            <td class="num">{{ rial(g.amountInRial) }}</td><td colspan="3"></td>
          </tr>
        </tbody>
        <tfoot>
          <tr v-for="tot in view.totals" :key="tot.currency" class="rp-total">
            <td colspan="8">{{ t('جمع کل', 'Grand total') }} {{ tot.currency === 'IRR' ? '' : tot.currency }} — {{ num(tot.count) }} {{ t('فقره', 'items') }}</td>
            <template v-if="hasForeign"><td class="num">{{ tot.currency === 'IRR' ? '' : foreign(tot.amount) }}</td><td>{{ tot.currency === 'IRR' ? '' : tot.currency }}</td></template>
            <td class="num">{{ rial(tot.amountInRial) }}</td><td colspan="3"></td>
          </tr>
        </tfoot>
      </table>
    </div>
  </section>
</template>
