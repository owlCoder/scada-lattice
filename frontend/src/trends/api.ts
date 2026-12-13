import type { HistoryQuery, InstanceOption, TagHistoryResponse } from './types'

const historyUrl = '/api/v1/tags/history'
const instancesUrl = '/api/v1/simulators/instances'

const messages: Record<number, string> = {
  400: 'The history filter is invalid.',
  401: 'Sign in to view signal history.',
  403: 'You do not have permission to view this history.',
  404: 'The project, instance or tag is unavailable.',
  503: 'History storage is unavailable. Please try again.',
}

export class HistoryRequestError extends Error {
  status: number
  code?: string
  field?: string
  detail?: string
  correlationId?: string

  constructor(status: number, code?: string, field?: string, detail?: string, correlationId?: string) {
    super(detail ?? messages[status] ?? 'Could not load signal history. Please try again.')
    this.status = status
    this.code = code
    this.field = field
    this.detail = detail
    this.correlationId = correlationId
  }
}

export async function listInstances(projectId: string, signal: AbortSignal): Promise<InstanceOption[]> {
  const response = await fetch(instancesUrl + '?projectId=' + encodeURIComponent(projectId), { signal })
  await checkResponse(response)
  const body = await response.json() as { instances: InstanceOption[] }
  return body.instances.map(({ instanceId, name }) => ({ instanceId, name }))
}

export async function getTagHistory(query: HistoryQuery, signal: AbortSignal): Promise<TagHistoryResponse> {
  const response = await fetch(historyUrl + '?' + toSearchParams(query), { signal })
  await checkResponse(response)
  return await response.json() as TagHistoryResponse
}

export async function downloadHistoryCsv(query: HistoryQuery) {
  const raw: HistoryQuery = { ...query, aggregation: 'raw', bucketSeconds: undefined, limit: undefined }
  const response = await fetch(historyUrl + '/export?' + toSearchParams(raw))
  await checkResponse(response)
  const filename = response.headers.get('Content-Disposition')?.match(/filename="?([^";]+)"?/i)?.[1]
  const url = URL.createObjectURL(await response.blob())
  const link = document.createElement('a')
  link.href = url
  link.download = filename ?? 'tag-history.csv'
  document.body.append(link)
  try {
    link.click()
  } finally {
    link.remove()
    setTimeout(() => URL.revokeObjectURL(url), 1000)
  }
}

export function toSearchParams(query: HistoryQuery) {
  const params = new URLSearchParams()
  params.set('projectId', query.projectId)
  params.set('instanceId', query.instanceId)
  for (const tagId of query.tagIds) params.append('tagId', tagId)
  params.set('timeField', query.timeField)
  if (query.receivedFrom) params.set('receivedFrom', query.receivedFrom)
  if (query.receivedTo) params.set('receivedTo', query.receivedTo)
  if (query.simulatedFromSeconds !== undefined) params.set('simulatedFromSeconds', String(query.simulatedFromSeconds))
  if (query.simulatedToSeconds !== undefined) params.set('simulatedToSeconds', String(query.simulatedToSeconds))
  params.set('aggregation', query.aggregation)
  if (query.aggregation !== 'raw' && query.bucketSeconds !== undefined) params.set('bucketSeconds', String(query.bucketSeconds))
  if (query.limit !== undefined) params.set('limit', String(query.limit))
  return params
}

async function checkResponse(response: Response) {
  if (response.ok) return
  const body = await response.json().catch(() => null) as {
    error?: { code?: string; correlationId?: string; details?: Record<string, unknown> }
  } | null
  const error = body?.error
  const invalid = Object.entries(error?.details ?? {}).find(([name, value]) => name !== 'reasonCode' && Array.isArray(value))
  const detail = invalid ? String((invalid[1] as unknown[])[0]) : undefined
  throw new HistoryRequestError(response.status, error?.code, invalid?.[0], detail, error?.correlationId)
}
