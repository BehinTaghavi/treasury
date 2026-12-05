// Runs the micro-frontend on its own (pnpm dev) for development; in production the shell loads it.
import { createApp } from 'vue'
import Reports from './Reports.vue'

createApp(Reports, { apiBase: 'http://localhost:5081', locale: 'fa' }).mount('#app')
