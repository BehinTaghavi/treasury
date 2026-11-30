// Runs the micro-frontend on its own (pnpm dev) for development; in production the shell loads it.
import { createApp } from 'vue'
import Payments from './Payments.vue'

createApp(Payments, { apiBase: 'http://localhost:5081', locale: 'fa' }).mount('#app')
