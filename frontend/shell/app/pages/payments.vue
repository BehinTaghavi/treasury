<script setup lang="ts">
const { locale, fiscalYear } = useShell()
const { $apiBase } = useNuxtApp()
</script>

<template>
  <!-- The payments area is a separate micro-frontend (frontend/remotes/payments, owner 29 Nov 2026), loaded at run time: «ثبت انتقال
       (خرج چک)» and the transfers between the company's bank accounts (report no. 7); the other payment screens join it in Phase E. -->
  <RemoteArea module="payments/Payments" :component-props="{ locale, apiBase: $apiBase, fiscalYear }" :key="locale + fiscalYear" />
</template>
