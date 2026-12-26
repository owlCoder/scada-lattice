import { useEffect, useState } from 'react'
import { listInstances, removeInstance, SimulatorRequestError } from './api'
import { RegisterInstanceForm } from './RegisterInstanceForm'
import type { SimulatorInstance } from './types'
import './simulators.css'

type Props = { projectId: string; projectName: string; onChanged?: () => void }

export function ProjectSimulators({ projectId, projectName, onChanged }: Props) {
  const [instances, setInstances] = useState<SimulatorInstance[]>()
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [removing, setRemoving] = useState('')
  const [removeError, setRemoveError] = useState('')

  useEffect(() => {
    const controller = new AbortController()
    listInstances(projectId, controller.signal).then(result => {
      if (!controller.signal.aborted) setInstances(result)
    }).catch(error => {
      if (!controller.signal.aborted) setLoadError(error instanceof Error ? error.message : 'Could not load instances.')
    })
    return () => controller.abort()
  }, [projectId, attempt])

  // The list and the project's config version both change after register / remove.
  function changed() {
    setAttempt(value => value + 1)
    onChanged?.()
  }

  async function remove(instanceId: string) {
    setRemoving(instanceId)
    setRemoveError('')
    try {
      await removeInstance(projectId, instanceId)
      changed()
    } catch (error) {
      if (error instanceof SimulatorRequestError) {
        setRemoveError(error.message + (error.correlationId ? ' Reference: ' + error.correlationId : ''))
      } else {
        setRemoveError('Could not remove the instance. Try again.')
      }
    } finally {
      setRemoving('')
    }
  }

  return <div className="sc02-simulators">
    <h3>Instances</h3>
    {loadError && <div role="alert"><p>{loadError}</p><button onClick={() => {
      setLoadError('')
      setAttempt(value => value + 1)
    }}>Retry</button></div>}
    {!loadError && !instances && <p role="status">Loading instances…</p>}
    {instances && !instances.length && <p role="status">{projectName} has no simulator instances yet.</p>}
    {instances && instances.length > 0 && <ul aria-label={'Simulator instances of ' + projectName}>
      {instances.map(instance => <li key={instance.instanceId}>
        <div className="card-actions">
          <strong>{instance.name}</strong>
          <button aria-label={'Remove ' + instance.name} disabled={!!removing} onClick={() => remove(instance.instanceId)}>
            {removing === instance.instanceId ? 'Removing…' : 'Remove'}
          </button>
        </div>
        <small>{instance.definitionId} · {instance.state}</small>
        <small>{Object.entries(instance.parameters).map(([key, value]) => key + ' = ' + value).join(', ')}</small>
      </li>)}
    </ul>}
    {removeError && <p role="alert">{removeError}</p>}
    <h3>Register instance</h3>
    <RegisterInstanceForm projectId={projectId} onRegistered={changed} />
  </div>
}