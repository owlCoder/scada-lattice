/** Lifecycle states as the server sends them (SimulatorResponseMapper.Token). */
export type InstanceState = 'CREATED' | 'READY' | 'RUNNING' | 'PAUSED' | 'STOPPED' | 'ERROR'

/** The five lifecycle operations of POST /api/v1/instances/{id}/{operation}. */
export type LifecycleOperation = 'start' | 'pause' | 'resume' | 'stop' | 'reset'

/** One row of the Processes table, from GET /api/v1/simulators/instances (SC-02). */
export type ProcessInstance = {
  instanceId: string
  projectId: string
  definitionId: string
  name: string
  state: InstanceState
  stateVersion: number
  parameters: Record<string, number>
  /** Not in the SC-02 list response yet; shown when the server starts sending it. */
  simulatedAtSeconds?: number
}

/** Body of a successful lifecycle response (LifecycleResponse on the backend). */
export type LifecycleResult = {
  instanceId: string
  state: InstanceState
  stateVersion: number
  simulatedAtSeconds: number
}

export type SimulatorType = { definitionId: string; name: string }