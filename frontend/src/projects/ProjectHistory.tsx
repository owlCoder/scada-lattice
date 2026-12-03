import { useEffect, useState } from 'react'
import { getProject, type ProjectDetails } from './api'

export function ProjectHistory({ id }: { id: string }) {
  const [project, setProject] = useState<ProjectDetails>()
  const [failure, setFailure] = useState('')
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    getProject(id, controller.signal).then(result => {
      if (!controller.signal.aborted) setProject(result)
    }).catch(error => {
      if (!controller.signal.aborted) setFailure(error instanceof Error ? error.message : 'Could not load project.')
    })
    return () => controller.abort()
  }, [id, attempt])

  if (failure) return <div role="alert"><p>{failure}</p><button onClick={() => {
    setFailure('')
    setAttempt(value => value + 1)
  }}>Retry</button></div>
  if (!project) return <p role="status">Loading details…</p>
  return <>
    <h3>{project.name}</h3>
    <dl><dt>Project ID</dt><dd>{project.projectId}</dd><dt>Configuration version</dt><dd>{project.configVersion}</dd></dl>
    <h3>Version history</h3>
    <ol>{project.versions.map(entry => <li key={entry.version}>
      <strong>v{entry.version} · {entry.reason}</strong>
      <small>{entry.changedBy} · <time dateTime={entry.occurredAt}>{new Date(entry.occurredAt).toUTCString()}</time></small>
    </li>)}</ol>
    <p>Instance and permission data are unavailable.</p>
  </>
}
