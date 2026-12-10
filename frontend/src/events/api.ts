import { mockEvents, mockInstances } from './mockEvents'
import type { AuditEvent, EventPage, EventQuery, InstanceOption } from './types'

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
