import { expect, it } from 'vitest'
import { projectReport } from './report'

it('renders project and section data as text in a standalone report', () => {
  const html = projectReport({
    source: { name: 'A & B <plant>', projectId: 'example', configVersion: 7 },
    exportedAt: '2026-12-02T12:00:00Z',
    sections: [{ name: 'Signals', version: '1', data: { note: '</pre><script>alert(1)</script>' } }],
  })
  const doc = new DOMParser().parseFromString(html, 'text/html')
  expect(doc.querySelector('h1')?.textContent).toBe('A & B <plant>')
  expect(doc.querySelector('pre')?.textContent).toContain('</pre><script>')
  expect(doc.querySelector('script')).toBeNull()
})
