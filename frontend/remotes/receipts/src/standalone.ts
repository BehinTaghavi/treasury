// Runs the micro-frontend on its own (pnpm dev) for development; in production the shell loads it. ?payments opens the payments area.
import { createApp } from 'vue'
import Receipts from './Receipts.vue'
import Payments from './payments/Payments.vue'

createApp(new URLSearchParams(location.search).has('payments') ? Payments : Receipts, { apiBase: 'http://localhost:5081', locale: 'fa' }).mount('#app')
