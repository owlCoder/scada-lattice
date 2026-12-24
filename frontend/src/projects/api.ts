import { authFetch } from '../auth/authFetch'
import { projectReport } from './report'
import type { ProjectSummary } from './types'
export type { ProjectSummary } from './types'

export async function listProjects(signal: AbortSignal): Promise<ProjectSummary[]> {
  const response = await authFetch('/api/v1/projects', { signal })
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

type TransferDetails = {
  domainCode?: string
  reasonCode?: string
  section?: string
  sectionPath?: string
  errors?: { path: string; message: string; section?: string }[]
}

export class ProjectRequestError extends Error {
  status: number
  reason?: string
  correlationId?: string

  details?: TransferDetails

  constructor(status: number, reason?: string, correlationId?: string, details?: TransferDetails) {
    const messages: Record<number, string> = {
      401: 'Sign in to access projects.',
      403: 'You do not have permission to perform this action.',
      404: 'This project is unavailable.',
      409: 'The request conflicts with the current project data.',
    }
    super(messages[status] ?? 'The request failed. Please try again.')
    this.details = details
    this.status = status
    this.reason = reason
    this.correlationId = correlationId
  }
}

async function checkResponse(response: Response) {
  if (response.ok) return
  const body = await response.json().catch(() => null) as {
    error?: { correlationId?: string; details?: TransferDetails }
  } | null
  const error = body?.error
  throw new ProjectRequestError(response.status, error?.details?.domainCode ?? error?.details?.reasonCode, error?.correlationId, error?.details)
}

export async function saveNewProject(name: string, key: string, sourceId?: string) {
  const url = sourceId ? "/api/v1/projects/" + encodeURIComponent(sourceId) + "/copy" : "/api/v1/projects"
  const response = await authFetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key },
    body: JSON.stringify({ name }),
  })
  return readResult<CreatedProject>(response)
}

export async function getProject(id: string, signal: AbortSignal) {
  return readResult<ProjectDetails>(await authFetch('/api/v1/projects/' + encodeURIComponent(id), { signal }))
}


async function readResult<T>(response: Response): Promise<T> {
  await checkResponse(response)
  return await response.json() as T
}

export async function importProject(file: File, name: string, key: string) {
  const query = name ? '?' + new URLSearchParams({ name }) : ''
  const response = await authFetch('/api/v1/projects/import' + query, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key },
    body: file,
  })
  return readResult<CreatedProject>(response)
}

export async function downloadProject(id: string, format: 'html' | 'json' = 'json') {
  const response = await authFetch('/api/v1/projects/' + encodeURIComponent(id) + '/export')
  await checkResponse(response)
  const filename = response.headers.get('Content-Disposition')?.match(/filename="?([^";]+)"?/i)?.[1]
  let content: Blob
  let downloadName = filename || 'project-' + id + '.json'
  if (format === 'html') {
    const snapshot = await response.json() as Parameters<typeof projectReport>[0]
    content = new Blob([projectReport(snapshot)], { type: 'text/html;charset=utf-8' })
    downloadName = 'project-' + id + '.html'
  } else {
    content = await response.blob()
  }
  const url = URL.createObjectURL(content)
  const link = document.createElement('a')
  link.href = url
  link.download = downloadName
  document.body.append(link)
  try {
    link.click()
  } finally {
    link.remove()
    setTimeout(() => URL.revokeObjectURL(url), 1000)
  }
}
