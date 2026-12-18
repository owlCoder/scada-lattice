export type AuditCategory = 'SECURITY' | 'CONFIGURATION' | 'PROCESS'
export type AuditOutcome = 'SUCCEEDED' | 'DENIED' | 'FAILED'

export type AuditEvent = {
  eventId: string
  occurredAt: string
  category: AuditCategory
  action: string
  outcome: AuditOutcome
  reason: string | null
  correlationId: string
  actorId: string | null
  projectId: string | null
  instanceId: string | null
  resourceId: string | null
  previousState: string | null
  newState: string | null
  version: string | null
}

export type EventFilters = {
  actorId: string
  instanceId: string
  category: AuditCategory | ''
  correlationId: string
}

export type EventQuery = EventFilters & { page: number; pageSize: number }

export type EventSearch = EventQuery & { projectId: string }

export type EventPage = {
  items: AuditEvent[]
  totalCount: number
  page: number
  pageSize: number
}

export type InstanceOption = { instanceId: string; name: string }
