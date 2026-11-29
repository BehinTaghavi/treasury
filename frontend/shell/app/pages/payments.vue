<script setup lang="ts">
const { locale, fiscalYear } = useShell()
const { $apiBase } = useNuxtApp()
</script>

<template>
  <!-- Payments (پرداخت‌ها) come with the receipts micro-frontend (frontend/remotes/receipts, module "Payments"), loaded at run time:
       both are screens of cashflow-svc and share its vouchers and printed sheets. -->
  <RemoteArea module="receipts/Payments" :component-props="{ locale, apiBase: $apiBase, fiscalYear }" :key="locale + fiscalYear" />
</template>
