import { randomUUID } from 'node:crypto'
import type { IncomingMessage, ServerResponse } from 'node:http'
import type {
  Aggregation, HistoryBucket, HistoryReading, HistoryTag, Quality, TagHistoryResponse, TimeField,
} from '../src/trends/types.ts'

const historyBase = '/api/v1/tags/history'
const instancesPath = '/api/v1/simulators/instances'
const stepSeconds = 2
const defaultLimit = 10_000
const maxLimit = 100_000
const maxBuckets = 10_000

type Reply = { status: number; body: unknown; contentType?: string; fileName?: string }

const demoInstances = [
  { instanceId: '7d3f0c1a-0000-4000-8000-000000000001', name: 'tank-01' },
  { instanceId: '7d3f0c1a-0000-4000-8000-000000000002', name: 'tank-02' },
]

const demoTags = [
  { prefix: 'a1000000', key: 'level', unit: '%', dataType: 'float' as const },
  { prefix: 'a2000000', key: 'flow', unit: 'm³/h', dataType: 'float' as const },
  { prefix: 'a3000000', key: 'pump.enabled', unit: null, dataType: 'boolean' as const },
]

function reject(status: number, code: string, details: Record<string, unknown> = {}): Reply {
  return { status, body: { error: { code, message: 'Demo server: ' + code, correlationId: randomUUID(), details } } }
}

function invalid(field: string, message: string): Reply {
  return reject(400, 'VALIDATION_ERROR', { reasonCode: 'INVALID_HISTORY_QUERY', [field]: [message] })
}

class InvalidQuery extends Error {
  field: string
  constructor(field: string, message: string) {
    super(message)
    this.field = field
  }
}

type Query = {
  projectId: string
  instanceId: string | null
  tagIds: string[]
  timeField: TimeField
  receivedFrom?: number
  receivedTo?: number
  simulatedFrom?: number
  simulatedTo?: number
  aggregation: Aggregation
  bucketSeconds?: number
  limit: number
}

export function createDemoHistory(now: () => number = Date.now) {
  const simulationStart = now() - 60 * 60 * 1000

  function tagsOf(instanceId: string): HistoryTag[] {
    return demoTags.map(tag => ({
      tagId: tag.prefix + instanceId.slice(8),
      key: tag.key,
      dataType: tag.dataType,
      unit: tag.unit,
      sourceKind: 'simulator',
      sourceId: instanceId,
    }))
  }

  function readingsOf(tag: HistoryTag): HistoryReading[] {
    const phase = [...tag.sourceId].reduce((sum, char) => sum + char.charCodeAt(0), 0) % 7
    const elapsed = Math.floor((now() - simulationStart) / 1000)
    const readings: HistoryReading[] = []
    let lastGood: number | boolean | null = null

    for (let second = 0; second <= elapsed; second += stepSeconds) {
      let value: number | boolean | null = valueAt(tag.key, second, phase)
      let quality: Quality = 'GOOD'
      if (second % 900 >= 600 && second % 900 < 660) {
        quality = 'STALE'
        value = lastGood
      } else if (tag.key === 'flow' && (second / stepSeconds) % 97 === 0) {
        quality = 'BAD'
        value = null
      } else if (tag.key === 'level' && second % 300 >= 100 && second % 300 < 116) {
        quality = 'UNCERTAIN'
      } else {
        lastGood = value
      }

      readings.push({
        tagId: tag.tagId,
        key: tag.key,
        value,
        quality,
        sequence: second / stepSeconds + 1,
        simulatedAtSeconds: second,
        receivedAt: new Date(simulationStart + second * 1000).toISOString(),
        sourceKind: tag.sourceKind,
        sourceId: tag.sourceId,
      })
    }
    return readings
  }

  function history(query: Query): TagHistoryResponse | Reply {
    const instanceIds = query.instanceId ? [query.instanceId] : demoInstances.map(item => item.instanceId)
    const available = instanceIds.flatMap(tagsOf)
    if (query.tagIds.some(tagId => !available.some(tag => tag.tagId === tagId))) return reject(404, 'NOT_FOUND')
    const tags = query.tagIds.length ? available.filter(tag => query.tagIds.includes(tag.tagId)) : available

    const readings = tags.flatMap(readingsOf).filter(reading => inRange(reading, query))
    const response: TagHistoryResponse = {
      projectId: query.projectId,
      instanceId: query.instanceId,
      timeField: query.timeField,
      aggregation: query.aggregation,
      limit: query.limit,
      truncated: false,
      tags,
      readings: [],
      buckets: [],
    }
    if (query.aggregation === 'raw') {
      readings.sort((a, b) => time(a, query) - time(b, query))
      response.truncated = readings.length > query.limit
      response.readings = readings.slice(0, query.limit)
    } else {
      response.buckets = aggregate(readings, query)
    }
    return response
  }

  return function handle(method: string, requestUrl: string): Reply | undefined {
    const url = new URL(requestUrl, 'http://localhost')
    if (method !== 'GET') return undefined
    if (url.pathname === instancesPath) {
      const projectId = url.searchParams.get('projectId')
      return { status: 200, body: { instances: demoInstances.map(item => ({ ...item, projectId, state: 'RUNNING' })) } }
    }
    const exporting = url.pathname === historyBase + '/export'
    if (url.pathname !== historyBase && !exporting) return undefined

    let query: Query
    try {
      query = readQuery(url.searchParams, exporting)
    } catch (error) {
      if (error instanceof InvalidQuery) return invalid(error.field, error.message)
      throw error
    }
    if (exporting && query.aggregation !== 'raw') return invalid('aggregation', 'CSV export contains raw readings only.')

    const result = history(query)
    if (!('readings' in result)) return result
    if (!exporting) return { status: 200, body: result }
    if (result.truncated) {
      return invalid('limit', `The range has more than ${result.limit} readings. Narrow the range or the tags.`)
    }
    const stamp = new Date(now()).toISOString().replace(/[-:]|\.\d+/g, '')
    return { status: 200, body: toCsv(result), contentType: 'text/csv; charset=utf-8', fileName: `tag-history-${query.projectId}-${stamp}.csv` }
  }
}

