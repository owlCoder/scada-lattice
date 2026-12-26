import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { RegisterInstanceForm } from './RegisterInstanceForm'

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

const tank = {
  definitionId: 'tank-model', name: 'Tank', schemaVersion: '1.0',
  parameters: { capacityM3: 10, initialM3: 4, inflowM3PerS: 0.1, outflowM3PerS: 0.05 },
  tags: [], commands: [],
}

// The first fetch call is always GET /definitions; tests queue the POST answer themselves.
async function setup() {
  const fetcher = vi.fn().mockResolvedValueOnce(Response.json({ definitions: [tank] }))
  const registered = vi.fn()
  vi.stubGlobal('fetch', fetcher)
  render(<RegisterInstanceForm projectId="project-1" onRegistered={registered} />)
  await screen.findByLabelText('Instance name')
  const field = (label: string) => screen.getByLabelText(label) as HTMLInputElement
  const change = (label: string, value: string) => fireEvent.change(field(label), { target: { value } })
  const submit = () => fireEvent.click(screen.getByRole('button', { name: 'Register instance' }))
  return { fetcher, registered, field, change, submit }
}

it('renders one input per manifest parameter with its default value', async () => {
  const { fetcher, field } = await setup()
  expect(fetcher.mock.calls[0][0]).toBe('/api/v1/simulators/definitions')
  expect(field('Simulator').value).toBe('tank-model')
  expect(field('capacityM3').value).toBe('10')
  expect(field('initialM3').value).toBe('4')
  expect(field('inflowM3PerS').value).toBe('0.1')
  expect(field('outflowM3PerS').value).toBe('0.05')
})

it('sends the instance as JSON and reports the result', async () => {
  const { fetcher, registered, change, submit } = await setup()
  const result = { instanceId: 'instance-1', state: 'READY', stateVersion: 1, projectConfigVersion: 2, tags: [] }
  fetcher.mockResolvedValueOnce(Response.json(result, { status: 201 }))
  change('Instance name', '  Tank A  ')
  change('initialM3', '6.5')
  submit()
  await waitFor(() => expect(registered).toHaveBeenCalledWith(result))
  const [url, options] = fetcher.mock.calls[1]
  expect(url).toBe('/api/v1/simulators/instances')
  expect(options.method).toBe('POST')
  expect(JSON.parse(options.body)).toEqual({
    projectId: 'project-1',
    definitionId: 'tank-model',
    name: 'Tank A',
    parameters: { capacityM3: 10, initialM3: 6.5, inflowM3PerS: 0.1, outflowM3PerS: 0.05 },
    schemaVersion: '1.0',
  })
})

it('shows a duplicate name on the name field', async () => {
  const { fetcher, registered, field, change, submit } = await setup()
  fetcher.mockResolvedValueOnce(Response.json({ error: { code: 'CONFLICT', details: { domainCode: 'DUPLICATE_INSTANCE_NAME' } } }, { status: 409 }))
  change('Instance name', 'Tank A')
  submit()
  await screen.findByText(/already has an instance with this name/)
  expect(field('Instance name').getAttribute('aria-invalid')).toBe('true')
  expect(registered).not.toHaveBeenCalled()
})

it('shows a rejected parameter on that parameter field', async () => {
  const { fetcher, field, change, submit } = await setup()
  fetcher.mockResolvedValueOnce(Response.json({ error: { code: 'VALIDATION_ERROR', correlationId: 'req-7', details: {
    domainCode: 'INSTANCE_INVALID', field: 'parameters.initialM3',
  } } }, { status: 400 }))
  change('Instance name', 'Tank A')
  change('initialM3', '50')
  submit()
  await screen.findByText('The server rejected this value.')
  expect(field('initialM3').getAttribute('aria-invalid')).toBe('true')
  expect(field('capacityM3').getAttribute('aria-invalid')).toBe('false')
  expect(field('Instance name').getAttribute('aria-invalid')).toBe('false')
  expect(screen.getByText('Reference: req-7')).toBeTruthy()
})

it('shows a general message for other server errors', async () => {
  const { fetcher, change, submit } = await setup()
  fetcher.mockResolvedValueOnce(Response.json({ error: { code: 'DOMAIN_RULE', correlationId: 'req-8', details: {
    domainCode: 'UNKNOWN_SIMULATOR_DEFINITION',
  } } }, { status: 422 }))
  change('Instance name', 'Tank A')
  submit()
  await screen.findByText('This simulator definition cannot be used.')
  expect(screen.getByText('Reference: req-8')).toBeTruthy()
})

it('rejects an empty name and an empty parameter without calling the server', async () => {
  const { fetcher, change, submit } = await setup()
  change('capacityM3', '')
  submit()
  expect(screen.getByText('Enter an instance name.')).toBeTruthy()
  expect(screen.getByText('Enter a number.')).toBeTruthy()
  change('Instance name', 'x'.repeat(65))
  submit()
  expect(screen.getByText('Use at most 64 characters.')).toBeTruthy()
  expect(fetcher).toHaveBeenCalledOnce()
})