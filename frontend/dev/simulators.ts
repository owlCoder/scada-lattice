import { randomUUID } from 'node:crypto'
import type { IncomingMessage, ServerResponse } from 'node:http'
import type { SimulatorDefinition, SimulatorInstance } from '../src/simulators/types.ts'

const base = '/api/v1/simulators'
const lifecycleBase = '/api/v1/instances/'

// SC-03 lifecycle rules, the same table as SimulatorInstance.GetNextState on the backend.
const transitions: Record<string, Partial<Record<string, string>>> = {
  start: { READY: 'RUNNING' },
  pause: { RUNNING: 'PAUSED' },
  resume: { PAUSED: 'RUNNING' },
  stop: { RUNNING: 'STOPPED', PAUSED: 'STOPPED' },
  reset: { PAUSED: 'READY', STOPPED: 'READY', ERROR: 'READY' },
}

type DemoInstance = SimulatorInstance & { simulatedAtSeconds: number; runningSince?: number }

// Ordered by definition id, as the backend catalog returns them.
export const demoDefinitions: SimulatorDefinition[] = [{
  definitionId: 'conveyor-model',
  name: 'Transportna traka',
  schemaVersion: '1.0',
  parameters: { lengthM: 10, speedMPerS: 0.5, itemSpacingM: 2 },
  tags: [
    { id: 'speed', type: 'float', access: 'readwrite', unit: 'm/s', min: 0, max: 5 },
    { id: 'running', type: 'boolean', access: 'readwrite', unit: null, min: null, max: null },
    { id: 'items_delivered', type: 'integer', access: 'read', unit: null, min: 0, max: null },
  ],
  commands: [
    { id: 'set_running', args: { running: 'boolean' } },
    { id: 'set_speed', args: { speed: 'float' } },
  ],
}, {
  definitionId: 'tank-model',
  name: 'Rezervoar sa pumpom',
  schemaVersion: '1.0',
  parameters: { capacityM3: 10, initialM3: 4, inflowM3PerS: 0.1, outflowM3PerS: 0.05 },
  tags: [
    { id: 'level', type: 'float', access: 'read', unit: '%', min: 0, max: 100 },
    { id: 'pump_enabled', type: 'boolean', access: 'readwrite', unit: null, min: null, max: null },
  ],
  commands: [{ id: 'set_pump', args: { enabled: 'boolean' } }],
}]

// The same parameter rules as the models on the backend. Each returns the first rejected parameter.
const rejectedParameter: Record<string, (p: Record<string, number>) => string | undefined> = {
  'tank-model': p => {
    if (p.capacityM3 <= 0) return 'capacityM3'
    if (p.initialM3 < 0 || p.initialM3 > p.capacityM3) return 'initialM3'
    if (p.inflowM3PerS < 0) return 'inflowM3PerS'
    if (p.outflowM3PerS < 0) return 'outflowM3PerS'
    return undefined
  },
  'conveyor-model': p => {
    if (p.lengthM <= 0) return 'lengthM'
    if (p.speedMPerS < 0 || p.speedMPerS > 5) return 'speedMPerS'
    if (p.itemSpacingM <= 0) return 'itemSpacingM'
    return undefined
  },
}

type Reply = { status: number; body: unknown }

function reject(status: number, code: string, details: Record<string, unknown> = {}): Reply {
  return { status, body: { error: { code, message: 'Demo server: ' + code, correlationId: randomUUID(), details } } }
}

function invalid(field: string) {
  return reject(400, 'VALIDATION_ERROR', { domainCode: 'INSTANCE_INVALID', field })
}

