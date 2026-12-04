import { useRef, useState, type FormEvent } from 'react'
import { saveNewProject, ProjectRequestError, type CreatedProject } from './api'
import { nameError } from './name'

type Props = { source?: { projectId: string; name: string }; onCreated: (result: CreatedProject) => void; onRefresh: () => void }

export function CreateProjectForm({ source, onCreated, onRefresh }: Props) {
  const [name, setName] = useState(source ? Array.from(source.name).slice(0, 93).join('') + ' (copy)' : '')
  const [fieldError, setFieldError] = useState('')
  const [failure, setFailure] = useState<ProjectRequestError | Error>()
  const [busy, setBusy] = useState(false)
  const pending = useRef(false)
  const key = useRef('')

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (pending.current) return
    const invalid = nameError(name)
    setFieldError(invalid)
    setFailure(undefined)
    if (invalid) return
    pending.current = true
    setBusy(true)
    try {
      key.current ||= crypto.randomUUID()
      onCreated(await saveNewProject(name.trim(), key.current, source?.projectId))
    } catch (error) {
      if (error instanceof ProjectRequestError) {
        if (error.reason === 'DUPLICATE_PROJECT_NAME') setFieldError('You already have a project with this name.')
        if (error.reason === 'PROJECT_NAME_INVALID') setFieldError('Choose a valid project name.')
        setFailure(error)
      } else {
        setFailure(new Error(source ? 'Could not confirm copying. Retry to check the same request.' : 'Could not confirm creation. Retry to check the same request.'))
      }
    } finally {
      pending.current = false
      setBusy(false)
    }
  }

  return <form onSubmit={submit}>
    <label htmlFor="project-name">{source ? 'Copy name' : 'Project name'}</label>
    <input id="project-name" value={name} disabled={busy} aria-invalid={!!fieldError}
      aria-describedby={fieldError ? 'name-error' : undefined} onChange={e => {
        setName(e.target.value)
        key.current = ''
        setFieldError('')
        setFailure(undefined)
      }} />
    {fieldError && <p id="name-error" role="alert">{fieldError}</p>}
    {failure && <div role="alert">
      {!fieldError && <p>{failure.message}</p>}
      {failure instanceof ProjectRequestError && <>
        {failure.correlationId && <p>Reference: {failure.correlationId}</p>}
        {failure.status === 409 && <button type="button" onClick={onRefresh}>Refresh projects</button>}
      </>}
    </div>}
    <button className="primary" disabled={busy}>{busy ? 'Saving…' : source ? 'Copy project' : 'Create project'}</button>
  </form>
}

