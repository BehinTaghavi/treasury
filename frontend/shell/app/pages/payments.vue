<script setup lang="ts">
const { locale, fiscalYear } = useShell()
const { $apiBase } = useNuxtApp()
</script>

<template>
  <!-- The payments area is a separate micro-frontend (frontend/remotes/payments, owner 29 Nov 2026), loaded at run time: the requests
       ready for payment and the payment sheets (cheques, cash, notes, transfers, petty cash), «ثبت انتقال (خرج چک)» and the transfers
       between the company's bank accounts (report no. 7). -->
  <RemoteArea module="payments/Payments" :component-props="{ locale, apiBase: $apiBase, fiscalYear }" :key="locale + fiscalYear" />
</template>
