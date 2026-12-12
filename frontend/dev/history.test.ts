import { expect, it } from 'vitest'
import type { TagHistoryResponse } from '../src/trends/types'
import { createDemoHistory } from './history'

const start = Date.parse('2026-12-11T12:00:00Z')
const instance = '7d3f0c1a-0000-4000-8000-000000000001'
const other = '7d3f0c1a-0000-4000-8000-000000000002'
const level = 'a1000000' + instance.slice(8)
const flow = 'a2000000' + instance.slice(8)

function call(url: string) {
  const reply = createDemoHistory(() => start)('GET', url)!
  const data = reply.body as TagHistoryResponse & { error: { code: string; details: Record<string, unknown> } }
  return { status: reply.status, data, body: reply.body, contentType: reply.contentType }
}

const history = (params: string) => call('/api/v1/tags/history?projectId=p1&instanceId=' + instance + params)

it('returns raw readings of the requested tags with quality, both times and source', () => {
  const { status, data } = history(`&tagId=${level}&tagId=${flow}&timeField=receivedAt&receivedFrom=2026-12-11T11:50:00Z`)
  expect(status).toBe(200)
  expect(data.tags.map(tag => tag.key)).toEqual(['level', 'flow'])
  expect(data.readings).toHaveLength(602)
  expect(data.readings.every(reading => reading.sourceId === instance)).toBe(true)
  expect(new Set(data.readings.map(reading => reading.quality))).toEqual(new Set(['GOOD', 'UNCERTAIN', 'STALE', 'BAD']))
  expect(data.readings.find(reading => reading.quality === 'BAD')?.value).toBeNull()
})

it('lists every tag of the instance when no tag is requested', () => {
  expect(history('&limit=1').data.tags.map(tag => tag.key)).toEqual(['level', 'flow', 'pump.enabled'])
})

it('aggregates into buckets and marks buckets with unreliable readings', () => {
  const { data } = history(`&tagId=${level}&aggregation=avg&bucketSeconds=60`)
  expect(data.readings).toEqual([])
  expect(data.buckets).toHaveLength(61)
  expect(data.buckets.some(bucket => bucket.hasBadOrStale)).toBe(true)
  expect(data.buckets[0]).toMatchObject({ bucketStartSimulatedSeconds: 0, bucketStartUtc: null, sampleCount: 30 })
})

it('rejects invalid filters like the backend', () => {
  const missingBucket = history('&aggregation=avg')
  expect(missingBucket.status).toBe(400)
  expect(missingBucket.data.error.details.bucketSeconds).toBeDefined()
  expect(call('/api/v1/tags/history?instanceId=' + instance).data.error.details.projectId).toBeDefined()
  expect(history('&timeField=receivedAt&receivedFrom=2026-12-11T12:00:00Z&receivedTo=2026-12-11T11:00:00Z').status).toBe(400)
  expect(history('&tagId=a1000000' + other.slice(8)).status).toBe(404)
})

it('cuts raw readings at the limit and says so', () => {
  const { data } = history(`&tagId=${level}&limit=10`)
  expect(data.readings).toHaveLength(10)
  expect(data.truncated).toBe(true)
})

it('exports raw readings as CSV and refuses aggregates', () => {
  const exported = call('/api/v1/tags/history/export?projectId=p1&instanceId=' + instance + '&tagId=' + level)
  expect(exported.contentType).toContain('text/csv')
  const lines = (exported.body as string).trim().split('\r\n')
  expect(lines[0]).toBe('tag,tagId,value,dataType,unit,quality,simulatedAtSeconds,receivedAt,sourceKind,sourceId,sequence')
  expect(lines).toHaveLength(1802)
  expect(call('/api/v1/tags/history/export?projectId=p1&aggregation=avg&bucketSeconds=60').status).toBe(400)
})
