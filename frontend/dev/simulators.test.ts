import { expect, it } from 'vitest'
import { createDemoSimulators } from './simulators'

const instancesUrl = '/api/v1/simulators/instances'
const tank = { capacityM3: 10, initialM3: 4, inflowM3PerS: 0.1, outflowM3PerS: 0.05 }
const request = (change: object = {}) => ({ projectId: 'project-1', definitionId: 'tank-model', name: 'Tank A', parameters: tank, schemaVersion: '1.0', ...change })

// Small helpers so the tests read status / error details without casts everywhere.
function call(handle: ReturnType<typeof createDemoSimulators>, method: string, url: string, body?: unknown) {
  const reply = handle(method, url, body)!
  const data = reply.body as { instanceId: string; instances: { name: string }[]; definitions: unknown[]; error: { details: { domainCode?: string; field?: string } } }
  return { status: reply.status, data, details: data.error?.details }
}

it('registers, lists by project in name order and removes an instance', () => {
  const handle = createDemoSimulators()
  expect(call(handle, 'GET', '/api/v1/simulators/definitions').data.definitions).toHaveLength(1)
  expect(call(handle, 'POST', instancesUrl, request({ name: 'Tank B' })).status).toBe(201)
  const created = call(handle, 'POST', instancesUrl, request())
  expect(created.status).toBe(201)
  expect(call(handle, 'POST', instancesUrl, request({ projectId: 'project-2' })).status).toBe(201)
  expect(call(handle, 'GET', instancesUrl + '?projectId=project-1').data.instances.map(item => item.name)).toEqual(['Tank A', 'Tank B'])

  const removeUrl = instancesUrl + '/' + created.data.instanceId + '?projectId=project-1'
  expect(call(handle, 'DELETE', removeUrl).status).toBe(200)
  expect(call(handle, 'GET', instancesUrl + '?projectId=project-1').data.instances.map(item => item.name)).toEqual(['Tank B'])
  const again = call(handle, 'DELETE', removeUrl)
  expect(again.status).toBe(404)
  expect(again.details.domainCode).toBe('INSTANCE_NOT_FOUND')
})

it('rejects requests that break the contract rules', () => {
  const handle = createDemoSimulators()
  const post = (change: object) => call(handle, 'POST', instancesUrl, request(change))
  expect(post({ definitionId: 'unknown' }).details.domainCode).toBe('UNKNOWN_SIMULATOR_DEFINITION')
  expect(post({ definitionId: 'unknown' }).status).toBe(422)
  expect(post({ name: ' ' }).details.field).toBe('name')
  expect(post({ parameters: { capacityM3: 10, initialM3: 4, inflowM3PerS: 0.1 } }).details.field).toBe('parameters.outflowM3PerS')
  expect(post({ parameters: { ...tank, other: 1 } }).details.field).toBe('parameters.other')
  expect(post({ parameters: { ...tank, inflowM3PerS: 'fast' } }).details.field).toBe('parameters.inflowM3PerS')
  expect(post({ parameters: { ...tank, capacityM3: 0, initialM3: 0 } }).details.field).toBe('parameters.capacityM3')
  expect(post({ parameters: { ...tank, initialM3: 11 } }).details.field).toBe('parameters.initialM3')
  expect(post({ parameters: { ...tank, initialM3: 11 } }).status).toBe(400)

  expect(post({}).status).toBe(201)
  const duplicate = post({})
  expect(duplicate.status).toBe(409)
  expect(duplicate.details.domainCode).toBe('DUPLICATE_INSTANCE_NAME')
})