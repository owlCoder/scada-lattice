export type ProjectSummary = {
  projectId: string
  name: string
  configVersion: number
  status: string
  createdAt: string
  updatedAt: string
}

export async function listProjects(signal: AbortSignal): Promise<ProjectSummary[]> {
  const response = await fetch('/api/v1/projects', { signal })
  if (!response.ok) {
    if (response.status === 401) throw new Error('Sign in to view your projects.')
    if (response.status === 403) throw new Error('You do not have permission to view these projects.')
    throw new Error('Could not load projects. Please try again.')
  }
  const body = await response.json() as { projects: ProjectSummary[] }
  return body.projects
}

export type CreatedProject = { projectId: string; configVersion: number; status: 'CREATED' | 'COPIED' }
export type ProjectDetails = ProjectSummary & {
  ownerId: string
  versions: { version: number; changedBy: string; occurredAt: string; reason: string }[]
}

export class ProjectRequestError extends Error {
  status: number
  reason?: string
  correlationId?: string

  constructor(status: number, reason?: string, correlationId?: string) {
    const messages: Record<number, string> = {
      401: 'Sign in to access projects.',
      403: 'You do not have permission to perform this action.',
      404: 'This project is unavailable.',
      409: 'The request conflicts with the current project data.',
    }
    super(messages[status] ?? 'The request failed. Please try again.')
    this.status = status
    this.reason = reason
    this.correlationId = correlationId
  }
}

async function readResult<T>(response: Response): Promise<T> {
  if (response.ok) return await response.json() as T
  const body = await response.json().catch(() => null) as {
    error?: { correlationId?: string; details?: { domainCode?: string; reasonCode?: string } }
  } | null
  const error = body?.error
  throw new ProjectRequestError(response.status, error?.details?.domainCode ?? error?.details?.reasonCode, error?.correlationId)
}

export async function saveNewProject(name: string, key: string, sourceId?: string) {
  const url = sourceId ? "/api/v1/projects/" + encodeURIComponent(sourceId) + "/copy" : "/api/v1/projects"
  const response = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key },
    body: JSON.stringify({ name }),
  })
  return readResult<CreatedProject>(response)
}

export async function getProject(id: string, signal: AbortSignal) {
  return readResult<ProjectDetails>(await fetch('/api/v1/projects/' + encodeURIComponent(id), { signal }))
}

