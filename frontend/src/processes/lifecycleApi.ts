import { authFetch } from '../auth/authFetch'
import type { LifecycleOperation, LifecycleResult, ProcessInstance, SimulatorType } from './types'

const messages: Record<number, string> = {
  400: 'The request was not valid.',
  401: 'Sign in to control simulator instances.',
  403: 'Your role in this project does not allow this operation.',
  404: 'This instance is no longer available.',
  409: 'The instance changed in the meantime. Its current state is shown now.',
  422: 'The simulator rejected this operation.',
  503: 'The simulator is not available right now. Nothing was changed.',
}

export class LifecycleRequestError extends Error {
  status: number
  code?: string
  domainCode?: string
  correlationId?: string

  constructor(status: number, code?: string, domainCode?: string, correlationId?: string) {
    super(messages[status] ?? 'The operation failed. Nothing was changed.')
    this.status = status
    this.code = code
    this.domainCode = domainCode
    this.correlationId = correlationId
  }
}

type ErrorBody = { error?: { code?: string; correlationId?: string; details?: { domainCode?: string } } }

async function read<T>(response: Response): Promise<T> {
  if (response.ok) return await response.json() as T
  const body = await response.json().catch(() => null) as ErrorBody | null
  throw new LifecycleRequestError(response.status, body?.error?.code, body?.error?.details?.domainCode, body?.error?.correlationId)
}

/** The project's instances (SC-02 list endpoint), sent with the signed-in user's token. */
export async function listProcesses(projectId: string, signal?: AbortSignal): Promise<ProcessInstance[]> {
  const url = '/api/v1/simulators/instances?' + new URLSearchParams({ projectId })
  const body = await read<{ instances: ProcessInstance[] }>(await authFetch(url, { signal }))
  return body.instances
}

/** Simulator types, for the Type column and filter. */
export async function listSimulatorTypes(signal?: AbortSignal): Promise<SimulatorType[]> {
  const body = await read<{ definitions: SimulatorType[] }>(await authFetch('/api/v1/simulators/definitions', { signal }))
  return body.definitions.map(({ definitionId, name }) => ({ definitionId, name }))
}

/**
 * Runs one lifecycle operation. expectedStateVersion is the version the user saw, so a change made
 * by someone else in the meantime is rejected with 409 instead of being overwritten.
 */
export async function runLifecycle(
  projectId: string,
  instanceId: string,
  operation: LifecycleOperation,
  expectedStateVersion: number,
  signal?: AbortSignal,
): Promise<LifecycleResult> {
  const url = '/api/v1/instances/' + encodeURIComponent(instanceId) + '/' + operation + '?' + new URLSearchParams({ projectId })
  const response = await authFetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ expectedStateVersion }),
    signal,
  })
  return read<LifecycleResult>(response)
}