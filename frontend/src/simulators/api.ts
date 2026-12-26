
import type { NewInstance, RegisteredInstance, RemovedInstance, SimulatorDefinition, SimulatorInstance } from './types'

const base = '/api/v1/simulators'

export class SimulatorRequestError extends Error {
  status: number
  reason?: string
  field?: string
  correlationId?: string

  constructor(status: number, reason?: string, field?: string, correlationId?: string) {
    const messages: Record<number, string> = {
      400: 'The instance data is not valid.',
      401: 'Sign in to manage simulators.',
      404: 'This project or instance is unavailable.',
      409: 'The request conflicts with the current project data.',
      422: 'This simulator definition cannot be used.',
    }
    super(messages[status] ?? 'The request failed. Please try again.')
    this.status = status
    this.reason = reason
    this.field = field
    this.correlationId = correlationId
  }
}

async function readResult<T>(response: Response): Promise<T> {
  if (response.ok) return await response.json() as T
  const body = await response.json().catch(() => null) as {
    error?: { correlationId?: string; details?: { domainCode?: string; field?: string } }
  } | null
  const error = body?.error
  throw new SimulatorRequestError(response.status, error?.details?.domainCode, error?.details?.field, error?.correlationId)
}

export async function listDefinitions(signal?: AbortSignal) {
  const body = await readResult<{ definitions: SimulatorDefinition[] }>(await fetch(base + '/definitions', { signal }))
  return body.definitions
}

export async function listInstances(projectId: string, signal?: AbortSignal) {
  const url = base + '/instances?' + new URLSearchParams({ projectId })
  const body = await readResult<{ instances: SimulatorInstance[] }>(await fetch(url, { signal }))
  return body.instances
}

export async function registerInstance(instance: NewInstance) {
  const response = await fetch(base + '/instances', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ ...instance, schemaVersion: '1.0' }),
  })
  return readResult<RegisteredInstance>(response)
}

export async function removeInstance(projectId: string, instanceId: string) {
  const url = base + '/instances/' + encodeURIComponent(instanceId) + '?' + new URLSearchParams({ projectId })
  return readResult<RemovedInstance>(await fetch(url, { method: 'DELETE' }))
}