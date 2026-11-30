import { federation } from '@module-federation/vite'
import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vite'

// Micro-frontend "payments" («پرداخت‌ها», owner, 29 Nov 2026: the payment forms in a micro-frontend of their own): the transfer of a
// received cheque to pay an approved request («ثبت انتقال (خرج چک)») and the transfers between the company's own bank accounts.
// Exposed to the shell through Module Federation 2.0. It talks to cashflow-svc and requests-svc, like «دریافت‌ها»; the screens both
// areas share are in @treasury/cashflow-ui.
export default defineConfig({
  base: process.env.REMOTE_BASE_URL ?? 'http://localhost:5177/',
  plugins: [
    vue(),
    federation({
      name: 'payments',
      filename: 'remoteEntry.js',
      manifest: true,
      // No generated type declarations, as in the other remotes (plain tsc cannot read .vue files).
      dts: false,
      exposes: {
        './Payments': './src/Payments.vue',
      },
      shared: {
        vue: { singleton: true, requiredVersion: '^3.5.0' },
      },
    }),
  ],
  server: { cors: true, origin: 'http://localhost:5177' },
  build: { target: 'es2022' },
})
