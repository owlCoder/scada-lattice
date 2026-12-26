import { useEffect, useState, type FormEvent } from 'react'
import Icon from '../components/ui/Icon'
import { listProjects, type ProjectSummary } from '../projects/api'
import { searchEvents } from './api'
import type { AuditCategory, AuditEvent, AuditOutcome, EventFilters, EventPage, EventSearch } from './types'
import './EventsPage.css'

const pageSize = 20
const noFilters: EventFilters = { actorId: '', instanceId: '', category: '', correlationId: '' }
const categories: { value: AuditCategory; label: string }[] = [
  { value: 'SECURITY', label: 'Security' },
  { value: 'CONFIGURATION', label: 'Configuration' },
  { value: 'PROCESS', label: 'Process' },
]
const outcomes: Record<AuditOutcome, { label: string; tone: string; icon: string }> = {
  SUCCEEDED: { label: 'Succeeded', tone: 'status--succeeded', icon: 'check' },
  DENIED: { label: 'Denied', tone: 'status--denied', icon: 'lock' },
  FAILED: { label: 'Failed', tone: 'status--warning', icon: 'warning' },
}
const utc = new Intl.DateTimeFormat('en-GB', {
  year: 'numeric', month: 'short', day: '2-digit',
  hour: '2-digit', minute: '2-digit', second: '2-digit',
  hourCycle: 'h23', timeZone: 'UTC',
})

type LoadState = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'ready'; result: EventPage }
type ProjectsState = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'ready'; projects: ProjectSummary[] }
type EventsPageProps = {
  load?: (query: EventSearch, signal: AbortSignal) => Promise<EventPage>
  loadProjects?: (signal: AbortSignal) => Promise<ProjectSummary[]>
}

const messageOf = (error: unknown, fallback: string) => error instanceof Error && error.message ? error.message : fallback

export default function EventsPage({ load = searchEvents, loadProjects = listProjects }: EventsPageProps) {
  const [projects, setProjects] = useState<ProjectsState>({ kind: 'loading' })
  const [projectsAttempt, setProjectsAttempt] = useState(0)
  const [projectId, setProjectId] = useState('')
  const [draft, setDraft] = useState<EventFilters>(noFilters)
  const [filters, setFilters] = useState<EventFilters>(noFilters)
  const [page, setPage] = useState(1)
  const [attempt, setAttempt] = useState(0)
  const [state, setState] = useState<LoadState>({ kind: 'loading' })
  const [expanded, setExpanded] = useState<string>()

  useEffect(() => {
    const controller = new AbortController()
    loadProjects(controller.signal).then(list => {
      if (!controller.signal.aborted) setProjects({ kind: 'ready', projects: list })
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) setProjects({ kind: 'error', message: messageOf(error, 'Could not load projects.') })
    })
    return () => controller.abort()
  }, [loadProjects, projectsAttempt])

  useEffect(() => {
    if (!projectId) return
    const controller = new AbortController()
    load({ ...filters, projectId, page, pageSize }, controller.signal).then(result => {
      if (!controller.signal.aborted) setState({ kind: 'ready', result })
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) setState({ kind: 'error', message: messageOf(error, 'Could not load events.') })
    })
    return () => controller.abort()
  }, [load, projectId, filters, page, attempt])

  function reload() {
    setState({ kind: 'loading' })
    setExpanded(undefined)
    setAttempt(value => value + 1)
  }

  function apply(next: EventFilters) {
    setDraft(next)
    setFilters(next)
    setPage(1)
    reload()
  }

  function chooseProject(next: string) {
    setProjectId(next)
    setPage(1)
    reload()
  }

  function retryProjects() {
    setProjects({ kind: 'loading' })
    setProjectsAttempt(value => value + 1)
  }

  function goTo(next: number) {
    setPage(next)
    reload()
  }

  function submit(event: FormEvent) {
    event.preventDefault()
    apply(draft)
  }

  const edit = (field: keyof EventFilters) => (value: string) => setDraft(current => ({ ...current, [field]: value }))
  const filtered = Object.values(filters).some(Boolean)
  const totalPages = state.kind === 'ready' ? Math.max(1, Math.ceil(state.result.totalCount / pageSize)) : 1

  return <div className="events-page">
    <div className="page-heading">
      <div>
        <span className="overline">Audit trail</span>
        <h1>Events &amp; Security</h1>
        <p>Configuration changes, process actions and security decisions. Times are real UTC time, not simulation time.</p>
      </div>
    </div>

    <form className="toolbar events-filters" aria-label="Filter events" onSubmit={submit}>
      <label className="field">
        <span>Project</span>
        <select value={projectId} disabled={projects.kind !== 'ready'} onChange={event => chooseProject(event.target.value)}>
          <option value="">{projects.kind === 'loading' ? 'Loading projects…' : 'Select a project'}</option>
          {projects.kind === 'ready' && projects.projects.map(project => <option key={project.projectId} value={project.projectId}>{project.name}</option>)}
        </select>
      </label>
      <label className="field">
        <span>User</span>
        <input value={draft.actorId} placeholder="operator-1" onChange={event => edit('actorId')(event.target.value)} />
      </label>
      <label className="field">
        <span>Instance</span>
        <input value={draft.instanceId} placeholder="Instance ID" onChange={event => edit('instanceId')(event.target.value)} />
      </label>
      <label className="field">
        <span>Category</span>
        <select value={draft.category} onChange={event => edit('category')(event.target.value)}>
          <option value="">All categories</option>
          {categories.map(category => <option key={category.value} value={category.value}>{category.label}</option>)}
        </select>
      </label>
      <label className="field">
        <span>Correlation ID</span>
        <input value={draft.correlationId} placeholder="req-0019" onChange={event => edit('correlationId')(event.target.value)} />
      </label>
      <div className="events-filter-actions">
        <button type="submit" className="button button--primary"><Icon name="filter" size={14} />Apply</button>
        <button type="button" className="button" onClick={() => apply(noFilters)}>Clear</button>
      </div>
    </form>

    {filters.correlationId && <p className="events-flow">
      Every event of request <span className="mono">{filters.correlationId}</span>, oldest at the bottom.
    </p>}

    {projects.kind === 'error' && <div className="inline-error" role="alert">
      <Icon name="warning" size={14} />
      <span>{projects.message}</span>
      <button type="button" className="button button--compact" onClick={retryProjects}>Retry</button>
    </div>}

    {!projectId && projects.kind === 'ready' && <div className="empty-state" role="status">
      <div className="empty-icon"><Icon name="layers" size={24} /></div>
      <h2>Select a project</h2>
      <p>{projects.projects.length ? 'Events are shown for one project at a time.' : 'You do not have access to any project yet.'}</p>
    </div>}

    {projectId && state.kind === 'loading' && <div className="empty-state" role="status"><p>Loading events…</p></div>}

    {projectId && state.kind === 'error' && <div className="inline-error" role="alert">
      <Icon name="warning" size={14} />
      <span>{state.message}</span>
      <button type="button" className="button button--compact" onClick={reload}>Retry</button>
    </div>}

    {projectId && state.kind === 'ready' && state.result.items.length === 0 && <div className="empty-state" role="status">
      <div className="empty-icon"><Icon name="shield" size={24} /></div>
      <h2>No events found</h2>
      <p>{filtered ? 'No events match these filters.' : 'No events have been recorded yet.'}</p>
      {filtered && <button type="button" className="button events-clear" onClick={() => apply(noFilters)}>Clear filters</button>}
    </div>}

    {projectId && state.kind === 'ready' && state.result.items.length > 0 && <>
      <div className="table-card">
        <table aria-label="Audit events">
          <thead>
            <tr>
              <th>Time (UTC)</th>
              <th>Category</th>
              <th>Action</th>
              <th>Outcome</th>
              <th>User</th>
              <th>Instance</th>
              <th>Resource</th>
              <th>Correlation ID</th>
              <th><span className="events-hidden">Details</span></th>
            </tr>
          </thead>
          <tbody>
            {state.result.items.map(event => <EventRow
              key={event.eventId}
              event={event}
              open={expanded === event.eventId}
              onToggle={() => setExpanded(expanded === event.eventId ? undefined : event.eventId)}
              onShowFlow={() => apply({ ...noFilters, correlationId: event.correlationId })}
              onFilterInstance={instanceId => apply({ ...filters, instanceId })}
            />)}
          </tbody>
        </table>
      </div>
      <nav className="events-pagination" aria-label="Event pages">
        <span>{state.result.totalCount} {state.result.totalCount === 1 ? 'event' : 'events'} · Page {page} of {totalPages}</span>
        <button type="button" className="button button--compact" disabled={page <= 1} onClick={() => goTo(page - 1)}>Previous</button>
        <button type="button" className="button button--compact" disabled={page >= totalPages} onClick={() => goTo(page + 1)}>Next</button>
      </nav>
    </>}
  </div>
}