function readQuery(params: URLSearchParams, exporting: boolean): Query {
  const projectId = params.get('projectId')
  if (!projectId) throw new InvalidQuery('projectId', 'Project identifier is required.')
  const timeField = params.get('timeField') ?? 'simulatedAt'
  if (timeField !== 'simulatedAt' && timeField !== 'receivedAt') {
    throw new InvalidQuery('timeField', 'Time field must be simulatedAt or receivedAt.')
  }
  const aggregation = params.get('aggregation') ?? 'raw'
  if (!['raw', 'avg', 'min', 'max', 'count'].includes(aggregation)) {
    throw new InvalidQuery('aggregation', 'Aggregation must be raw, avg, min, max or count.')
  }

  const query: Query = {
    projectId,
    instanceId: params.get('instanceId'),
    tagIds: params.getAll('tagId'),
    timeField,
    receivedFrom: date(params, 'receivedFrom'),
    receivedTo: date(params, 'receivedTo'),
    simulatedFrom: number(params, 'simulatedFromSeconds'),
    simulatedTo: number(params, 'simulatedToSeconds'),
    aggregation: aggregation as Aggregation,
    bucketSeconds: number(params, 'bucketSeconds'),
    limit: number(params, 'limit') ?? (exporting ? maxLimit : defaultLimit),
  }

  if (query.receivedFrom !== undefined && query.receivedTo !== undefined && query.receivedFrom > query.receivedTo) {
    throw new InvalidQuery('receivedFrom', 'Start of the range must not be after its end.')
  }
  if ((query.simulatedFrom ?? 0) < 0 || (query.simulatedTo ?? 0) < 0) {
    throw new InvalidQuery('simulatedFromSeconds', 'Simulation time cannot be negative.')
  }
  if (query.simulatedFrom !== undefined && query.simulatedTo !== undefined && query.simulatedFrom > query.simulatedTo) {
    throw new InvalidQuery('simulatedFromSeconds', 'Start of the range must not be after its end.')
  }
  if (query.aggregation !== 'raw') {
    if (!query.bucketSeconds || query.bucketSeconds <= 0) {
      throw new InvalidQuery('bucketSeconds', 'A positive bucket size is required for an aggregation.')
    }
    const range = query.timeField === 'simulatedAt'
      ? diff(query.simulatedFrom, query.simulatedTo)
      : diff(query.receivedFrom, query.receivedTo, 1000)
    if (range !== undefined && range / query.bucketSeconds > maxBuckets) {
      throw new InvalidQuery('bucketSeconds', `The range would produce more than ${maxBuckets} buckets per tag. Use a larger bucket.`)
    }
  }
  if (!Number.isInteger(query.limit) || query.limit < 1 || query.limit > maxLimit) {
    throw new InvalidQuery('limit', `Limit must be between 1 and ${maxLimit}.`)
  }
  return query
}

function number(params: URLSearchParams, name: string) {
  const text = params.get(name)
  if (text === null || text === '') return undefined
  const value = Number(text)
  if (!Number.isFinite(value)) throw new InvalidQuery(name, 'Value must be a finite number.')
  return value
}

function date(params: URLSearchParams, name: string) {
  const text = params.get(name)
  if (!text) return undefined
  const value = Date.parse(text)
  if (Number.isNaN(value)) throw new InvalidQuery(name, 'Value must be an ISO 8601 timestamp.')
  return value
}

