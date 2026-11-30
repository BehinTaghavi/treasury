<script setup lang="ts">
/**
 * The printed payment sheet: shown on the screen, and a copy placed directly under <body> that is the only thing the browser prints (as
 * NoteReceiptPrint). It loads the company's name, national ID and logo from «مشخصات شرکت» (owner's answer to QC1: printed forms carry them).
 */
import { onMounted, ref } from 'vue'
import { COMPANY_LOGO_PATH, COMPANY_PATH, type CompanyProfile, type Locale, type TreasuryApi } from '@treasury/ui-kit'
import PaymentSheetView from './PaymentSheetView.vue'
import type { PaymentSheet } from './payments'

const props = withDefaults(defineProps<{
  api: TreasuryApi; apiBase?: string; sheet: PaymentSheet; locale?: Locale; departmentName?: string; deskName?: string; accountTitle?: (id: string | null) => string
}>(), { apiBase: '', locale: 'fa', departmentName: '', deskName: '', accountTitle: () => '' })
const company = ref<CompanyProfile | null>(null)
onMounted(async () => {
  const r = await props.api.get<CompanyProfile>(COMPANY_PATH)
  if (r.ok) company.value = r.value
})
const sheetProps = () => ({
  sheet: props.sheet, locale: props.locale, departmentName: props.departmentName, deskName: props.deskName, accountTitle: props.accountTitle,
  companyName: company.value?.name ?? '', companyNationalId: company.value?.nationalId ?? '',
  logoUrl: company.value?.hasLogo ? `${props.apiBase}${COMPANY_LOGO_PATH}?v=${company.value.version}` : null,
})
</script>

<template>
  <PaymentSheetView v-bind="sheetProps()" />
  <Teleport to="body">
    <div class="tr-print-root"><PaymentSheetView v-bind="sheetProps()" /></div>
  </Teleport>
</template>

<!-- Not scoped: these rules reach <body> and its children while the browser prints (the same rules as NoteReceiptPrint). -->
<style>
.tr-print-root { display: none; }
@media print {
  html, body { background: #fff !important; }
  body > *:not(.tr-print-root) { display: none !important; }
  .tr-print-root { display: block; }
  .tr-print-root .tr-print-sheet { width: auto; max-width: none; min-height: 0; margin: 0; padding: 0; border: 0; }
  @page { size: A4; margin: 11mm 12mm; }
}
</style>