type EventRowProps = {
  event: AuditEvent
  open: boolean
  onToggle: () => void
  onShowFlow: () => void
  onFilterInstance: (instanceId: string) => void
}

function EventRow({ event, open, onToggle, onShowFlow, onFilterInstance }: EventRowProps) {
  const outcome = outcomes[event.outcome]
  const hasDetails = event.previousState !== null || event.newState !== null || event.version !== null
  return <>
    <tr className={'events-row events-row--' + event.outcome.toLowerCase()}>
      <td><time className="mono" dateTime={event.occurredAt}>{utc.format(new Date(event.occurredAt))}</time></td>
      <td>{categories.find(category => category.value === event.category)?.label}</td>
      <td><strong className="mono">{event.action}</strong></td>
      <td>
        <span className={'status ' + outcome.tone}><Icon name={outcome.icon} size={12} />{outcome.label}</span>
        {event.reason && <small className="mono">{event.reason}</small>}
      </td>
      <td>{event.actorId ?? <span className="muted" title="System event or no signed-in user">—</span>}</td>
      <td>
        {event.instanceId ? <button type="button" className="text-button mono" aria-label={'Filter by instance ' + event.instanceId} title={event.instanceId} onClick={() => onFilterInstance(event.instanceId!)}>
          {event.instanceId.slice(0, 8)}
        </button> : '—'}
      </td>
      <td className="mono">{event.resourceId ?? '—'}</td>
      <td>
        <button type="button" className="text-button mono" aria-label={'Show flow ' + event.correlationId} title="Show every event of this request" onClick={onShowFlow}>
          {event.correlationId}
        </button>
      </td>
      <td>
        {hasDetails && <button type="button" className="button button--compact" aria-expanded={open} aria-label={(open ? 'Hide details of ' : 'Show details of ') + event.action} onClick={onToggle}>
          {open ? 'Hide' : 'Details'}
        </button>}
      </td>
    </tr>
    {open && <tr className="events-details">
      <td colSpan={9}>
        <dl>
          <div><dt>Previous state</dt><dd><pre>{formatState(event.previousState)}</pre></dd></div>
          <div><dt>New state</dt><dd><pre>{formatState(event.newState)}</pre></dd></div>
          <div><dt>Version</dt><dd className="mono">{event.version ?? '—'}</dd></div>
        </dl>
      </td>
    </tr>}
  </>
}

function formatState(state: string | null) {
  if (state === null) return '—'
  try {
    return JSON.stringify(JSON.parse(state), null, 2)
  } catch {
    return state
  }
}
