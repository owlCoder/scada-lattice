import { useEffect, useState } from 'react'
import { getProjectAccess, type Permission, type ProjectAccess } from './access'

export type AccessState =
  | { kind: 'loading' }
  | { kind: 'ready'; access: ProjectAccess | null }
  | { kind: 'error'; message: string }

/**
 * Loads the user's permissions for one project. When projectId changes, nothing from the previous
 * project is used: a role in one project must not unlock buttons in another.
 */
export function useProjectAccess(projectId: string) {
  const [result, setResult] = useState<{ projectId: string; state: AccessState }>()

  useEffect(() => {
    const controller = new AbortController()
    getProjectAccess(projectId, controller.signal).then(access => {
      if (!controller.signal.aborted) setResult({ projectId, state: { kind: 'ready', access } })
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) setResult({
        projectId,
        state: { kind: 'error', message: error instanceof Error ? error.message : 'Could not load your permissions.' },
      })
    })
    return () => controller.abort()
  }, [projectId])

  const state: AccessState = result?.projectId === projectId ? result.state : { kind: 'loading' }
  const permissions = state.kind === 'ready' && state.access ? state.access.permissions : []
  // While loading or after an error nothing is allowed, so a button is never enabled by mistake.
  const can = (permission: Permission) => permissions.includes(permission)
  return { state, can }
}
