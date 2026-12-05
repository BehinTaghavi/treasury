import { federation } from '@module-federation/vite'
import vue from '@vitejs/plugin-vue'
import { defineConfig } from 'vite'

// Micro-frontend "reports": the treasury reports (گزارش‌ها, docs/domain/treasury-report-filters.md). Exposed to the shell through Module Federation 2.0.
export default defineConfig({
  base: process.env.REMOTE_BASE_URL ?? 'http://localhost:5177/',
  plugins: [
    vue(),
    federation({
      name: 'reports',
      filename: 'remoteEntry.js',
      manifest: true,
      // No generated type declarations: plain tsc cannot read .vue files (error TYPE-001 on every build) and the shell
      // loads remotes at run time without them. Use vue-tsc here if a remote's types are ever needed.
      dts: false,
      exposes: {
        './Reports': './src/Reports.vue',
      },
      shared: {
        vue: { singleton: true, requiredVersion: '^3.5.0' },
      },
    }),
  ],
  server: { cors: true, origin: 'http://localhost:5177' },
  build: { target: 'es2022' },
})
