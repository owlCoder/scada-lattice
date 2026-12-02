import { useRef, useState, type FormEvent } from 'react'
import { importProject, ProjectRequestError, type CreatedProject } from './api'
import { nameError } from './name'

const messages: Record<string, string> = {
  IMPORT_FORMAT_INVALID: 'This file is not a valid project export.',
  IMPORT_TOO_LARGE: 'Choose a file of 10 MB or less.',
  CHECKSUM_MISMATCH: 'The file has changed since export or is damaged.',
  UNSUPPORTED_SCHEMA_VERSION: 'This export uses an unsupported schema version.',
  UNKNOWN_SECTION: 'The export contains an unsupported section.',
  SECTION_INVALID: 'A configuration section contains invalid data.',
  FOREIGN_PROJECT_REFERENCE: 'The file references another project.',
  DANGLING_REFERENCE: 'A referenced configuration item is missing.',
  DUPLICATE_PROJECT_NAME: 'You already have a project with this name.',
  PROJECT_NAME_INVALID: 'Choose a valid project name.',
}

export function ImportProjectForm({ onImported, onRefresh }: { onImported: (result: CreatedProject) => void; onRefresh: () => void }) {
  const [file, setFile] = useState<File>()
  const [name, setName] = useState('')
  const [failure, setFailure] = useState<Error>()
  const [busy, setBusy] = useState(false)
  const pending = useRef(false)
  const key = useRef('')
  const error = failure instanceof ProjectRequestError ? failure : undefined
  const invalidName = name.trim() ? nameError(name) : ''
  const nameConflict = error?.reason === 'DUPLICATE_PROJECT_NAME' || error?.reason === 'PROJECT_NAME_INVALID'
  const message = messages[error?.reason ?? ''] ?? failure?.message

  function changed() {
    key.current = ''
    setFailure(undefined)
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (pending.current) return
    if (!file) return setFailure(new Error('Choose a project export file.'))
    if (file.size > 10 * 1024 * 1024) return setFailure(new Error(messages.IMPORT_TOO_LARGE))
    if (invalidName) return
    pending.current = true
    setBusy(true)
    setFailure(undefined)
    try {
      key.current ||= crypto.randomUUID()
      onImported(await importProject(file, name.trim(), key.current))
    } catch (cause) {
      setFailure(cause instanceof ProjectRequestError ? cause : new Error('Could not confirm import. Retry with the same file and name.'))
    } finally {
      pending.current = false
      setBusy(false)
    }
  }

  return <form onSubmit={submit}>
    <label htmlFor="import-file">Project export file</label>
    <input id="import-file" type="file" accept=".json,application/json" disabled={busy} onChange={e => {
      changed()
      const selected = e.target.files?.[0]
      setFile(selected)
      if (selected && selected.size > 10 * 1024 * 1024) setFailure(new Error(messages.IMPORT_TOO_LARGE))
    }} />
    <label htmlFor="import-name">New project name (optional)</label>
    <input id="import-name" placeholder="Use the name from the file" value={name} disabled={busy}
      aria-invalid={!!invalidName || nameConflict} aria-describedby={invalidName || nameConflict ? 'import-name-error' : undefined}
      onChange={e => { changed(); setName(e.target.value) }} />
    {(invalidName || nameConflict) && <p role="alert" id="import-name-error">{invalidName || message}</p>}
    {failure && <div role="alert">
      {!nameConflict && <p>{message}</p>}
      {error?.details?.sectionPath && <p>{error.details.sectionPath}</p>}
      {error?.details?.section && <p>Section: {error.details.section}</p>}
      {error?.details?.errors && <ul>{error.details.errors.map((item, i) =>
        <li key={i}>{item.section && item.section + ' · '}{item.path} — {item.message}</li>)}</ul>}
      {error?.correlationId && <p>Reference: {error.correlationId}</p>}
      {error?.status === 409 && <button type="button" onClick={onRefresh}>Refresh projects</button>}
    </div>}
    <button className="primary" disabled={busy}>{busy ? 'Importing…' : 'Import project'}</button>
  </form>
}
