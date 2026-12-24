import { allPermissions, permissionLabels } from './access'
import { useProjectAccess } from './useProjectAccess'
import './ProjectAccessSummary.css'

/** Shows the signed-in user's role in the project and what it lets them do. */
export function ProjectAccessSummary({ projectId }: { projectId: string }) {
  const { state, can } = useProjectAccess(projectId)

  if (state.kind === 'loading') return <p role="status">Loading your permissions…</p>
  if (state.kind === 'error') return <p role="alert">{state.message}</p>
  if (!state.access) return <p className="project-access">You have no role in this project.</p>

  const allowed = allPermissions.filter(permission => can(permission))
  const denied = allPermissions.filter(permission => !can(permission))
  return <section className="project-access" aria-label="Your access">
    <h3>Your role: <span className="project-access-role">{state.access.role}</span></h3>
    <p>You can:</p>
    <ul className="project-access-allowed">{allowed.map(permission => <li key={permission}>{permissionLabels[permission]}</li>)}</ul>
    {denied.length > 0 && <>
      <p>Not allowed for your role:</p>
      <ul className="project-access-denied">{denied.map(permission => <li key={permission}>{permissionLabels[permission]}</li>)}</ul>
    </>}
  </section>
}
