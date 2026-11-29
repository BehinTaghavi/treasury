<script setup lang="ts">
/**
 * The authorised signatories of a payment sheet, chosen by the signature rule of its kind of document in Basic Information → «دارندگان
 * امضای مجاز» (owner's answer to QN10: «برگ پرداخت چک», «برگ پرداخت سفته»). The compulsory ones are always on it; the others are ticked
 * until the number the rule needs is reached. The model is the chosen ids; `short` is true while too few are chosen.
 */
import { computed, onMounted, reactive, ref, watch } from 'vue'
import type { Locale, TreasuryApi } from '@treasury/ui-kit'

interface RuleSignatory { id: string; fullName: string; position: string }
interface SignatureRule { required: number; compulsory: RuleSignatory[]; optional: RuleSignatory[] }

const props = withDefaults(defineProps<{ api: TreasuryApi; document: 'ChequePaymentSheet' | 'NotePaymentSheet'; title: [string, string]; locale?: Locale }>(), { locale: 'fa' })
const model = defineModel<string[]>({ required: true })
const short = defineModel<boolean>('short', { default: false })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR') : String(n))
const rule = ref<SignatureRule>({ required: 0, compulsory: [], optional: [] })
const optional = reactive<Record<string, boolean>>({})
const hasRule = computed(() => rule.value.required > 0 || rule.value.compulsory.length + rule.value.optional.length > 0)
const ids = computed(() => [...rule.value.compulsory.map(s => s.id), ...rule.value.optional.filter(s => optional[s.id]).map(s => s.id)])
watch(ids, v => { model.value = v; short.value = v.length < rule.value.required }, { immediate: true })
onMounted(async () => {
  const r = await props.api.get<SignatureRule>(`/api/reference/signature-rules/${props.document}`)
  if (r.ok) rule.value = r.value
})
</script>

<template>
  <div class="tr-group">
    <span>{{ t('امضاکنندگان مجاز', 'Authorised signatories') }}
      <span v-if="hasRule" class="muted">{{ t(`– ${num(rule.required)} امضا لازم است؛ ${num(ids.length)} نفر انتخاب شده`, `– ${rule.required} needed; ${ids.length} chosen`) }}</span></span>
    <div v-if="hasRule" class="tr-ticks">
      <label v-for="s in rule.compulsory" :key="s.id"><input type="checkbox" checked disabled /> {{ s.fullName }} <span class="muted small">({{ s.position }} – {{ t('اجباری', 'compulsory') }})</span></label>
      <label v-for="s in rule.optional" :key="s.id"><input v-model="optional[s.id]" type="checkbox" /> {{ s.fullName }} <span class="muted small">({{ s.position }})</span></label>
    </div>
    <span v-else class="muted small">{{ t(`قاعدهٔ امضای «${title[0]}» در اطلاعات پایه ← «دارندگان امضای مجاز» تعیین نشده است؛ برگ بدون امضاکنندهٔ مجاز ثبت می‌شود.`,
      `No signature rule is set for the ${title[1]} (Basic Information → Authorised signatories); the sheet is saved without authorised signatories.`) }}</span>
  </div>
</template>

<style scoped src="../receipts.css"></style>
