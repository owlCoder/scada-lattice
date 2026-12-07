import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { CommandPanel } from './CommandPanel'
import { CommandRequestError } from './api'
import type { CommandApi, CommandRequest, CommandTarget } from './types'

const nativeShow = Object.getOwnPropertyDescriptor(HTMLDialogElement.prototype, 'showModal')
const nativeClose = Object.getOwnPropertyDescriptor(HTMLDialogElement.prototype, 'close')
beforeAll(() => {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
    configurable: true,
    value(this: HTMLDialogElement) { this.setAttribute('open', '') },
  })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', {
    configurable: true,
    value(this: HTMLDialogElement) { this.removeAttribute('open') },
  })
})
afterAll(() => {
  if (nativeShow) Object.defineProperty(HTMLDialogElement.prototype, 'showModal', nativeShow)
  else Reflect.deleteProperty(HTMLDialogElement.prototype, 'showModal')
  if (nativeClose) Object.defineProperty(HTMLDialogElement.prototype, 'close', nativeClose)
  else Reflect.deleteProperty(HTMLDialogElement.prototype, 'close')
})
afterEach(cleanup)

const target: CommandTarget = {
  instanceId: 'tank-one',
  name: 'Tank A',
  state: 'RUNNING',
  stateVersion: 3,
  pumpEnabled: false,
  levelPercent: 40,
  commands: [{ commandId: 'set_pump', arguments: [
    { name: 'enabled', type: 'boolean', minimum: null, maximum: null },
  ] }],
}

function fixture() {
  return {
    listTargets: vi.fn<CommandApi['listTargets']>().mockResolvedValue([target]),
    listHistory: vi.fn<CommandApi['listHistory']>().mockResolvedValue({
      items: [], page: 1, pageSize: 10, totalCount: 0,
    }),
    execute: vi.fn<CommandApi['execute']>().mockResolvedValue({
      commandExecutionId: 'execution-1', outcome: 'SUCCEEDED', correlationId: 'request-1', stateVersion: 4,
    }),
  }
}

async function openStart() {
  fireEvent.click(await screen.findByRole('button', { name: 'Start pump' }))
  return screen.getByRole('dialog', { name: 'Start pump' })
}

function confirm(dialog: HTMLElement) {
  fireEvent.click(within(dialog).getByRole('button', { name: 'Confirm command' }))
}

