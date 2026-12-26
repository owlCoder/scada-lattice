import { useCallback, useEffect, useRef, useState } from 'react'
import { LifecycleRequestError, listProcesses, runLifecycle } from './lifecycleApi'
import { operationLabels } from './lifecycle'
import type { LifecycleOperation, LifecycleResult, ProcessInstance } from './types'

export type ListState =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'ready'; instances: ProcessInstance[] }

export type Feedback = { kind: 'success' | 'error'; text: string; correlationId?: string }

export type LifecycleDeps = {
  list?: (projectId: string, signal: AbortSignal) => Promise<ProcessInstance[]>
  run?: (projectId: string, instanceId: string, operation: LifecycleOperation, expectedStateVersion: number, signal: AbortSignal) => Promise<LifecycleResult>
  /** How often the list is refreshed while an instance is running. 0 turns polling off. */
  pollMs?: number
}

/**
 * Simulation time is only known when the server sends it. A value from an earlier answer is kept
 * while the instance is not running (its clock is frozen then), but never shown as current while it runs.
 */
function withKnownTime(next: ProcessInstance, previous?: ProcessInstance): ProcessInstance {
  if (next.simulatedAtSeconds !== undefined || next.state === 'RUNNING') return next
  if (previous?.simulatedAtSeconds !== undefined && previous.stateVersion === next.stateVersion) {
    return { ...next, simulatedAtSeconds: previous.simulatedAtSeconds }
  }
  // Registration and reset start the clock at zero (SimulatorInstance on the backend).
  return next.state === 'READY' ? { ...next, simulatedAtSeconds: 0 } : next
}

const messageOf = (error: unknown) => error instanceof Error && error.message ? error.message : 'Could not load instances.'

/**
 * Mount it once per project (ProcessesPage uses key={projectId}), so nothing of one project is shown in another.
 * State of the Processes table for one project: loading, polling while something runs, and running
 * lifecycle operations one at a time. Nothing is shown as done before the server confirms it.
 */
export function useLifecycle(projectId: string, { list = listProcesses, run = runLifecycle, pollMs = 2000 }: LifecycleDeps = {}) {
  const [state, setState] = useState<ListState>({ kind: 'loading' })
  const [pending, setPending] = useState<{ instanceId: string; operation: LifecycleOperation }>()
  const [feedback, setFeedback] = useState<Feedback>()
  const [attempt, setAttempt] = useState(0)
  const instancesRef = useRef<ProcessInstance[]>([])
  const serverSendsTime = useRef(false)
  // One controller per project: changing the project aborts its list request and any running operation.
  const projectController = useRef<AbortController | undefined>(undefined)

  const apply = useCallback((instances: ProcessInstance[]) => {
    serverSendsTime.current = instances.some(item => item.simulatedAtSeconds !== undefined)
    const previous = new Map(instancesRef.current.map(item => [item.instanceId, item]))
    const merged = instances.map(item => withKnownTime(item, previous.get(item.instanceId)))
    instancesRef.current = merged
    setState({ kind: 'ready', instances: merged })
  }, [])

  const refresh = useCallback(async (signal: AbortSignal) => {
    const instances = await list(projectId, signal)
    if (!signal.aborted) apply(instances)
  }, [apply, list, projectId])

  useEffect(() => {
    const controller = new AbortController()
    projectController.current = controller
    refresh(controller.signal).catch(error => {
      if (!controller.signal.aborted) setState({ kind: 'error', message: messageOf(error) })
    })
    return () => controller.abort()
  }, [refresh, attempt])

  const running = state.kind === 'ready' && state.instances.some(item => item.state === 'RUNNING')
  useEffect(() => {
    if (!running || !pollMs || pending) return
    const timer = setInterval(() => {
      const signal = projectController.current?.signal
      // A failed background refresh keeps the last list; the next tick tries again.
      if (signal && !signal.aborted) refresh(signal).catch(() => undefined)
    }, pollMs)
    return () => clearInterval(timer)
  }, [running, pollMs, pending, refresh])

  const execute = useCallback(async (instance: ProcessInstance, operation: LifecycleOperation) => {
    const signal = projectController.current?.signal
    if (!signal || signal.aborted || pending) return
    setPending({ instanceId: instance.instanceId, operation })
    setFeedback(undefined)
    try {
      const result = await run(projectId, instance.instanceId, operation, instance.stateVersion, signal)
      if (signal.aborted) return
      const updated = instancesRef.current.map(item => item.instanceId !== result.instanceId ? item : {
        ...item,
        state: result.state,
        stateVersion: result.stateVersion,
        // While it runs, the time from this answer would be old in a second: only a list that sends it is shown.
        simulatedAtSeconds: result.state === 'RUNNING' && !serverSendsTime.current ? undefined : result.simulatedAtSeconds,
      })
      instancesRef.current = updated
      setState({ kind: 'ready', instances: updated })
      setFeedback({ kind: 'success', text: operationLabels[operation] + ': ' + instance.name + ' is now ' + result.state + '.' })
    } catch (error) {
      if (signal.aborted) return
      if (error instanceof LifecycleRequestError) {
        setFeedback({ kind: 'error', text: operationLabels[operation] + ' ' + instance.name + ': ' + error.message, correlationId: error.correlationId })
        // After a conflict or a missing instance the list on screen is out of date.
        if (error.status === 409 || error.status === 404) await refresh(signal).catch(() => undefined)
      } else {
        // The request may or may not have reached the server. Show the real state instead of retrying blindly.
        setFeedback({ kind: 'error', text: 'Could not confirm whether ' + instance.name + ' changed. The current state was reloaded.' })
        await refresh(signal).catch(() => undefined)
      }
    } finally {
      if (!signal.aborted) setPending(undefined)
    }
  }, [pending, projectId, refresh, run])

  const reload = useCallback(() => {
    setState({ kind: 'loading' })
    setAttempt(value => value + 1)
  }, [])
  const dismiss = useCallback(() => setFeedback(undefined), [])
  return { state, pending, feedback, execute, reload, dismiss }
}