import { expect, it } from 'vitest'
import { buildPanels, nearestPoint, splitLine } from './chartData'
import type { HistoryBucket, HistoryReading, Quality, TagHistoryResponse } from './types'

const level = { tagId: 'level-id', key: 'level', dataType: 'float' as const, unit: '%', sourceKind: 'simulator', sourceId: 'tank-01' }
const pump = { ...level, tagId: 'pump-id', key: 'pump.enabled', dataType: 'boolean' as const, unit: null }

function reading(second: number, value: HistoryReading['value'], quality: Quality = 'GOOD', tag: typeof level | typeof pump = level): HistoryReading {
  return {
    tagId: tag.tagId, key: tag.key, value, quality, sequence: second, simulatedAtSeconds: second,
    receivedAt: new Date(Date.UTC(2026, 11, 12, 12, 0, second)).toISOString(), sourceKind: 'simulator', sourceId: 'tank-01',
  }
}

function bucket(second: number, value: number | null, hasBadOrStale = false): HistoryBucket {
  return { tagId: 'level-id', key: 'level', bucketStartSimulatedSeconds: second, bucketStartUtc: null, value, sampleCount: 5, hasBadOrStale }
}

function response(change: Partial<TagHistoryResponse>): TagHistoryResponse {
  return {
    projectId: 'p1', instanceId: 'tank-01', timeField: 'simulatedAt', aggregation: 'raw', limit: 10_000, truncated: false,
    tags: [level], readings: [], buckets: [], ...change,
  }
}

it('keeps unreliable values out of the reliable line', () => {
  const [panel] = buildPanels(response({
    readings: [reading(0, 10), reading(1, 11), reading(2, 11, 'STALE'), reading(3, 12), reading(4, 13)],
  }))
  const line = splitLine(panel)
  expect(line.reliable).toEqual([[0, 10], [1, 11], [2, null], [3, 12], [4, 13]])
  expect(line.unreliable).toEqual([[0, null], [1, 11], [2, 11], [3, 12], [4, null]])
})

it('breaks both lines at a BAD reading without a value', () => {
  const [panel] = buildPanels(response({ readings: [reading(0, 10), reading(1, null, 'BAD'), reading(2, 12)] }))
  const line = splitLine(panel)
  expect(line.reliable[1]).toEqual([1, null])
  expect(line.unreliable[1]).toEqual([1, null])
})

it('does not join readings across a missing period', () => {
  const [panel] = buildPanels(response({ readings: [0, 1, 2, 3, 60, 61].map(second => reading(second, second)) }))
  expect(splitLine(panel).reliable).toContainEqual([3, null])
  expect(nearestPoint(panel, 30)).toBeUndefined()
  expect(nearestPoint(panel, 59.5)?.value).toBe(60)
})

it('keeps a single reading visible', () => {
  const [panel] = buildPanels(response({ readings: [reading(5, 42)] }))
  expect(splitLine(panel).isolated).toEqual([[5, 42]])
})

it('marks a reliable value that has only unreliable neighbours', () => {
  const [panel] = buildPanels(response({ aggregation: 'min', buckets: [bucket(0, 10), bucket(60, 11, true), bucket(120, 12), bucket(180, 13, true)] }))
  expect(splitLine(panel).isolated).toEqual([[0, 10], [120, 12]])
})

it('does not draw the unreliable line between two reliable values', () => {
  const [panel] = buildPanels(response({ aggregation: 'max', buckets: [bucket(0, 10, true), bucket(60, 11), bucket(120, 12), bucket(180, 13, true)] }))
  expect(splitLine(panel).unreliable).toEqual([[0, 10], [60, 11], [120, null], [120, 12], [180, 13]])
})

it('uses the chosen time field and shows on/off signals only as raw readings', () => {
  const readings = [reading(0, true, 'GOOD', pump), reading(1, false, 'GOOD', pump)]
  const [panel] = buildPanels(response({ tags: [pump], readings, timeField: 'receivedAt' }))
  expect(panel.points.map(point => point.value)).toEqual([1, 0])
  expect(panel.points[0].x).toBe(Date.UTC(2026, 11, 12, 12))
  expect(buildPanels(response({ tags: [pump], aggregation: 'avg' }))).toEqual([])
})

it('marks aggregated intervals with bad or stale data as unreliable', () => {
  const [panel] = buildPanels(response({ aggregation: 'avg', buckets: [bucket(0, 10), bucket(60, 11, true)] }))
  expect(panel.points.map(point => point.state)).toEqual(['GOOD', 'MIXED'])
  expect(splitLine(panel).reliable).toEqual([[0, 10], [60, null]])
})
