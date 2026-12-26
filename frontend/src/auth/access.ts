import { authFetch } from './authFetch'

/** Permission names as the server sends them, with the text shown to the user. */
export const permissionLabels = {
  ProjectRead: 'View the project',
  CommandExecute: 'Send commands',
  AlarmAck: 'Acknowledge alarms',
  ScreenEdit: 'Edit screens',
  ModelConfigure: 'Configure models',
  TagConfigure: 'Configure tags',
  AlarmRuleConfigure: 'Configure alarm rules',
  ProjectAdminister: 'Administer the project',
  UserAssignRole: 'Assign roles',
  ProjectMemberRemove: 'Remove members',
} as const

export type Permission = keyof typeof permissionLabels
export const allPermissions = Object.keys(permissionLabels) as Permission[]
export type ProjectRole = 'Viewer' | 'Operator' | 'Engineer' | 'Administrator'
export type ProjectAccess = { projectId: string; role: ProjectRole; permissions: Permission[] }

export class AccessError extends Error {
  status: number
  correlationId?: string

  constructor(status: number, correlationId?: string) {
    super(status === 401 ? 'Sign in to see your permissions.' : 'Could not load your permissions. Please try again.')
    this.status = status
    this.correlationId = correlationId
  }
}

/**
 * The signed-in user's role and permissions in one project, or null when they have no role in it.
 * The server answers 404 for that case and does not say whether the project exists.
 * Use it only to disable buttons: the server checks every request again.
 */
export async function getProjectAccess(projectId: string, signal?: AbortSignal): Promise<ProjectAccess | null> {
  const response = await authFetch('/api/v1/projects/' + encodeURIComponent(projectId) + '/me', { signal })
  if (response.status === 404) return null
  if (!response.ok) {
    const body = await response.json().catch(() => null) as { error?: { correlationId?: string } } | null
    throw new AccessError(response.status, body?.error?.correlationId)
  }
  return await response.json() as ProjectAccess
}
