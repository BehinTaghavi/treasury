<script setup lang="ts">
/**
 * The balance of the paying bank account or cash desk, shown live on every payment form (owner's answers to QE2 and QE3, 29 Nov 2026:
 * «موجودی بانک یا صندوق طرف پرداخت همواره بصورت یک نوار بصورت آن لاین در فرم پرداخت مربوطه … نمایش داده شود»). It shows the balance now,
 * the balance after this payment (red when it would be negative: the server then refuses the payment), the backup account of a bank
 * account, and whether the opening balance was entered in Basic Information. Read again every 30 seconds and after every save.
 */
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { formatAmount, type Locale, type TreasuryApi } from '@treasury/ui-kit'

interface Balance { kind: string; accountId: string; opening: number; openingDate: string | null; openingSet: boolean; movement: number; balance: number
  backupAccountId: string | null; backupBalance: number | null }

const props = withDefaults(defineProps<{
  api: TreasuryApi; kind: 'BankAccount' | 'CashDesk'; accountId: string; title?: string; amount?: number; currency?: string; locale?: Locale; refreshKey?: number
}>(), { title: '', amount: 0, currency: 'IRR', locale: 'fa', refreshKey: 0 })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
const b = ref<Balance | null>(null)
const failed = ref(false)
const pool = computed(() => (b.value ? b.value.balance + (b.value.backupBalance ?? 0) : 0))
const after = computed(() => pool.value - props.amount)
const unit = computed(() => (props.currency === 'IRR' ? t('ریال', 'Rial') : props.currency))

async function load() {
  if (!props.accountId) { b.value = null; return }
  const r = await props.api.get<Balance>(`/api/cashflow/balances/${props.kind}/${props.accountId}`)
  failed.value = !r.ok
  if (r.ok) b.value = r.value
}
let timer: ReturnType<typeof setInterval> | undefined
onMounted(() => { void load(); timer = setInterval(load, 30_000) })
onBeforeUnmount(() => clearInterval(timer))
watch(() => [props.accountId, props.refreshKey], () => void load())
</script>

<template>
  <div v-if="accountId" :class="['bar', { short: b && after < 0 }]" role="status" aria-live="polite">
    <strong>{{ kind === 'CashDesk' ? t('موجودی صندوق', 'Cash desk balance') : t('موجودی حساب', 'Account balance') }}<template v-if="title"> – {{ title }}</template>:</strong>
    <span v-if="b" class="num">{{ money(b.balance) }} {{ unit }}</span>
    <span v-else-if="failed" class="muted">{{ t('در دسترس نیست', 'not available') }}</span>
    <span v-else class="muted">…</span>
    <template v-if="b && b.backupAccountId">
      <span class="sep" />
      <span>{{ t('حساب پشتیبان:', 'Backup:') }} <span class="num">{{ money(b.backupBalance ?? 0) }}</span></span>
    </template>
    <template v-if="b && amount > 0">
      <span class="sep" />
      <span>{{ t('پس از این پرداخت:', 'After this payment:') }} <strong class="num">{{ money(after) }}</strong></span>
      <span v-if="after < 0" class="warn">{{ t('موجودی کافی نیست؛ پرداخت ثبت نمی‌شود.', 'Not enough balance: the payment will be refused.') }}</span>
    </template>
    <span v-if="b && !b.openingSet" class="warn small">{{ t('موجودی اول دوره در اطلاعات پایه ثبت نشده است؛ موجودی از صفر حساب می‌شود.',
      'No opening balance in Basic Information: the balance starts at zero.') }}</span>
    <span v-else-if="b" class="muted small">{{ t(`موجودی اول دوره ${money(b.opening)} در ${b.openingDate}`, `opening ${money(b.opening)} on ${b.openingDate}`) }}</span>
  </div>
</template>

<style scoped>
.bar { display: flex; flex-wrap: wrap; align-items: center; gap: .35rem .8rem; padding: .55rem .8rem; border-radius: 8px; background: #e8f1fb; border: 1px solid #b6cff0;
  color: #1f2933; font-size: .9rem; }
.bar.short { background: #fdecea; border-color: #f3b4ae; }
.num { font-variant-numeric: tabular-nums; white-space: nowrap; }
.sep { width: 1px; align-self: stretch; background: #b6cff0; }
.warn { color: #b42318; font-weight: 600; }
.muted { color: #52606d; }
.small { font-size: .8rem; }
</style>
