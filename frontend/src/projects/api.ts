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
