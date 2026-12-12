import { afterEach, expect, it, vi } from 'vitest'
import { downloadHistoryCsv } from './api'
import type { HistoryQuery } from './types'

const query: HistoryQuery = {
  projectId: 'p1', instanceId: 'tank-01', tagIds: ['level', 'flow'], timeField: 'receivedAt',
  receivedFrom: '2026-12-12T10:00:00.000Z', aggregation: 'avg', bucketSeconds: 60,
}

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

it('downloads raw readings with the same filters and the file name from the server', async () => {
  const fetcher = vi.fn().mockResolvedValue(new Response('tag,value', {
    headers: { 'Content-Disposition': 'attachment; filename="tag-history-p1.csv"' },
  }))
  vi.stubGlobal('fetch', fetcher)
  vi.stubGlobal('URL', { createObjectURL: () => 'blob:csv', revokeObjectURL: vi.fn() })
  let downloaded = ''
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) { downloaded = this.download })

  await downloadHistoryCsv(query)

  const [path, search] = (fetcher.mock.calls[0][0] as string).split('?')
  const params = new URLSearchParams(search)
  expect(path).toBe('/api/v1/tags/history/export')
  expect(params.get('aggregation')).toBe('raw')
  expect(params.has('bucketSeconds')).toBe(false)
  expect(params.getAll('tagId')).toEqual(['level', 'flow'])
  expect(params.get('receivedFrom')).toBe(query.receivedFrom)
  expect(downloaded).toBe('tag-history-p1.csv')
})

it('explains a refused export instead of saving a file', async () => {
  const click = vi.spyOn(HTMLAnchorElement.prototype, 'click')
  const message = 'The range has more than 100000 readings. Narrow the range or the tags.'
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({
    error: { code: 'VALIDATION_ERROR', details: { reasonCode: 'INVALID_HISTORY_QUERY', limit: [message] } },
  }), { status: 400 })))

  await expect(downloadHistoryCsv(query)).rejects.toThrow(message)
  expect(click).not.toHaveBeenCalled()
})
