import type { InstanceState, LifecycleOperation } from './types'

/**
 * Allowed transitions, the same table as SimulatorInstance.GetNextState on the backend.
 * The UI uses it only to enable buttons: the server checks every request again and answers 409.
 */
const allowed: Record<InstanceState, readonly LifecycleOperation[]> = {
  CREATED: [],
  READY: ['start'],
  RUNNING: ['pause', 'stop'],
  PAUSED: ['resume', 'stop', 'reset'],
  STOPPED: ['reset'],
  ERROR: ['reset'],
}

export function canRun(state: InstanceState, operation: LifecycleOperation) {
  return allowed[state]?.includes(operation) ?? false
}

/** Stop and Reset lose the running process or its state, so they ask first (specification 8.2). */
export function needsConfirmation(operation: LifecycleOperation) {
  return operation === 'stop' || operation === 'reset'
}

export const operationLabels: Record<LifecycleOperation, string> = {
  start: 'Start',
  pause: 'Pause',
  resume: 'Resume',
  stop: 'Stop',
  reset: 'Reset',
}

export const stateLabels: Record<InstanceState, string> = {
  CREATED: 'Created',
  READY: 'Ready',
  RUNNING: 'Running',
  PAUSED: 'Paused',
  STOPPED: 'Stopped',
  ERROR: 'Error',
}

/** Simulation time as HH:MM:SS. Hours keep counting past 24, because this is not a time of day. */
export function formatSimulationTime(seconds: number) {
  const total = Math.max(0, Math.floor(seconds))
  const hours = Math.floor(total / 3600)
  const minutes = Math.floor((total % 3600) / 60)
  const rest = total % 60
  return [hours, minutes, rest].map(part => String(part).padStart(2, '0')).join(':')
}