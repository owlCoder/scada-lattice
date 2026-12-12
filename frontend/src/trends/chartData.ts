import type { HistoryTag, Quality, TagHistoryResponse } from './types'

export type PointState = Quality | 'MIXED'

export type ChartPoint = {
  x: number
  value: number | null
  state: PointState
  utcTime: string | null
  simulatedSeconds: number | null
  sourceKind: string
  sampleCount?: number
}

export type ChartPanel = {
  tag: HistoryTag
  unit: string | null
  points: ChartPoint[]
  maxGap: number
}

export type LineValue = [number, number | null]

export const stateLabels: Record<PointState, string> = {
  GOOD: 'Good',
  UNCERTAIN: 'Uncertain',
  BAD: 'Bad',
  STALE: 'Stale',
  MIXED: 'Includes bad or stale',
}

export function buildPanels(result: TagHistoryResponse): ChartPanel[] {
  const raw = result.aggregation === 'raw'
  const simulated = result.timeField === 'simulatedAt'

  return result.tags.filter(tag => raw || tag.dataType !== 'boolean').map(tag => {
    const points: ChartPoint[] = raw
      ? result.readings.filter(reading => reading.tagId === tag.tagId).map(reading => ({
        x: simulated ? reading.simulatedAtSeconds : Date.parse(reading.receivedAt),
        value: typeof reading.value === 'boolean' ? Number(reading.value) : reading.value,
        state: reading.quality,
        utcTime: reading.receivedAt,
        simulatedSeconds: reading.simulatedAtSeconds,
        sourceKind: reading.sourceKind,
      }))
      : result.buckets.filter(bucket => bucket.tagId === tag.tagId).map(bucket => ({
        x: bucket.bucketStartUtc ? Date.parse(bucket.bucketStartUtc) : bucket.bucketStartSimulatedSeconds ?? 0,
        value: bucket.value,
        state: bucket.hasBadOrStale ? 'MIXED' : 'GOOD',
        utcTime: bucket.bucketStartUtc,
        simulatedSeconds: bucket.bucketStartSimulatedSeconds,
        sourceKind: tag.sourceKind,
        sampleCount: bucket.sampleCount,
      }))
    points.sort((a, b) => a.x - b.x)
    return { tag, unit: result.aggregation === 'count' ? 'readings' : tag.unit, points, maxGap: maxGapOf(points) }
  })
}

export function splitLine({ points, maxGap }: ChartPanel) {
  const reliable: LineValue[] = []
  const unreliable: LineValue[] = []
  const isolated: LineValue[] = []

  points.forEach((point, index) => {
    const previous = neighbour(points[index - 1], point, maxGap)
    const next = neighbour(points[index + 1], point, maxGap)
    const good = point.state === 'GOOD'

    if (index > 0 && point.x - points[index - 1].x > maxGap) {
      reliable.push([points[index - 1].x, null])
      unreliable.push([points[index - 1].x, null])
    }
    reliable.push([point.x, good ? point.value : null])
    const touchesUnreliable = !good || [previous, next].some(item => item && item.state !== 'GOOD')
    const overlaps = good && touchesUnreliable && previous?.state === 'GOOD' && unreliable.at(-1)?.[1] !== null
    if (overlaps) unreliable.push([point.x, null])
    unreliable.push([point.x, touchesUnreliable ? point.value : null])
    const joined = previous?.state === 'GOOD' || next?.state === 'GOOD'
    if (good && point.value !== null && !joined) isolated.push([point.x, point.value])
  })
  return { reliable, unreliable, isolated }
}

export function nearestPoint({ points, maxGap }: ChartPanel, x: number) {
  let low = 0
  let high = points.length
  while (low < high) {
    const middle = (low + high) >> 1
    if (points[middle].x < x) low = middle + 1
    else high = middle
  }
  const after = points[low]
  const before = points[low - 1]
  const nearest = !after || (before && x - before.x <= after.x - x) ? before : after
  return nearest && Math.abs(nearest.x - x) <= maxGap ? nearest : undefined
}

function neighbour(candidate: ChartPoint | undefined, point: ChartPoint, maxGap: number) {
  return candidate && candidate.value !== null && Math.abs(candidate.x - point.x) <= maxGap ? candidate : undefined
}

function maxGapOf(points: ChartPoint[]) {
  const steps = points.slice(1).map((point, index) => point.x - points[index].x).filter(step => step > 0).sort((a, b) => a - b)
  return steps.length ? steps[Math.floor(steps.length / 2)] * 3 : Infinity
}
