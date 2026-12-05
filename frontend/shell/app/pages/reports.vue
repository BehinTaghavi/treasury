<script setup lang="ts">
const { locale, fiscalYear } = useShell()
const { $apiBase } = useNuxtApp()
</script>

<template>
  <!-- Treasury reports (گزارش‌ها) are a separate micro-frontend (frontend/remotes/reports), loaded at run time. -->
  <RemoteArea module="reports/Reports" :component-props="{ locale, apiBase: $apiBase, fiscalYear }" :key="locale + fiscalYear" />
</template>
