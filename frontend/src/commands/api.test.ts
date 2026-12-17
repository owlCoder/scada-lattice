import { describe, expect, it, vi } from 'vitest'
import { createHttpCommandApi } from './api'
import type { CommandFetch } from './api'

const request = {
  commandId: 'set_pump',
  args: { enabled: true },
  expectedStateVersion: 1,
  idempotencyKey: 'start-001',
}

function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

describe('SC-06 HTTP contract', () => {
  it('calls the project targets, history and command endpoints', async () => {
    const fetcher = vi.fn<CommandFetch>()
      .mockResolvedValueOnce(jsonResponse([]))
      .mockResolvedValueOnce(jsonResponse({ items: [], page: 2, pageSize: 10, totalCount: 12 }))
      .mockResolvedValueOnce(jsonResponse({
        outcome: 'SUCCEEDED', commandExecutionId: 'exec-1', correlationId: 'correlation-1', stateVersion: 2,
      }))
    const api = createHttpCommandApi(fetcher)
    const signal = new AbortController().signal
    await api.listTargets('p/a', signal)
    await api.listHistory('p/a', 'tank A', 2, signal)
    await api.execute('p/a', 'tank A', request)
    expect(fetcher.mock.calls).toEqual([
      ['/api/v1/projects/p%2Fa/command-targets', { signal }],
      ['/api/v1/projects/p%2Fa/instances/tank%20A/commands?page=2&pageSize=10', { signal }],
      ['/api/v1/projects/p%2Fa/instances/tank%20A/commands', {
        method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(request),
      }],
    ])
  })

  it('retains the server reason and correlation identifier for rejected commands', async () => {
    const api = createHttpCommandApi(vi.fn<CommandFetch>().mockResolvedValue(jsonResponse({
      error: {
        code: 'DOMAIN_RULE', message: 'Tank is full.', correlationId: 'correlation-2',
        details: { domainCode: 'INTERLOCK_ACTIVE' },
      },
    }, 422)))
    await expect(api.execute('p', 'tank', request)).rejects.toMatchObject({
      message: 'Tank is full.', status: 422, code: 'INTERLOCK_ACTIVE', correlationId: 'correlation-2', canRetry: false,
    })
  })

  it('allows the same request to be retried if the network cannot confirm delivery', async () => {
    const api = createHttpCommandApi(vi.fn<CommandFetch>().mockRejectedValue(new TypeError('network disconnected')))
    await expect(api.execute('p', 'tank', request)).rejects.toMatchObject({
      status: 0, canRetry: true,
    })
  })

  it('reports an unexpected success body as uncertain rather than confirming execution', async () => {
    const api = createHttpCommandApi(vi.fn<CommandFetch>().mockResolvedValue(jsonResponse({ outcome: 'REJECTED' })))
    await expect(api.execute('p', 'tank', request)).rejects.toMatchObject({
      status: 502, canRetry: true,
    })
  })
})
