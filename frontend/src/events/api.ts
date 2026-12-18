import { mockEvents, mockInstances } from './mockEvents'
import type { AuditEvent, EventPage, EventQuery, EventSearch, InstanceOption } from './types'

const optionalFilters = ['category', 'actorId', 'instanceId', 'correlationId'] as const
const errorMessages: Record<number, string> = {
  400: 'These filters cannot be used. Check them and try again.',
  401: 'Sign in to view events.',
  403: 'You do not have permission to view these events.',
  404: 'This project is unavailable.',
}

export class EventsRequestError extends Error {
  status: number
  reason?: string
  correlationId?: string

  constructor(status: number, reason?: string, correlationId?: string) {
    super(errorMessages[status] ?? 'Could not load events. Please try again.')
    this.status = status
    this.reason = reason
    this.correlationId = correlationId
  }
}

export async function searchEvents(query: EventSearch, signal: AbortSignal): Promise<EventPage> {
  const params = new URLSearchParams({ projectId: query.projectId, page: String(query.page), pageSize: String(query.pageSize) })
  for (const filter of optionalFilters) {
    const value = query[filter].trim()
    if (value) params.set(filter, value)
  }
  const response = await fetch('/api/v1/events?' + params, { signal })
  if (!response.ok) {
    const body = await response.json().catch(() => null) as {
      error?: { correlationId?: string; details?: { reasonCode?: string } }
    } | null
    throw new EventsRequestError(response.status, body?.error?.details?.reasonCode, body?.error?.correlationId)
  }
  return await response.json() as EventPage
}

// Served from mock data until GET /api/v1/events and the simulator registry API are available.
const mockLatencyMs = 300

export const instances: InstanceOption[] = mockInstances

export async function listEvents(query: EventQuery, signal: AbortSignal): Promise<EventPage> {
  await wait(mockLatencyMs, signal)
  const matching = mockEvents.filter(event => matches(event, query)).sort(newestFirst)
  const start = (query.page - 1) * query.pageSize
  return {
    items: matching.slice(start, start + query.pageSize),
    totalCount: matching.length,
    page: query.page,
    pageSize: query.pageSize,
  }
}

function matches(event: AuditEvent, query: EventQuery) {
  const actorId = query.actorId.trim()
  const correlationId = query.correlationId.trim()
  return (!actorId || event.actorId === actorId)
    && (!query.instanceId || event.instanceId === query.instanceId)
    && (!query.category || event.category === query.category)
    && (!correlationId || event.correlationId === correlationId)
}

function newestFirst(a: AuditEvent, b: AuditEvent) {
  return Date.parse(b.occurredAt) - Date.parse(a.occurredAt) || b.eventId.localeCompare(a.eventId)
}

function wait(milliseconds: number, signal: AbortSignal) {
  return new Promise<void>((resolve, reject) => {
    const timer = setTimeout(resolve, milliseconds)
    signal.addEventListener('abort', () => {
      clearTimeout(timer)
      reject(new DOMException('Aborted', 'AbortError'))
    }, { once: true })
  })
}