// In-memory stand-in for the SC-02 backend. Returns handle(method, url, body).
export function createDemoSimulators(now: () => number = Date.now) {
  const instances: DemoInstance[] = []
  // One counter for all projects is enough for the demo; the demo project cards are not updated.
  let configVersion = 1

  function register(body: unknown): Reply {
    const input = (body ?? {}) as Record<string, unknown>
    if (input.schemaVersion !== '1.0') return reject(422, 'DOMAIN_RULE', { domainCode: 'UNSUPPORTED_SCHEMA_VERSION' })
    const definition = demoDefinitions.find(item => item.definitionId === input.definitionId)
    if (!definition) return reject(422, 'DOMAIN_RULE', { domainCode: 'UNKNOWN_SIMULATOR_DEFINITION' })
    const projectId = input.projectId
    if (typeof projectId !== 'string' || !projectId) return reject(400, 'VALIDATION_ERROR')
    const name = typeof input.name === 'string' ? input.name.trim() : ''
    if (!name || name.length > 64) return invalid('name')
    if (!input.parameters || typeof input.parameters !== 'object' || Array.isArray(input.parameters)) return invalid('parameters')
    const parameters = input.parameters as Record<string, number>
    const extra = Object.keys(parameters).find(key => !(key in definition.parameters))
    if (extra) return invalid('parameters.' + extra)
    for (const key of Object.keys(definition.parameters)) {
      // Number.isFinite is false for a missing value, text, NaN and Infinity.
      if (!Number.isFinite(parameters[key])) return invalid('parameters.' + key)
    }
    const rejected = rejectedParameter[definition.definitionId]?.(parameters)
    if (rejected) return invalid('parameters.' + rejected)
    if (instances.some(item => item.projectId === projectId && item.name === name)) {
      return reject(409, 'CONFLICT', { domainCode: 'DUPLICATE_INSTANCE_NAME' })
    }
    const instance: DemoInstance = {
      instanceId: randomUUID(), projectId, definitionId: definition.definitionId, name, state: 'READY', stateVersion: 1, parameters, simulatedAtSeconds: 0,
    }
    instances.push(instance)
    configVersion += 1
    return { status: 201, body: { instanceId: instance.instanceId, state: 'READY', stateVersion: 1, projectConfigVersion: configVersion, tags: definition.tags } }
  }

  function remove(instanceId: string, projectId: string | null): Reply {
    const index = instances.findIndex(item => item.instanceId === instanceId && item.projectId === projectId)
    if (index < 0) return reject(404, 'NOT_FOUND', { domainCode: 'INSTANCE_NOT_FOUND' })
    const [removed] = instances.splice(index, 1)
    const definition = demoDefinitions.find(item => item.definitionId === removed.definitionId)
    configVersion += 1
    return { status: 200, body: { instanceId, projectConfigVersion: configVersion, removedTagCount: definition?.tags.length ?? 0 } }
  }

  // Simulation time grows only while the instance runs, one simulated second per real second.
  function simulatedAt(instance: DemoInstance) {
    const running = instance.runningSince === undefined ? 0 : (now() - instance.runningSince) / 1000
    return instance.simulatedAtSeconds + running
  }

  // What the list endpoint returns: the stored fields and the current simulation time.
  function view(instance: DemoInstance) {
    const { runningSince, ...shown } = instance
    void runningSince
    return { ...shown, simulatedAtSeconds: simulatedAt(instance) }
  }

  function lifecycle(instanceId: string, operation: string, projectId: string | null, body: unknown): Reply {
    const next = transitions[operation]
    if (!next) return reject(404, 'NOT_FOUND')
    const expected = (body as { expectedStateVersion?: unknown } | undefined)?.expectedStateVersion
    if (!Number.isInteger(expected) || (expected as number) < 1) return invalid('expectedStateVersion')
    const instance = instances.find(item => item.instanceId === instanceId && item.projectId === projectId)
    if (!instance) return reject(404, 'NOT_FOUND', { domainCode: 'INSTANCE_NOT_FOUND' })
    if (instance.stateVersion !== expected) {
      return reject(409, 'CONFLICT', { domainCode: 'STATE_VERSION_CONFLICT', expectedStateVersion: expected, actualStateVersion: instance.stateVersion })
    }
    const state = next[instance.state]
    if (!state) return reject(409, 'CONFLICT', { domainCode: 'STATE_CONFLICT', state: instance.state, operation })
    instance.simulatedAtSeconds = operation === 'reset' ? 0 : simulatedAt(instance)
    instance.runningSince = state === 'RUNNING' ? now() : undefined
    instance.state = state
    instance.stateVersion += 1
    return { status: 200, body: { instanceId, state, stateVersion: instance.stateVersion, simulatedAtSeconds: instance.simulatedAtSeconds } }
  }

  return function handle(method: string, requestUrl: string, body?: unknown): Reply | undefined {
    const url = new URL(requestUrl, 'http://localhost')
    const projectId = url.searchParams.get('projectId')
    if (method === 'GET' && url.pathname === base + '/definitions') return { status: 200, body: { definitions: demoDefinitions } }
    if (method === 'GET' && url.pathname === base + '/instances') {
      const list = instances.filter(item => item.projectId === projectId).sort((a, b) => a.name.localeCompare(b.name)).map(view)
      return { status: 200, body: { instances: list } }
    }
    if (method === 'POST' && url.pathname === base + '/instances') return register(body)
    if (method === 'DELETE' && url.pathname.startsWith(base + '/instances/')) {
      return remove(decodeURIComponent(url.pathname.slice((base + '/instances/').length)), projectId)
    }
    const operation = url.pathname.startsWith(lifecycleBase) ? url.pathname.slice(lifecycleBase.length).split('/') : undefined
    if (method === 'POST' && operation?.length === 2) return lifecycle(decodeURIComponent(operation[0]), operation[1], projectId, body)
    return undefined
  }
}

// Connect middleware for the Vite dev server (registered in vite.config.ts).
export function simulatorsMiddleware() {
  const handle = createDemoSimulators()
  return async (req: IncomingMessage, res: ServerResponse, next: () => void) => {
    if (!req.url?.startsWith(base + '/') && !req.url?.startsWith(lifecycleBase)) return next()
    let reply: Reply | undefined
    try {
      const chunks: Buffer[] = []
      for await (const chunk of req) chunks.push(Buffer.from(chunk))
      const text = Buffer.concat(chunks).toString('utf8')
      reply = handle(req.method ?? '', req.url, text ? JSON.parse(text) : undefined)
    } catch {
      reply = reject(400, 'VALIDATION_ERROR')
    }
    reply ??= reject(404, 'NOT_FOUND')
    res.writeHead(reply.status, { 'Content-Type': 'application/json' })
    res.end(JSON.stringify(reply.body))
  }
}