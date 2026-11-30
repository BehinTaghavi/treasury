import { defineConfig } from 'vitest/config'

// Tests of the shared plain logic (no .vue files).
export default defineConfig({ test: { include: ['src/**/*.test.ts'] } })
