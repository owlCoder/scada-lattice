import { useEffect, useMemo, useState } from 'react'
import Icon from '../components/ui/Icon'
import Modal from '../components/ui/Modal'
import { listProjects, type ProjectSummary } from '../projects/api'
import { RegisterInstanceForm } from '../simulators/RegisterInstanceForm'
import { InstanceStatus } from './InstanceStatus'
import { LifecycleControls } from './LifecycleControls'
import { listSimulatorTypes } from './lifecycleApi'
import { needsConfirmation, stateLabels } from './lifecycle'
import { SimulationTime } from './SimulationTime'
import type { InstanceState, LifecycleOperation, ProcessInstance, SimulatorType } from './types'
import { useLifecycle, type LifecycleDeps } from './useLifecycle'
import './processes.css'

const states: InstanceState[] = ['READY', 'RUNNING', 'PAUSED', 'STOPPED', 'ERROR']
const confirmText: Partial<Record<LifecycleOperation, { title: string; detail: string; action: string }>> = {
  stop: {
    title: 'Stop the simulation?',
    detail: 'The model stops and keeps its last values. To run it again, reset it first.',
    action: 'Stop instance',
  },
  reset: {
    title: 'Reset to the initial state?',
    detail: 'The process returns to its initial parameters and the simulation time starts again at 0.',
    action: 'Reset instance',
  },
}

type ProjectsState = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'ready'; projects: ProjectSummary[] }

type Props = LifecycleDeps & {
  /** Name of the project opened in the dashboard, used to pick it from the real project list. */
  projectName?: string
  loadProjects?: (signal: AbortSignal) => Promise<ProjectSummary[]>
  loadTypes?: (signal: AbortSignal) => Promise<SimulatorType[]>
}

export default function ProcessesPage({ projectName, loadProjects = listProjects, loadTypes = listSimulatorTypes, ...deps }: Props) {
  const [projects, setProjects] = useState<ProjectsState>({ kind: 'loading' })
  const [projectsAttempt, setProjectsAttempt] = useState(0)
  const [chosenId, setChosenId] = useState('')
  const [adding, setAdding] = useState(false)
  const [registrations, setRegistrations] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    loadProjects(controller.signal).then(list => {
      if (!controller.signal.aborted) setProjects({ kind: 'ready', projects: list })
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) setProjects({ kind: 'error', message: error instanceof Error ? error.message : 'Could not load projects.' })
    })
    return () => controller.abort()
  }, [loadProjects, projectsAttempt])

  // Until the dashboard keeps the real project id, the opened project is found by its name.
  const opened = projects.kind === 'ready' ? projects.projects.find(project => project.name === projectName) : undefined
  const projectId = chosenId || opened?.projectId || ''

  return <div className="processes-page">
    <div className="page-heading">
      <div>
        <p className="overline">Simulator registry</p>
        <h1>Processes</h1>
        <p>Configure and control process simulation instances.</p>
      </div>
      <div className="heading-actions">
        <button className="button button--primary" disabled={!projectId} onClick={() => setAdding(true)}><Icon name="plus" /> Add process</button>
      </div>
    </div>
    {projects.kind === 'loading' && <div className="empty-state" role="status"><p>Loading projects…</p></div>}
    {projects.kind === 'error' && <div className="inline-error" role="alert">
      <Icon name="warning" /><span>{projects.message}</span>
      <button className="button button--compact" onClick={() => setProjectsAttempt(value => value + 1)}>Retry</button>
    </div>}
    {projects.kind === 'ready' && !opened && <div className="toolbar">
      <label className="field processes-project">
        <span>Project</span>
        <select value={chosenId} onChange={event => setChosenId(event.target.value)}>
          <option value="">Select a project</option>
          {projects.projects.map(project => <option key={project.projectId} value={project.projectId}>{project.name}</option>)}
        </select>
      </label>
    </div>}
    {projects.kind === 'ready' && !projectId && <div className="empty-state" role="status">
      <span className="empty-icon"><Icon name="layers" /></span>
      <h2>Select a project</h2>
      <p>Choose the project whose simulator instances you want to control.</p>
    </div>}
    {projectId && <ProjectProcesses key={projectId} projectId={projectId} registrations={registrations} loadTypes={loadTypes} {...deps} />}
    {projectId && <Modal open={adding} title="Add process" description="Register a simulator instance in this project." onClose={() => setAdding(false)}>
      <div className="sc02-simulators">
        <RegisterInstanceForm projectId={projectId} onRegistered={() => {
          setAdding(false)
          setRegistrations(value => value + 1)
        }} />
      </div>
    </Modal>}
  </div>
}

type ProjectProps = LifecycleDeps & {
  projectId: string
  /** Grows after every registration in the Add process dialog, so the list is loaded again. */
  registrations: number
  loadTypes: (signal: AbortSignal) => Promise<SimulatorType[]>
}

