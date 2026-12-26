import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import ProcessesPage from './ProcessesPage'
import { LifecycleRequestError } from './lifecycleApi'
import type { ProjectSummary } from '../projects/api'
import type { LifecycleOperation, LifecycleResult, ProcessInstance, SimulatorType } from './types'

afterEach(cleanup)

const plantA = '16567608-cf84-4186-820b-214944cb0000'
const plantB = '16567608-cf84-4186-820b-214944cb0001'
const projects: ProjectSummary[] = [
  { projectId: plantA, name: 'North Plant', configVersion: 3, status: 'Active', createdAt: '2026-11-01T09:00:00Z', updatedAt: '2026-12-01T09:00:00Z' },
  { projectId: plantB, name: 'Cold Storage', configVersion: 1, status: 'Active', createdAt: '2026-11-02T09:00:00Z', updatedAt: '2026-11-02T09:00:00Z' },
]
const types: SimulatorType[] = [{ definitionId: 'tank-model', name: 'Tank with pump' }]
const tank = (change: Partial<ProcessInstance> = {}): ProcessInstance => ({
  instanceId: '7c1f0a52-0000-4000-8000-000000000001', projectId: plantA, definitionId: 'tank-model',
  name: 'Raw Water Tank', state: 'READY', stateVersion: 1, parameters: { capacityM3: 10 }, ...change,
})

type List = (projectId: string, signal: AbortSignal) => Promise<ProcessInstance[]>
type Run = (projectId: string, instanceId: string, operation: LifecycleOperation, version: number, signal: AbortSignal) => Promise<LifecycleResult>

function setup(list: List, run: Run = vi.fn<Run>(), projectName = 'North Plant') {
  render(<ProcessesPage
    projectName={projectName}
    loadProjects={() => Promise.resolve(projects)}
    loadTypes={() => Promise.resolve(types)}
    list={list}
    run={run}
    pollMs={0}
  />)
  return { list, run }
}

const row = async (name = 'Raw Water Tank') => within((await screen.findByText(name)).closest('tr')!)

it('opens the project chosen in the dashboard and shows state, version, type and simulation time', async () => {
  const list = vi.fn<List>(() => Promise.resolve([tank({ state: 'PAUSED', stateVersion: 4, simulatedAtSeconds: 13689 })]))
  setup(list)

  const cells = await row()
  expect(list).toHaveBeenCalledWith(plantA, expect.any(AbortSignal))
  expect(cells.getByText('PAUSED').className).toContain('status--paused')
  expect(cells.getByText('Version 4')).toBeTruthy()
  expect(cells.getByText('Tank with pump')).toBeTruthy()
  expect(cells.getByText('03:48:09')).toBeTruthy()
  expect(screen.getByText('1 instance')).toBeTruthy()
})

it('asks for a project when the dashboard project is not in the list', async () => {
  const list = vi.fn<List>(() => Promise.resolve([]))
  setup(list, vi.fn<Run>(), 'Unknown plant')

  expect(await screen.findByRole('heading', { name: 'Select a project' })).toBeTruthy()
  expect(list).not.toHaveBeenCalled()
  fireEvent.change(screen.getByLabelText('Project'), { target: { value: plantB } })
  expect(await screen.findByRole('heading', { name: 'No simulator instances yet' })).toBeTruthy()
  expect(list).toHaveBeenCalledWith(plantB, expect.any(AbortSignal))
})

it('sends the state version the user saw and shows only what the server confirmed', async () => {
  const run = vi.fn<Run>(() => Promise.resolve({ instanceId: tank().instanceId, state: 'RUNNING', stateVersion: 2, simulatedAtSeconds: 0 }))
  setup(vi.fn<List>(() => Promise.resolve([tank()])), run)

  fireEvent.click((await row()).getByRole('button', { name: 'Start Raw Water Tank' }))

  const cells = await row()
  expect(await cells.findByText('RUNNING')).toBeTruthy()
  expect(run).toHaveBeenCalledWith(plantA, tank().instanceId, 'start', 1, expect.any(AbortSignal))
  expect(cells.getByText('Version 2')).toBeTruthy()
  // The list does not report the running clock, so the old value is not shown as current.
  expect(cells.getByText('—')).toBeTruthy()
  expect(screen.getByText('Start: Raw Water Tank is now RUNNING.')).toBeTruthy()
})

it('sends one request when the user clicks twice', async () => {
  let finish!: (result: LifecycleResult) => void
  const run = vi.fn<Run>(() => new Promise(resolve => { finish = resolve }))
  setup(vi.fn<List>(() => Promise.resolve([tank()])), run)
  const start = (await row()).getByRole('button', { name: 'Start Raw Water Tank' })

  fireEvent.click(start)
  fireEvent.click(start)

  expect(run).toHaveBeenCalledTimes(1)
  expect((start as HTMLButtonElement).disabled).toBe(true)
  finish({ instanceId: tank().instanceId, state: 'RUNNING', stateVersion: 2, simulatedAtSeconds: 0 })
  expect(await (await row()).findByText('RUNNING')).toBeTruthy()
})

