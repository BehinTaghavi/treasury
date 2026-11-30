<script setup lang="ts">
/**
 * Who signs a cheque or note payment sheet: the holders of a permission in its operation («پرداخت چک», «پرداخت سفته») in Basic
 * Information → «دارندگان مجوزها (فرم‌ها)», in the order of their roles. Owner's report no. 8 (21 Nov 2026) removed the signature rule
 * per kind of document (number of signatures, compulsory signatories); the user ticks who signs and nobody is compulsory, as on the
 * note receipt (Q92). The model is the chosen ids.
 */
import { computed, onMounted, reactive, ref, watch } from 'vue'
import type { Locale, TreasuryApi } from '@treasury/ui-kit'

interface OperationHolder { id: string; fullName: string; position: string | null }

const props = withDefaults(defineProps<{ api: TreasuryApi; operation: 'ChequePayment' | 'NotePayment'; title: [string, string]; locale?: Locale }>(), { locale: 'fa' })
const model = defineModel<string[]>({ required: true })
const fa = computed(() => props.locale === 'fa')
const t = (f: string, e: string) => (fa.value ? f : e)
const num = (n: number) => (fa.value ? n.toLocaleString('fa-IR') : String(n))
const holders = ref<OperationHolder[]>([])
const chosen = reactive<Record<string, boolean>>({})
const ids = computed(() => holders.value.filter(s => chosen[s.id]).map(s => s.id))
watch(ids, v => { model.value = v }, { immediate: true })
onMounted(async () => {
  const r = await props.api.get<OperationHolder[]>(`/api/reference/permission-holders/for/${props.operation}`)
  if (r.ok && Array.isArray(r.value)) holders.value = r.value
})
</script>

<template>
  <div class="tr-group">
    <span>{{ t(`امضاکنندگان (دارندگان مجوز «${title[0]}»)`, `Signers (permission holders of ${title[1]})`) }}
      <span v-if="holders.length" class="muted">{{ t(`– ${num(ids.length)} نفر انتخاب شده`, `– ${ids.length} chosen`) }}</span></span>
    <div v-if="holders.length" class="tr-ticks">
      <label v-for="s in holders" :key="s.id"><input v-model="chosen[s.id]" type="checkbox" /> {{ s.fullName }} <span v-if="s.position" class="muted small">({{ s.position }})</span></label>
    </div>
    <span v-else class="muted small">{{ t(`در «${title[0]}» کسی مجوز ندارد (اطلاعات پایه ← دارندگان مجوزها (فرم‌ها))؛ برگ بدون امضاکننده ثبت می‌شود.`,
      `Nobody holds a role in ${title[1]} (Basic Information → Permission holders); the sheet is saved without signers.`) }}</span>
  </div>
</template>

<style scoped src="@treasury/cashflow-ui/forms.css"></style>
