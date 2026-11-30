import { readdirSync, readFileSync, statSync } from 'node:fs'
import { join, relative } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'

// Owner, 30 Nov 2026 (docs/decisions.md): one set of font sizes for every screen, with the Vazirmatn font.
const here = fileURLToPath(new URL('.', import.meta.url))
const frontend = join(here, '..', '..', '..')
const typography = readFileSync(join(here, 'typography.css'), 'utf8')

function token(name: string): string | undefined {
  return new RegExp(`--${name}:\\s*([^;]+);`).exec(typography)?.[1]?.trim()
}

describe('font sizes (owner, 30 Nov 2026)', () => {
  it.each([
    ['page-title', '22px', '600'], // عنوان صفحه
    ['form-title', '20px', '600'], // عنوان فرم
    ['table', '15px', '400'], // متن جدول
    ['label', '14px', '500'], // عنوان فیلد
    ['input', '15px', '400'], // متن ورودی
    ['button', '14px', '500'], // دکمه‌ها
    ['note', '13px', '400'], // توضیحات
  ])('%s is %s with weight %s', (role, size, weight) => {
    expect(token(`tr-fs-${role}`)).toBe(size)
    expect(token(`tr-fw-${role}`)).toBe(weight)
  })

  it('uses the Vazirmatn font bundled with the system first', () => {
    expect(token('tr-font-family')).toMatch(/^'Vazirmatn Variable', Vazirmatn,/)
    expect(readFileSync(join(here, 'fonts.css'), 'utf8')).toContain("@import '@fontsource-variable/vazirmatn'")
  })

  // Printed A4 sheets are measured in points and keep their own sizes.
  const printed = new Set(['remotes/receipts/src/NoteReceiptSheet.vue'])

  function files(dir: string): string[] {
    return readdirSync(dir).flatMap(name => {
      const path = join(dir, name)
      if (name === 'node_modules' || name === 'dist' || name.startsWith('.')) return []
      if (statSync(path).isDirectory()) return files(path)
      return /\.(vue|css)$/.test(name) && name !== 'typography.css' ? [path] : []
    })
  }

  it('no screen sets a font size or weight of its own', () => {
    const roots = [join(frontend, 'shell', 'app'), join(frontend, 'packages', 'ui-kit', 'src'),
      ...readdirSync(join(frontend, 'remotes')).map(r => join(frontend, 'remotes', r, 'src'))]
    const found: string[] = []
    for (const path of roots.flatMap(files)) {
      const name = relative(frontend, path).replaceAll('\\', '/')
      if (printed.has(name)) continue
      const text = readFileSync(path, 'utf8')
      // In a .vue file only its <style> blocks; the HTML a script writes for a print window is a printed sheet too.
      const css = path.endsWith('.css') ? text
        : [...text.replace(/<script[^>]*>[\s\S]*?<\/script>/g, '').matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)].map(m => m[1]).join('\n')
      for (const m of css.matchAll(/(font-size|font-weight|font)\s*:\s*([^;}]+)/g)) {
        if (!m[2]!.trim().startsWith('var(--tr-')) found.push(`${name}: ${m[0]}`)
      }
    }
    expect(found).toEqual([])
  })
})