it('stops only after the user confirms', async () => {
  const run = vi.fn<Run>(() => Promise.resolve({ instanceId: tank().instanceId, state: 'STOPPED', stateVersion: 3, simulatedAtSeconds: 42 }))
  setup(vi.fn<List>(() => Promise.resolve([tank({ state: 'RUNNING', stateVersion: 2 })])), run)

  fireEvent.click((await row()).getByRole('button', { name: 'Stop Raw Water Tank' }))
  expect(await screen.findByRole('heading', { name: 'Stop the simulation?' })).toBeTruthy()
  fireEvent.click(screen.getByRole('button', { name: 'Cancel' }))
  expect(run).not.toHaveBeenCalled()

  fireEvent.click((await row()).getByRole('button', { name: 'Stop Raw Water Tank' }))
  fireEvent.click(screen.getByRole('button', { name: 'Stop instance' }))
  const cells = await row()
  expect(await cells.findByText('STOPPED')).toBeTruthy()
  expect(run).toHaveBeenCalledWith(plantA, tank().instanceId, 'stop', 2, expect.any(AbortSignal))
  expect(cells.getByText('00:00:42')).toBeTruthy()
})

it('reloads the real state and explains a 409 conflict', async () => {
  const list = vi.fn<List>()
    .mockResolvedValueOnce([tank()])
    .mockResolvedValueOnce([tank({ state: 'RUNNING', stateVersion: 2 })])
  const run = vi.fn<Run>(() => Promise.reject(new LifecycleRequestError(409, 'CONFLICT', 'STATE_VERSION_CONFLICT', 'req-0042')))
  setup(list, run)

  fireEvent.click((await row()).getByRole('button', { name: 'Start Raw Water Tank' }))

  const alert = await screen.findByRole('alert')
  expect(alert.textContent).toContain('The instance changed in the meantime.')
  expect(alert.textContent).toContain('req-0042')
  expect(await (await row()).findByText('RUNNING')).toBeTruthy()
  expect(list).toHaveBeenCalledTimes(2)
})

it('shows a 403 without changing the row', async () => {
  const run = vi.fn<Run>(() => Promise.reject(new LifecycleRequestError(403, 'FORBIDDEN')))
  setup(vi.fn<List>(() => Promise.resolve([tank()])), run)

  fireEvent.click((await row()).getByRole('button', { name: 'Start Raw Water Tank' }))

  expect((await screen.findByRole('alert')).textContent).toContain('does not allow this operation')
  expect((await row()).getByText('READY')).toBeTruthy()
})

it('reloads instead of retrying when the result of a request is unknown', async () => {
  const list = vi.fn<List>()
    .mockResolvedValueOnce([tank()])
    .mockResolvedValueOnce([tank({ state: 'RUNNING', stateVersion: 2 })])
  const run = vi.fn<Run>(() => Promise.reject(new TypeError('Failed to fetch')))
  setup(list, run)

  fireEvent.click((await row()).getByRole('button', { name: 'Start Raw Water Tank' }))

  expect((await screen.findByRole('alert')).textContent).toContain('Could not confirm whether Raw Water Tank changed')
  expect(await (await row()).findByText('RUNNING')).toBeTruthy()
  expect(run).toHaveBeenCalledTimes(1)
})

it('filters by search, state and type', async () => {
  setup(vi.fn<List>(() => Promise.resolve([
    tank(),
    tank({ instanceId: '7c1f0a52-0000-4000-8000-000000000002', name: 'Clear Water Tank', state: 'RUNNING', stateVersion: 2 }),
  ])))
  await row()

  fireEvent.change(screen.getByLabelText('State'), { target: { value: 'RUNNING' } })
  expect(screen.queryByText('Raw Water Tank')).toBeNull()
  expect(screen.getByText('Clear Water Tank')).toBeTruthy()

  fireEvent.change(screen.getByLabelText('State'), { target: { value: '' } })
  fireEvent.change(screen.getByLabelText('Search processes'), { target: { value: 'raw' } })
  expect(screen.getByText('Raw Water Tank')).toBeTruthy()
  expect(screen.queryByText('Clear Water Tank')).toBeNull()

  fireEvent.change(screen.getByLabelText('Search processes'), { target: { value: 'nothing' } })
  expect(screen.getByRole('heading', { name: 'No instances match these filters' })).toBeTruthy()
})

it('offers a retry when the list cannot be loaded', async () => {
  const list = vi.fn<List>()
    .mockRejectedValueOnce(new LifecycleRequestError(503))
    .mockResolvedValueOnce([tank()])
  setup(list)

  expect((await screen.findByRole('alert')).textContent).toContain('not available right now')
  fireEvent.click(screen.getByRole('button', { name: 'Retry' }))
  expect(await screen.findByText('Raw Water Tank')).toBeTruthy()
})

it('ignores the answer of a project the user has left', async () => {
  let finish!: (result: LifecycleResult) => void
  const run = vi.fn<Run>((_project, _instance, _operation, _version, signal) => new Promise((resolve, reject) => {
    finish = resolve
    signal.addEventListener('abort', () => reject(new DOMException('Aborted', 'AbortError')))
  }))
  const list = vi.fn<List>(projectId => Promise.resolve(projectId === plantA ? [tank()] : [tank({ projectId: plantB, name: 'Freezer', instanceId: '7c1f0a52-0000-4000-8000-000000000009' })]))
  render(<ProcessesPage projectName="Unknown" loadProjects={() => Promise.resolve(projects)} loadTypes={() => Promise.resolve(types)} list={list} run={run} pollMs={0} />)
  fireEvent.change(await screen.findByLabelText('Project'), { target: { value: plantA } })
  fireEvent.click((await row()).getByRole('button', { name: 'Start Raw Water Tank' }))

  fireEvent.change(screen.getByLabelText('Project'), { target: { value: plantB } })
  finish({ instanceId: tank().instanceId, state: 'RUNNING', stateVersion: 2, simulatedAtSeconds: 0 })

  expect(await screen.findByText('Freezer')).toBeTruthy()
  await waitFor(() => expect(screen.queryByRole('alert')).toBeNull())
  expect(screen.queryByText('Raw Water Tank')).toBeNull()
})