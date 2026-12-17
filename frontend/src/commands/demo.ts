import { CommandRequestError } from './api'
import { commandPageSize } from './types'
import type { CommandApi, CommandDescriptor, CommandExecution, CommandSuccess, CommandTarget } from './types'

export const demoProjectId = '00000000-0006-4000-8000-000000000001'
export type DemoRole = 'operator' | 'viewer'

const pump: CommandDescriptor = {
  commandId: 'set_pump',
  arguments: [{ name: 'enabled', type: 'boolean', minimum: null, maximum: null }],
}

type DemoInstance = {
  target: CommandTarget
  history: CommandExecution[]
  requests: Map<string, { fingerprint: string; result: CommandSuccess | CommandRequestError }>
}

export function createCommandDemo(): Record<DemoRole, CommandApi> {
  const projects = new Map<string, DemoInstance[]>()

  function getProject(projectId: string): DemoInstance[] {
    const existing = projects.get(projectId)
    if (existing) return existing

    const initial = [40, 100].map((levelPercent, index): DemoInstance => ({
      target: {
        instanceId: index === 0
          ? '00000000-0006-4000-8000-000000000002'
          : '00000000-0006-4000-8000-000000000003',
        name: index === 0 ? 'Tank A' : 'Tank B',
        state: 'RUNNING',
        stateVersion: 1,
        pumpEnabled: false,
        levelPercent,
        commands: [pump],
      },
      history: [],
      requests: new Map(),
    }))
    projects.set(projectId, initial)
    return initial
  }

  function find(projectId: string, instanceId: string, correlationId?: string) {
    const instance = getProject(projectId).find(({ target }) => target.instanceId === instanceId)
    if (!instance) throw new CommandRequestError('The simulator was not found.', 404, 'NOT_FOUND', correlationId)
    return instance
  }

  function api(role: DemoRole): CommandApi {
    return {
      async listTargets(projectId, signal) {
        signal.throwIfAborted()
        return getProject(projectId).map(({ target }) => ({ ...target }))
      },

      async listHistory(projectId, instanceId, page, signal) {
        signal.throwIfAborted()
        const { history } = find(projectId, instanceId)
        const start = (page - 1) * commandPageSize
        return { items: history.slice(start, start + commandPageSize), page, pageSize: commandPageSize,
          totalCount: history.length }
      },

      async execute(projectId, instanceId, command) {
        const correlationId = crypto.randomUUID()
        if (role === 'viewer') {
          throw new CommandRequestError('You do not have permission to perform this operation.', 403,
            'FORBIDDEN', correlationId)
        }

        const instance = find(projectId, instanceId, correlationId)
        const { target, history, requests } = instance
        const { commandId, args, expectedStateVersion, idempotencyKey } = command
        if (commandId !== pump.commandId || Object.keys(args).length !== 1 || typeof args.enabled !== 'boolean') {
          throw new CommandRequestError('Set pump requires a Boolean enabled argument.', 400,
            'COMMAND_ARGS_INVALID', correlationId)
        }

        const fingerprint = JSON.stringify([commandId, args.enabled, expectedStateVersion])
        const previous = requests.get(idempotencyKey)
        if (previous) {
          if (previous.fingerprint !== fingerprint) {
            throw new CommandRequestError('The idempotency key was used for a different request.', 409,
              'IDEMPOTENCY_CONFLICT', correlationId)
          }
          if (previous.result instanceof CommandRequestError) {
            throw new CommandRequestError(previous.result.message, previous.result.status, previous.result.code, correlationId)
          }
          return { ...previous.result, correlationId }
        }

        let refusal: CommandRequestError | undefined
        if (expectedStateVersion !== target.stateVersion) {
          refusal = new CommandRequestError('The instance state has changed. Reload it and try again.', 409,
            'STATE_VERSION_CONFLICT', correlationId)
        } else if (args.enabled && target.levelPercent === 100) {
          refusal = new CommandRequestError('The pump cannot be started while the tank is full.', 422,
            'INTERLOCK_ACTIVE', correlationId)
        } else {
          instance.target = { ...target, pumpEnabled: args.enabled, stateVersion: target.stateVersion + 1 }
        }

        const commandExecutionId = crypto.randomUUID()
        const now = new Date().toISOString()
        const stateVersion = instance.target.stateVersion
        history.unshift({
          commandExecutionId, commandId, args, actorId: 'sc06-demo-operator',
          outcome: refusal ? 'REJECTED' : 'SUCCEEDED', reasonCode: refusal?.code ?? null,
          reason: refusal?.message ?? null, expectedStateVersion, resultingStateVersion: refusal ? null : stateVersion,
          correlationId, receivedAt: now, completedAt: now,
        })

        const result: CommandSuccess = { commandExecutionId, outcome: 'SUCCEEDED', stateVersion, correlationId }
        requests.set(idempotencyKey, { fingerprint, result: refusal ?? result })
        if (refusal) throw refusal
        return result
      },
    }
  }

  return { operator: api('operator'), viewer: api('viewer') }
}