describe('Simulator command panel', () => {
  it('waits for confirmation and reads the new state and execution history after success', async () => {
    render(<CommandPanel projectId="project" mode="mock" />)
    const dialog = await openStart()
    expect(within(dialog).getByText(/State version 1/)).toBeTruthy()
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(screen.queryByRole('dialog')).toBeNull()
    expect(within(screen.getByRole('region', { name: 'Simulator controls' })).getByText('Off')).toBeTruthy()

    confirm(await openStart())
    expect(await screen.findByText('Command applied.')).toBeTruthy()
    await waitFor(() => expect(
      within(screen.getByRole('region', { name: 'Simulator controls' })).getByText('On'),
    ).toBeTruthy())
    const history = within(screen.getByRole('region', { name: 'Command history' }))
    expect(await history.findByText('SUCCEEDED')).toBeTruthy()
    expect(history.getByText('sc06-demo-operator')).toBeTruthy()
  })

  it('shows the viewer refusal from the API and leaves the pump off', async () => {
    render(<CommandPanel projectId="project" mode="mock" />)
    fireEvent.change(screen.getByLabelText('Demo role'), { target: { value: 'viewer' } })
    confirm(await openStart())
    const error = await screen.findByRole('alert')
    expect(within(error).getByText('FORBIDDEN')).toBeTruthy()
    expect(within(error).getByText(/Correlation ID/)).toBeTruthy()
    expect(within(screen.getByRole('region', { name: 'Simulator controls' })).getByText('Off')).toBeTruthy()
  })

  it('shows the interlock explanation in both the result and the history', async () => {
    render(<CommandPanel projectId="project" mode="mock" />)
    const select = await screen.findByLabelText('Simulator instance')
    const tankB = within(select).getByRole<HTMLOptionElement>('option', { name: 'Tank B' })
    fireEvent.change(select, { target: { value: tankB.value } })
    confirm(await openStart())
    const error = await screen.findByRole('alert')
    expect(within(error).getByText('INTERLOCK_ACTIVE')).toBeTruthy()
    const history = within(screen.getByRole('region', { name: 'Command history' }))
    expect(await history.findByText('The pump cannot be started while the tank is full.')).toBeTruthy()
    expect(history.getByText('REJECTED')).toBeTruthy()
  })

  it('reuses the full request and the same idempotency key when delivery is uncertain', async () => {
    const api = fixture()
    api.execute.mockRejectedValueOnce(new CommandRequestError('The connection was lost.', 0))
    render(<CommandPanel projectId="project" mode="http" api={api} />)
    confirm(await openStart())
    const retry = await screen.findByRole('button', { name: 'Retry same command' })
    expect((screen.getByRole('button', { name: 'Start pump' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.click(retry)
    expect(await screen.findByText('Command applied.')).toBeTruthy()
    const [first, second] = api.execute.mock.calls.map(call => call[2])
    expect(first).toEqual(second)
    expect(first).toMatchObject({ commandId: 'set_pump', args: { enabled: true }, expectedStateVersion: 3 })
    expect(first.idempotencyKey).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('refreshes a conflict and uses the new state version with a new key after reconfirmation', async () => {
    const api = fixture()
    api.listTargets.mockResolvedValueOnce([target]).mockResolvedValue([{ ...target, stateVersion: 5 }])
    api.execute.mockRejectedValueOnce(new CommandRequestError('The state has changed.', 409, 'STATE_VERSION_CONFLICT'))
    render(<CommandPanel projectId="project" mode="http" api={api} />)
    confirm(await openStart())
    expect(await screen.findByText('STATE_VERSION_CONFLICT')).toBeTruthy()
    expect(await within(screen.getByRole('region', { name: 'Simulator controls' })).findByText('5')).toBeTruthy()
    confirm(await openStart())
    expect(await screen.findByText('Command applied.')).toBeTruthy()
    const [first, second] = api.execute.mock.calls.map(call => call[2])
    expect(second.expectedStateVersion).toBe(5)
    expect(second.idempotencyKey).not.toBe(first.idempotencyKey)
  })

  it('uses the manifest argument types for another declared command', async () => {
    const api = fixture()
    api.listTargets.mockResolvedValue([{ ...target, commands: [{
      commandId: 'set_flow',
      arguments: [{ name: 'flow', type: 'integer', minimum: 0, maximum: 10 }],
    }] }])
    render(<CommandPanel projectId="project" mode="http" api={api} />)
    fireEvent.click(await screen.findByRole('button', { name: 'set_flow' }))
    const dialog = screen.getByRole('dialog', { name: 'set_flow' })
    fireEvent.change(within(dialog).getByLabelText('flow'), { target: { value: '4' } })
    confirm(dialog)
    await waitFor(() => expect(api.execute).toHaveBeenCalledWith('project', 'tank-one',
      expect.objectContaining<Partial<CommandRequest>>({ commandId: 'set_flow', args: { flow: 4 } })))
  })

  it('loads further history pages using the server page count', async () => {
    const api = fixture()
    api.listHistory.mockImplementation(async (_, __, page) => ({ items: [], page, pageSize: 10, totalCount: 11 }))
    render(<CommandPanel projectId="project" mode="http" api={api} />)
    fireEvent.click(await screen.findByRole('button', { name: 'Next' }))
    expect(await screen.findByText('Page 2 of 2')).toBeTruthy()
    expect(api.listHistory).toHaveBeenCalledWith('project', 'tank-one', 2, expect.any(AbortSignal))
  })
})
