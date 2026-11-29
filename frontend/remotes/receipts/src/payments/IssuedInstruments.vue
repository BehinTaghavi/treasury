<script setup lang="ts">
/**
 * The cheques or notes of a payment sheet with their latest state. An issued cheque is ticked «ثبت صیادی شد» once it is recorded in the
 * banks' Sayad system, and only then handed to its beneficiary («تحویل چک به ذینفع», owner 15 Nov 2026; the tick keeps the computer's
 * date and time and the user). Notes are handed over with their sheet.
 */
import { computed, reactive, ref } from 'vue'
import { createApi, formatAmount, formatJalaliDateTime, todayJalali, translate, type Locale } from '@treasury/ui-kit'
import { issuedStateNames, type IssuedLine } from './payments'

const props = withDefaults(defineProps<{ lines: IssuedLine[]; apiBase?: string; locale?: Locale; token?: () => string | undefined; accountTitle?: (id: string | null) => string }>(),
  { apiBase: '', locale: 'fa', token: undefined, accountTitle: () => '' })
const emit = defineEmits<{ changed: [] }>()
const api = createApi({ baseUrl: props.apiBase, token: props.token })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const money = (n: number) => formatAmount(n, props.locale)
const state = (s: string) => (issuedStateNames[s] ? (fa.value ? issuedStateNames[s][0] : issuedStateNames[s][1]) : s)
const busy = ref(false)
const message = ref<{ kind: 'error' | 'ok'; text: string } | null>(null)
const deliver = reactive<Record<string, { date: string; receivedBy: string }>>({})
const form = (l: IssuedLine) => (deliver[l.id] ??= { date: todayJalali(), receivedBy: '' })

async function tick(l: IssuedLine, registered: boolean) {
  busy.value = true
  const r = await api.post<string>(`/api/cashflow/instruments/${l.id}/sayad-registration`, { registered })
  busy.value = false
  message.value = r.ok ? null : { kind: 'error', text: translate(r.code, props.locale) }
  if (r.ok) emit('changed')
}

async function handOver(l: IssuedLine) {
  const f = form(l)
  busy.value = true
  // A current cheque on an account with a backup account is drawn from the backup now (owner's answer to QP4).
  const r = await api.post<string>(`/api/cashflow/payments/cheques/${l.id}/deliver`, { date: f.date, receivedBy: f.receivedBy.trim() || null })
  busy.value = false
  message.value = r.ok ? { kind: 'ok', text: t(`چک ${l.number} به ذینفع تحویل شد.`, `Cheque ${l.number} handed over.`) } : { kind: 'error', text: translate(r.code, props.locale) }
  if (r.ok) emit('changed')
}
</script>

<template>
  <div class="tr-scroll">
    <table class="tr-table">
      <thead>
        <tr>
          <th>{{ t('شماره', 'Number') }}</th><th>{{ t('حساب بانکی', 'Bank account') }}</th><th>{{ t('سررسید', 'Due') }}</th><th>{{ t('مبلغ', 'Amount') }}</th>
          <th>{{ t('وضعیت', 'State') }}</th><th>{{ t('ثبت صیادی شد', 'Recorded in Sayad') }}</th><th>{{ t('تحویل به ذینفع', 'Hand over') }}</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="l in lines" :key="l.id">
          <td class="num">{{ l.number }}</td>
          <td class="small">{{ accountTitle(l.bankAccountId) || '—' }}</td>
          <td class="num">{{ l.dueDate ?? (l.details?.onDemand ? t('عندالمطالبه', 'On demand') : '—') }}</td>
          <td class="num">{{ money(l.amount) }}</td>
          <td><span :class="['tr-tag', l.state === 'Delivered' ? 'current' : 'later']">{{ state(l.state) }}</span></td>
          <td>
            <template v-if="l.sayadRegistrationRequired">
              <label class="tr-check"><input type="checkbox" :checked="!!l.sayadRegisteredAt" :disabled="busy || !l.canChangeSayadRegistration"
                                             @change="tick(l, ($event.target as HTMLInputElement).checked)" />
                <span v-if="l.sayadRegisteredAt" class="muted small">{{ formatJalaliDateTime(l.sayadRegisteredAt, locale) }} – {{ l.sayadRegisteredBy }}</span></label>
            </template>
            <span v-else class="muted small">{{ t('ندارد (سفته)', 'n/a (note)') }}</span>
          </td>
          <td>
            <div v-if="l.allowedActions.includes('Deliver')" class="tr-buttons">
              <input v-model="form(l).date" dir="ltr" style="width: 7.5rem" :aria-label="t('تاریخ تحویل', 'Date handed over')" />
              <input v-model="form(l).receivedBy" style="width: 9rem" :placeholder="t('نام تحویل‌گیرنده', 'Received by')" :aria-label="t('نام تحویل‌گیرنده', 'Received by')" />
              <button type="button" class="tr-secondary" :disabled="busy" @click="handOver(l)">{{ t('تحویل', 'Hand over') }}</button>
            </div>
            <span v-else-if="l.sayadRegistrationRequired && l.state === 'Issued'" class="muted small">{{ t('پس از تیک «ثبت صیادی شد»', 'After the Sayad tick') }}</span>
            <span v-else class="muted small">{{ l.history.find(h => h.action === 'Deliver')?.date ?? '—' }}
              <template v-if="l.history.find(h => h.action === 'Deliver')?.note"> – {{ l.history.find(h => h.action === 'Deliver')?.note }}</template></span>
          </td>
        </tr>
      </tbody>
    </table>
    <p v-if="message" :class="['tr-msg', message.kind]" role="status">{{ message.text }}</p>
  </div>
</template>

<style scoped src="../receipts.css"></style>
