import { CreateProjectForm } from './projects/CreateProjectForm'
import { ProjectDialog } from './projects/ProjectDialog'
import { ProjectHistory } from './projects/ProjectHistory'
import { useEffect, useState } from 'react'
import { listProjects, type ProjectSummary } from './projects/api'
import './App.css'

const date = new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeZone: 'UTC' })
type ListState = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'ready'; projects: ProjectSummary[] }

export default function App() {
  const [state, setState] = useState<ListState>({ kind: 'loading' })
  const [attempt, retry] = useState(0)
  const [panel, setPanel] = useState<{ kind: 'create' } | { kind: 'copy'; source: ProjectSummary } | { kind: 'details'; id: string }>()
  const [notice, setNotice] = useState('')
  const [query, search] = useState('')
  const [order, sort] = useState('modified')

  useEffect(() => {
    const controller = new AbortController()
    listProjects(controller.signal).then(projects => {
      if (!controller.signal.aborted) setState({ kind: 'ready', projects })
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) setState({ kind: 'error', message: error instanceof Error ? error.message : 'Could not load projects.' })
    })
    return () => controller.abort()
  }, [attempt])

  const visible = state.kind === 'ready' ? state.projects.filter(p =>
    p.name.toLowerCase().includes(query.trim().toLowerCase())
  ).sort((a, b) => order === 'name' ? a.name.localeCompare(b.name) : Date.parse(b.updatedAt) - Date.parse(a.updatedAt)) : []

  return <>
    <header><strong><span className="brand-icon" aria-hidden="true">▥</span> SCADA<span>Lattice</span></strong><span className="current">Projects</span></header>
    <main>
      <div className="page-heading"><h1>Projects</h1><button className="primary" onClick={() => setPanel({ kind: 'create' })}>+ New project</button></div><p>Your industrial processes, connected in one place.</p>
      {notice && <p role="status">{notice}</p>}
      <section className="metrics" aria-label="Workspace overview">
        {['Total projects', 'Running instances', 'Active alarms', 'Events today'].map((label, index) =>
          <div className="metric" key={label}><span className={'icon i' + index} aria-hidden="true">{['▦','∿','△','◇'][index]}</span><div>{label}<b>{index === 0 && state.kind === 'ready' ? state.projects.length.toString().padStart(2, '0') : '—'}</b><small>{index === 0 ? 'Across your workspace' : 'Data unavailable'}</small></div></div>)}
      </section>
      <div className="toolbar"><input type="search" aria-label="Search projects by name" placeholder="Search projects…" value={query} onChange={e => search(e.target.value)} />
        <label>Sort: <select value={order} onChange={e => sort(e.target.value)}><option value="modified">Last modified</option><option value="name">Name</option></select></label>
        <small aria-live="polite">{state.kind === 'ready' && visible.length + (visible.length === 1 ? ' project' : ' projects')}</small>
      </div>
      {state.kind === 'loading' && <p role="status">Loading projects…</p>}
      {state.kind === 'error' && <div role="alert"><p>{state.message}</p><button onClick={() => { setState({ kind: 'loading' }); retry(attempt + 1) }}>Retry</button></div>}
      {state.kind === 'ready' && !visible.length && <p role="status">{state.projects.length ? 'No projects match your search.' : 'No projects yet.'}</p>}
      <section className="grid" aria-label="Projects">{visible.map(p => <article key={p.projectId}>
        <div className="card-actions"><div className="status"><span className="icon" aria-hidden="true">∿</span>{p.status}</div><button aria-label={'Copy ' + p.name} onClick={() => setPanel({ kind: 'copy', source: p })}>Copy</button></div><h2><button className="project-link" onClick={() => setPanel({ kind: 'details', id: p.projectId })}>{p.name}</button></h2>
        <p>Created <time dateTime={p.createdAt}>{date.format(new Date(p.createdAt))}</time></p>
        <footer><span>Config v{p.configVersion}</span><span>Updated {date.format(new Date(p.updatedAt))}</span></footer>
      </article>)}</section>
      {panel && <ProjectDialog title={panel.kind === 'create' ? 'New project' : panel.kind === 'copy' ? 'Copy ' + panel.source.name : 'Project details'} onClose={() => setPanel(undefined)}>
        {panel.kind !== 'details' ? <CreateProjectForm source={panel.kind === 'copy' ? panel.source : undefined} onRefresh={() => retry(n => n + 1)} onCreated={result => {
          setNotice((result.status === 'COPIED' ? 'Project copied · ' : 'Project created · ') + result.projectId + ' · Version ' + result.configVersion)
          search('')
          retry(n => n + 1)
          setPanel(result.status === 'COPIED' ? undefined : { kind: 'details', id: result.projectId })
        }} /> : <ProjectHistory key={panel.id} id={panel.id} />}
      </ProjectDialog>}
    </main>
  </>
}


