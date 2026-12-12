import { expect, it } from 'vitest'
import { buildQuery, defaultFilters, filterFieldOf } from './filters'

const now = Date.parse('2026-12-11T12:00:00Z')

it('counts a preset back from now in real time', () => {
  const { query } = buildQuery('p1', 'i1', { ...defaultFilters, range: '1h', timeField: 'simulatedAt' }, now)
  expect(query).toMatchObject({ receivedFrom: '2026-12-11T11:00:00.000Z', timeField: 'simulatedAt', aggregation: 'raw' })
  expect(query?.bucketSeconds).toBeUndefined()
})

it('reads a custom real-time range as UTC', () => {
  const filters = { ...defaultFilters, range: 'custom' as const, from: '2026-12-11T10:00', to: '2026-12-11T10:30' }
  expect(buildQuery('p1', 'i1', filters, now).query).toMatchObject({
    receivedFrom: '2026-12-11T10:00:00.000Z',
    receivedTo: '2026-12-11T10:30:00.000Z',
  })
})

it('reads a custom simulation range in seconds', () => {
  const filters = { ...defaultFilters, range: 'custom' as const, timeField: 'simulatedAt' as const, from: '0', to: '600' }
  expect(buildQuery('p1', 'i1', filters, now).query).toMatchObject({ simulatedFromSeconds: 0, simulatedToSeconds: 600 })
})

it('rejects a missing or reversed range and a bad bucket size before asking the server', () => {
  expect(buildQuery('p1', 'i1', { ...defaultFilters, range: 'custom' }, now).errors).toMatchObject({ from: expect.any(String), to: expect.any(String) })
  const reversed = { ...defaultFilters, range: 'custom' as const, timeField: 'simulatedAt' as const, from: '600', to: '0' }
  expect(buildQuery('p1', 'i1', reversed, now).errors.to).toBeDefined()
  const result = buildQuery('p1', 'i1', { ...defaultFilters, aggregation: 'avg', bucketSeconds: '0' }, now)
  expect(result.query).toBeUndefined()
  expect(result.errors.bucketSeconds).toBeDefined()
})

it('sends the bucket size with an aggregation', () => {
  expect(buildQuery('p1', 'i1', { ...defaultFilters, aggregation: 'max', bucketSeconds: '30' }, now).query?.bucketSeconds).toBe(30)
})

it('maps server field names to the filter fields', () => {
  expect(filterFieldOf('simulatedToSeconds')).toBe('to')
  expect(filterFieldOf('bucketSeconds')).toBe('bucketSeconds')
  expect(filterFieldOf('limit')).toBeUndefined()
})
