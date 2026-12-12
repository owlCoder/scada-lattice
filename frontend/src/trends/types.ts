export type Quality = 'GOOD' | 'UNCERTAIN' | 'BAD' | 'STALE'

export type Aggregation = 'raw' | 'avg' | 'min' | 'max' | 'count'

export type TimeField = 'simulatedAt' | 'receivedAt'

export type TagDataType = 'float' | 'integer' | 'boolean'

export type HistoryTag = {
  tagId: string
  key: string
  dataType: TagDataType
  unit: string | null
  sourceKind: string
  sourceId: string
}

export type HistoryReading = {
  tagId: string
  key: string
  value: number | boolean | null
  quality: Quality
  sequence: number
  simulatedAtSeconds: number
  receivedAt: string
  sourceKind: string
  sourceId: string
}

export type HistoryBucket = {
  tagId: string
  key: string
  bucketStartSimulatedSeconds: number | null
  bucketStartUtc: string | null
  value: number | null
  sampleCount: number
  hasBadOrStale: boolean
}

export type TagHistoryResponse = {
  projectId: string
  instanceId: string | null
  timeField: TimeField
  aggregation: Aggregation
  limit: number
  truncated: boolean
  tags: HistoryTag[]
  readings: HistoryReading[]
  buckets: HistoryBucket[]
}

export type HistoryQuery = {
  projectId: string
  instanceId: string
  tagIds: string[]
  timeField: TimeField
  receivedFrom?: string
  receivedTo?: string
  simulatedFromSeconds?: number
  simulatedToSeconds?: number
  aggregation: Aggregation
  bucketSeconds?: number
  limit?: number
}

export type InstanceOption = { instanceId: string; name: string }