/** Everything below belongs to one project; a new project mounts a fresh copy, so nothing carries over. */
function ProjectProcesses({ projectId, registrations, loadTypes, ...deps }: ProjectProps) {
  const { state, pending, feedback, execute, reload, dismiss } = useLifecycle(projectId, deps)
  const [types, setTypes] = useState<SimulatorType[]>([])
  const [query, setQuery] = useState('')
  const [stateFilter, setStateFilter] = useState<InstanceState | ''>('')
  const [typeFilter, setTypeFilter] = useState('')
  const [confirming, setConfirming] = useState<{ instance: ProcessInstance; operation: LifecycleOperation }>()

  useEffect(() => {
    if (registrations) reload()
  }, [registrations, reload])

  useEffect(() => {
    const controller = new AbortController()
    // Without the type names the table shows the definition id; nothing else depends on them.
    loadTypes(controller.signal).then(list => {
      if (!controller.signal.aborted) setTypes(list)
    }).catch(() => undefined)
    return () => controller.abort()
  }, [loadTypes])

  useEffect(() => {
    if (feedback?.kind !== 'success') return
    const timer = setTimeout(dismiss, 4000)
    return () => clearTimeout(timer)
  }, [feedback, dismiss])

  const typeName = (definitionId: string) => types.find(type => type.definitionId === definitionId)?.name ?? definitionId
  const instances = useMemo(() => state.kind === 'ready' ? state.instances : [], [state])
  const shown = instances.filter(instance =>
    (!stateFilter || instance.state === stateFilter)
    && (!typeFilter || instance.definitionId === typeFilter)
    && (instance.name + ' ' + instance.instanceId).toLowerCase().includes(query.trim().toLowerCase()))

  function request(instance: ProcessInstance, operation: LifecycleOperation) {
    if (needsConfirmation(operation)) setConfirming({ instance, operation })
    else void execute(instance, operation)
  }

  const confirm = confirming && confirmText[confirming.operation]

  return <>
    <div className="toolbar processes-toolbar">
      <label className="search">
        <Icon name="search" />
        <input value={query} onChange={event => setQuery(event.target.value)} placeholder="Search processes..." aria-label="Search processes" />
      </label>
      <label className="processes-filter">
        <Icon name="filter" />
        <select value={stateFilter} onChange={event => setStateFilter(event.target.value as InstanceState | '')} aria-label="State">
          <option value="">State: All</option>
          {states.map(item => <option key={item} value={item}>State: {stateLabels[item]}</option>)}
        </select>
      </label>
      <label className="processes-filter">
        <select value={typeFilter} onChange={event => setTypeFilter(event.target.value)} aria-label="Type">
          <option value="">Type: All</option>
          {types.map(type => <option key={type.definitionId} value={type.definitionId}>Type: {type.name}</option>)}
        </select>
      </label>
      <span className="toolbar-count">{shown.length} {shown.length === 1 ? 'instance' : 'instances'}</span>
    </div>

    {feedback?.kind === 'error' && <div className="inline-error" role="alert">
      <Icon name="warning" />
      <span>{feedback.text}{feedback.correlationId && <> Reference: <span className="mono">{feedback.correlationId}</span></>}</span>
      <button className="icon-button processes-dismiss" aria-label="Dismiss" onClick={dismiss}><Icon name="close" /></button>
    </div>}

    {state.kind === 'loading' && <div className="empty-state" role="status"><p>Loading instances…</p></div>}
    {state.kind === 'error' && <div className="inline-error" role="alert">
      <Icon name="warning" /><span>{state.message}</span>
      <button className="button button--compact" onClick={reload}>Retry</button>
    </div>}
    {state.kind === 'ready' && instances.length === 0 && <div className="empty-state" role="status">
      <span className="empty-icon"><Icon name="layers" /></span>
      <h2>No simulator instances yet</h2>
      <p>Add a process to register a simulator in this project.</p>
    </div>}
    {state.kind === 'ready' && instances.length > 0 && shown.length === 0 && <div className="empty-state" role="status">
      <h2>No instances match these filters</h2>
      <p>Change the search or the filters.</p>
    </div>}
    {shown.length > 0 && <div className="table-card">
      <table aria-label="Simulator instances">
        <thead>
          <tr><th>Instance</th><th>Type</th><th>State</th><th>Simulation time</th><th>Controls</th></tr>
        </thead>
        <tbody>
          {shown.map(instance => <tr key={instance.instanceId}>
            <td>
              <strong>{instance.name}</strong>
              <small className="mono" title={instance.instanceId}>{instance.instanceId.slice(0, 8)}</small>
            </td>
            <td>{typeName(instance.definitionId)}</td>
            <td>
              <InstanceStatus state={instance.state} />
              <small>Version {instance.stateVersion}</small>
            </td>
            <td><SimulationTime seconds={instance.simulatedAtSeconds} /></td>
            <td>
              <LifecycleControls
                instance={instance}
                busy={!!pending}
                pending={pending?.instanceId === instance.instanceId ? pending.operation : undefined}
                onRun={operation => request(instance, operation)}
              />
            </td>
          </tr>)}
        </tbody>
      </table>
    </div>}

    {feedback?.kind === 'success' && <div className="toast" role="status">
      <Icon name="check" />
      <div><strong>Done</strong><small>{feedback.text}</small></div>
    </div>}

    <Modal open={!!confirm} title={confirm?.title ?? ''} description={confirming?.instance.name} onClose={() => setConfirming(undefined)}>
      {confirm && confirming && <>
        <div className="confirm-summary">
          <Icon name="warning" />
          <div>
            <strong>{confirming.instance.name} · {confirming.instance.state}</strong>
            <p>{confirm.detail}</p>
          </div>
        </div>
        <div className="modal-actions">
          <button className="button button--secondary" onClick={() => setConfirming(undefined)}>Cancel</button>
          <button className="button button--danger" onClick={() => {
            const { instance, operation } = confirming
            setConfirming(undefined)
            void execute(instance, operation)
          }}>{confirm.action}</button>
        </div>
      </>}
    </Modal>

  </>
}