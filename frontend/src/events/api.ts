import type { EventPage, EventSearch } from './types'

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