function diff(from?: number, to?: number, scale = 1) {
  return from === undefined || to === undefined ? undefined : (to - from) / scale
}

function valueAt(key: string, second: number, phase: number): number | boolean {
  const wave = Math.sin(2 * Math.PI * second / 600 + phase)
  if (key === 'level') return round(45 + 15 * wave)
  if (key === 'flow') return round(12 + 3 * Math.sin(2 * Math.PI * second / 180 + phase) + Math.sin(second * 7.1) * 0.4)
  return wave > 0
}

function aggregate(readings: HistoryReading[], query: Query): HistoryBucket[] {
  const bucketMs = query.bucketSeconds! * 1000
  const groups = new Map<string, HistoryReading[]>()
  for (const reading of readings) {
    const start = Math.floor(time(reading, query) / bucketMs) * bucketMs
    const id = reading.tagId + '|' + start
    const group = groups.get(id)
    if (group) group.push(reading)
    else groups.set(id, [reading])
  }

  const buckets = [...groups.entries()].map(([id, group]): HistoryBucket => {
    const start = Number(id.split('|')[1])
    const numbers = group.map(reading => reading.value).filter((value): value is number => typeof value === 'number')
    return {
      tagId: group[0].tagId,
      key: group[0].key,
      bucketStartSimulatedSeconds: query.timeField === 'simulatedAt' ? start / 1000 : null,
      bucketStartUtc: query.timeField === 'receivedAt' ? new Date(start).toISOString() : null,
      value: numbers.length === 0 ? null : combine(numbers, query.aggregation),
      sampleCount: group.length,
      hasBadOrStale: group.some(reading => reading.quality === 'BAD' || reading.quality === 'STALE'),
    }
  })
  return buckets.sort((a, b) => bucketTime(a) - bucketTime(b) || a.tagId.localeCompare(b.tagId))
}

function combine(numbers: number[], aggregation: Aggregation) {
  if (aggregation === 'min') return Math.min(...numbers)
  if (aggregation === 'max') return Math.max(...numbers)
  if (aggregation === 'count') return numbers.length
  return round(numbers.reduce((sum, value) => sum + value, 0) / numbers.length)
}

function inRange(reading: HistoryReading, query: Query) {
  const received = Date.parse(reading.receivedAt)
  return (query.receivedFrom === undefined || received >= query.receivedFrom)
    && (query.receivedTo === undefined || received <= query.receivedTo)
    && (query.simulatedFrom === undefined || reading.simulatedAtSeconds >= query.simulatedFrom)
    && (query.simulatedTo === undefined || reading.simulatedAtSeconds <= query.simulatedTo)
}

function time(reading: HistoryReading, query: Query) {
  return query.timeField === 'receivedAt' ? Date.parse(reading.receivedAt) : reading.simulatedAtSeconds * 1000
}

function bucketTime(bucket: HistoryBucket) {
  return bucket.bucketStartUtc ? Date.parse(bucket.bucketStartUtc) : (bucket.bucketStartSimulatedSeconds ?? 0) * 1000
}

function toCsv(result: TagHistoryResponse) {
  const tags = new Map(result.tags.map(tag => [tag.tagId, tag]))
  const rows = [['tag', 'tagId', 'value', 'dataType', 'unit', 'quality', 'simulatedAtSeconds', 'receivedAt', 'sourceKind', 'sourceId', 'sequence']]
  for (const reading of result.readings) {
    const tag = tags.get(reading.tagId)
    rows.push([
      reading.key, reading.tagId, reading.value === null ? '' : String(reading.value), tag?.dataType ?? '', tag?.unit ?? '',
      reading.quality, String(reading.simulatedAtSeconds), reading.receivedAt, reading.sourceKind, reading.sourceId,
      String(reading.sequence),
    ])
  }
  return rows.map(row => row.map(quote).join(',')).join('\r\n') + '\r\n'
}

function quote(field: string) {
  return /[",\r\n]/.test(field) ? '"' + field.replace(/"/g, '""') + '"' : field
}

function round(value: number) {
  return Math.round(value * 100) / 100
}

export function historyMiddleware() {
  const handle = createDemoHistory()
  return (req: IncomingMessage, res: ServerResponse, next: () => void) => {
    if (!req.url?.startsWith(historyBase) && !req.url?.startsWith(instancesPath)) return next()
    const reply = handle(req.method ?? '', req.url)
    if (!reply) return next()
    const headers: Record<string, string> = { 'Content-Type': reply.contentType ?? 'application/json' }
    if (reply.fileName) headers['Content-Disposition'] = `attachment; filename="${reply.fileName}"`
    res.writeHead(reply.status, headers)
    res.end(typeof reply.body === 'string' ? '﻿' + reply.body : JSON.stringify(reply.body))
  }
}
