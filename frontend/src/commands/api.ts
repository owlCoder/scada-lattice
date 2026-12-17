import { commandPageSize } from './types'
import type { CommandApi, CommandHistoryPage, CommandSuccess, CommandTarget } from './types'

export type CommandFetch = (url: string, options?: RequestInit) => Promise<Response>

export class CommandRequestError extends Error {
  readonly status: number
  readonly code?: string
  readonly correlationId?: string

  constructor(message: string, status: number, code?: string, correlationId?: string) {
    super(message)
    this.name = 'CommandRequestError'
    this.status = status
    this.code = code
    this.correlationId = correlationId
  }

  get canRetry() {
    return this.status === 0 || this.status >= 500
  }

  get requiresRefresh() {
    return this.status === 409 && this.code !== 'IDEMPOTENCY_CONFLICT'
  }
}

const fallbackMessages: Record<number, string> = {
  400: 'The command request is invalid.',
  401: 'Sign in to access simulator commands.',
  403: 'You do not have permission to execute this command.',
  404: 'The project or simulator could not be found.',
  409: 'The command conflicts with the current simulator state.',
  422: 'The simulator refused the command.',
  503: 'The simulator is temporarily unavailable.',
}

type ErrorBody = {
  error?: {
    code?: string
    message?: string
    correlationId?: string
    details?: { domainCode?: string; reasonCode?: string }
  }
}

async function json<T>(response: Response): Promise<T> {
  const body: unknown = await response.json().catch(() => null)
  const correlationId = response.headers.get('X-Correlation-ID') ?? undefined
  if (!response.ok) {
    const error = (body as ErrorBody | null)?.error
    throw new CommandRequestError(
      (typeof error?.message === 'string' && error.message) || fallbackMessages[response.status]
        || 'The command service could not complete the request.',
      response.status, error?.details?.domainCode ?? error?.details?.reasonCode ?? error?.code,
      error?.correlationId ?? correlationId)
  }

  if (body === null || typeof body !== 'object') {
    throw new CommandRequestError('The command service returned an invalid response.', 502, undefined, correlationId)
  }
  return body as T
}

export function createHttpCommandApi(request: CommandFetch = (url, options) => fetch(url, options)): CommandApi {
  const projectPath = (id: string) => '/api/v1/projects/' + encodeURIComponent(id)
  const commandsPath = (projectId: string, instanceId: string) =>
    projectPath(projectId) + '/instances/' + encodeURIComponent(instanceId) + '/commands'

  return {
    async listTargets(projectId, signal) {
      const response = await json<CommandTarget[]>(await request(projectPath(projectId) + '/command-targets', { signal }))
      if (!Array.isArray(response) || response.some(target => !target || typeof target.instanceId !== 'string'
        || typeof target.name !== 'string' || !Number.isSafeInteger(target.stateVersion) || target.stateVersion < 1
        || (target.pumpEnabled !== null && typeof target.pumpEnabled !== 'boolean')
        || (target.levelPercent !== null && !Number.isFinite(target.levelPercent))
        || !Array.isArray(target.commands) || target.commands.some(command =>
          typeof command?.commandId !== 'string' || !Array.isArray(command.arguments)))) {
        throw new CommandRequestError('The command service returned invalid simulator targets.', 502)
      }
      return response
    },

    async listHistory(projectId, instanceId, page, signal) {
      const query = new URLSearchParams({ page: String(page), pageSize: String(commandPageSize) })
      const response = await json<CommandHistoryPage>(
        await request(commandsPath(projectId, instanceId) + '?' + query, { signal }))
      if (!Array.isArray(response.items) || !Number.isSafeInteger(response.totalCount)
        || !Number.isSafeInteger(response.page) || !Number.isSafeInteger(response.pageSize)
        || response.page < 1 || response.pageSize < 1 || response.totalCount < 0) {
        throw new CommandRequestError('The command service returned an invalid history page.', 502)
      }
      return response
    },

    async execute(projectId, instanceId, command) {
      let response: Response
      try {
        response = await request(commandsPath(projectId, instanceId), {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(command),
        })
      } catch {
        throw new CommandRequestError('The connection was lost. The command outcome is not yet known.', 0)
      }

      const result = await json<CommandSuccess>(response)
      if (result.outcome !== 'SUCCEEDED' || !result.commandExecutionId || !result.correlationId
        || !Number.isSafeInteger(result.stateVersion)) {
        throw new CommandRequestError('The server did not confirm the command outcome.', 502,
          undefined, response.headers.get('X-Correlation-ID') ?? undefined)
      }
      return result
    },
  }
}
