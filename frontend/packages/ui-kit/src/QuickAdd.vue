<script setup lang="ts">
/**
 * A dialog over an operation form for defining what Basic Information lacks without leaving the form (owner, 30 Nov 2026: F2 for a new
 * beneficiary, requester, obligor or guarantor, «با همان مکانیزم»). It holds one of the forms of Basic Information (PartyForm,
 * RequesterForm), so the dialog asks exactly what Basic Information asks; what is saved there is in Basic Information too.
 * A click outside closes it, as Esc does inside the form. It is moved to the end of the page (Teleport): the operation form around it
 * must not receive its keys (Ctrl+Enter, F2) or its submit.
 */
defineProps<{ title: string; note?: string }>()
const emit = defineEmits<{ close: [] }>()
</script>

<template>
  <Teleport to="body">
  <div class="tr-overlay" dir="rtl" @click.self="emit('close')">
    <div class="tr-dialog" role="dialog" aria-modal="true" :aria-label="title">
      <h3>{{ title }}</h3>
      <p v-if="note" class="note">{{ note }}</p>
      <slot />
    </div>
  </div>
  </Teleport>
</template>

<style scoped>
.tr-overlay { position: fixed; inset: 0; z-index: 50; background: rgba(15, 23, 42, .45); display: flex; align-items: flex-start; justify-content: center; overflow-y: auto; padding: 1rem; }
.tr-dialog { background: #fff; border-radius: 10px; padding: 1rem; width: min(52rem, 100%); box-sizing: border-box; box-shadow: 0 10px 30px rgba(0, 0, 0, .25); text-align: start; }
h3 { margin: 0 0 .25rem; }
.note { margin: 0; color: #7b8794; font-size: .8rem; }
@media (max-width: 480px) { .tr-overlay { padding: .5rem; } .tr-dialog { padding: .75rem; } }
</style>
