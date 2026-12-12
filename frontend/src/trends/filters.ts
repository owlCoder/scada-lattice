import type { Aggregation, HistoryQuery, TimeField } from './types'

export type RangePreset = '10m' | '1h' | '24h' | 'custom'

export type Filters = {
  range: RangePreset
  from: string
  to: string
  timeField: TimeField
  tagIds: string[]
  aggregation: Aggregation
  bucketSeconds: string
}

export type FilterField = 'from' | 'to' | 'bucketSeconds'
export type FilterErrors = Partial<Record<FilterField, string>>

export const defaultFilters: Filters = {
  range: '10m',
  from: '',
  to: '',
  timeField: 'receivedAt',
  tagIds: [],
  aggregation: 'raw',
  bucketSeconds: '60',
}

export const rangePresets: { value: RangePreset; label: string; minutes?: number }[] = [
  { value: '10m', label: 'Last 10 minutes', minutes: 10 },
  { value: '1h', label: 'Last hour', minutes: 60 },
  { value: '24h', label: 'Last 24 hours', minutes: 24 * 60 },
  { value: 'custom', label: 'Custom range' },
]

export const aggregations: { value: Aggregation; label: string }[] = [
  { value: 'raw', label: 'Raw readings' },
  { value: 'avg', label: 'Average' },
  { value: 'min', label: 'Minimum' },
  { value: 'max', label: 'Maximum' },
  { value: 'count', label: 'Count' },
]

const serverFields: Record<string, FilterField> = {
  receivedFrom: 'from',
  simulatedFromSeconds: 'from',
  receivedTo: 'to',
  simulatedToSeconds: 'to',
  bucketSeconds: 'bucketSeconds',
}

export function filterFieldOf(serverField: string | undefined) {
  return serverField ? serverFields[serverField] : undefined
}

export function buildQuery(projectId: string, instanceId: string, filters: Filters, now: number) {
  const errors: FilterErrors = {}
  const query: HistoryQuery = {
    projectId,
    instanceId,
    tagIds: filters.tagIds,
    timeField: filters.timeField,
    aggregation: filters.aggregation,
  }

  const preset = rangePresets.find(item => item.value === filters.range)
  if (preset?.minutes) {
    query.receivedFrom = new Date(now - preset.minutes * 60_000).toISOString()
  } else if (filters.timeField === 'receivedAt') {
    const from = utcTime(filters.from)
    const to = utcTime(filters.to)
    if (from === undefined) errors.from = 'Enter a start date and time.'
    if (to === undefined) errors.to = 'Enter an end date and time.'
    if (from !== undefined && to !== undefined && from >= to) errors.to = 'The end must be after the start.'
    if (from !== undefined) query.receivedFrom = new Date(from).toISOString()
    if (to !== undefined) query.receivedTo = new Date(to).toISOString()
  } else {
    const from = seconds(filters.from)
    const to = seconds(filters.to)
    if (from === undefined) errors.from = 'Enter the start in simulation seconds.'
    if (to === undefined) errors.to = 'Enter the end in simulation seconds.'
    if (from !== undefined && to !== undefined && from >= to) errors.to = 'The end must be after the start.'
    query.simulatedFromSeconds = from
    query.simulatedToSeconds = to
  }

  if (filters.aggregation !== 'raw') {
    const bucket = Number(filters.bucketSeconds)
    if (!filters.bucketSeconds.trim() || !Number.isFinite(bucket) || bucket <= 0) {
      errors.bucketSeconds = 'Enter a positive number of seconds.'
    } else {
      query.bucketSeconds = bucket
    }
  }

  return Object.keys(errors).length ? { errors } : { query, errors }
}

function utcTime(value: string) {
  if (!value) return undefined
  const time = Date.parse(value + 'Z')
  return Number.isNaN(time) ? undefined : time
}

function seconds(value: string) {
  if (!value.trim()) return undefined
  const number = Number(value)
  return Number.isFinite(number) && number >= 0 ? number : undefined
}
