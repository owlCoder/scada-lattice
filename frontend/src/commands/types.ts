export type CommandValue = boolean | number

export type CommandArgument = {
  name: string
  type: 'boolean' | 'integer' | 'float'
  minimum: number | null
  maximum: number | null
}

export type CommandDescriptor = {
  commandId: string
  arguments: CommandArgument[]
}

export type CommandTarget = {
  instanceId: string
  name: string
  state: 'CREATED' | 'READY' | 'RUNNING' | 'PAUSED' | 'STOPPED' | 'ERROR'
  stateVersion: number
  pumpEnabled: boolean | null
  levelPercent: number | null
  commands: CommandDescriptor[]
}

export type CommandRequest = {
  commandId: string
  args: Record<string, CommandValue>
  expectedStateVersion: number
  idempotencyKey: string
}

export type CommandSuccess = {
  commandExecutionId: string
  outcome: 'SUCCEEDED'
  stateVersion: number
  correlationId: string
}

export type CommandExecution = {
  commandExecutionId: string
  commandId: string
  args: Record<string, CommandValue>
  actorId: string
  outcome: 'SUCCEEDED' | 'REJECTED' | 'FAILED'
  reasonCode: string | null
  reason: string | null
  expectedStateVersion: number
  resultingStateVersion: number | null
  correlationId: string
  receivedAt: string
  completedAt: string | null
}

export type CommandHistoryPage = {
  items: CommandExecution[]
  page: number
  pageSize: number
  totalCount: number
}

export interface CommandApi {
  listTargets(projectId: string, signal: AbortSignal): Promise<CommandTarget[]>
  listHistory(projectId: string, instanceId: string, page: number, signal: AbortSignal): Promise<CommandHistoryPage>
  execute(projectId: string, instanceId: string, command: CommandRequest): Promise<CommandSuccess>
}

export const commandPageSize = 10
