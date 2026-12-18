import { afterEach, expect, it, vi, type Mock } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import EventsPage from './EventsPage'
import { EventsRequestError } from './api'
import { mockEvents, plantA, tank01 } from './mockEvents'
import type { ProjectSummary } from '../projects/api'
import type { AuditEvent, EventPage, EventSearch } from './types'

afterEach(cleanup)

type Load = (query: EventSearch, signal: AbortSignal) => Promise<EventPage>

const projects: ProjectSummary[] = [
  { projectId: plantA, name: 'North Plant', configVersion: 3, status: 'Active', createdAt: '2026-11-01T09:00:00Z', updatedAt: '2026-12-01T09:00:00Z' },
  { projectId: 'b0d4e1f2-0000-4000-8000-000000000002', name: 'Cold Storage', configVersion: 1, status: 'Active', createdAt: '2026-11-02T09:00:00Z', updatedAt: '2026-11-02T09:00:00Z' },
]
const page = (items: AuditEvent[], totalCount = items.length): EventPage => ({ items, totalCount, page: 1, pageSize: 20 })
const byCorrelation = (correlationId: string) => mockEvents.filter(event => event.correlationId === correlationId)
const rowOf = (correlationId: string) => screen.getAllByRole('button', { name: 'Show flow ' + correlationId })[0].closest('tr')!

async function setup(load: Mock<Load> = vi.fn<Load>(() => Promise.resolve(page(mockEvents)))) {
  render(<EventsPage load={load} loadProjects={() => Promise.resolve(projects)} />)
  await screen.findByRole('option', { name: 'North Plant' })
  fireEvent.change(screen.getByLabelText('Project'), { target: { value: plantA } })
  return load
}

it('asks for a project before loading any events', async () => {
  const load = vi.fn<Load>(() => Promise.resolve(page([])))
  render(<EventsPage load={load} loadProjects={() => Promise.resolve(projects)} />)

  expect(await screen.findByRole('heading', { name: 'Select a project' })).toBeTruthy()
  expect(screen.getByRole('option', { name: 'Cold Storage' })).toBeTruthy()
  expect(load).not.toHaveBeenCalled()
})

it('loads the events of the chosen project and tells succeeded, denied and failed operations apart', async () => {
  const load = await setup()
  await screen.findByRole('table', { name: 'Audit events' })

  expect(load).toHaveBeenLastCalledWith(expect.objectContaining({ projectId: plantA, page: 1, pageSize: 20 }), expect.any(AbortSignal))
  const denied = within(rowOf('req-0019'))
  expect(denied.getByText('Denied').className).toContain('status--denied')
  expect(denied.getByText('FORBIDDEN')).toBeTruthy()
  expect(denied.getByText('viewer-1')).toBeTruthy()
  expect(within(rowOf('req-0020')).getByText('Succeeded').className).toContain('status--succeeded')
  const failed = within(rowOf('req-0022'))
  expect(failed.getByText('Failed').className).toContain('status--warning')
  expect(failed.getByText('DEPENDENCY_UNAVAILABLE')).toBeTruthy()
})

it('sends every filter together with the project', async () => {
  const load = await setup(vi.fn<Load>(() => Promise.resolve(page([]))))
  await screen.findByText('No events found')

  fireEvent.change(screen.getByLabelText('User'), { target: { value: 'viewer-1' } })
  fireEvent.change(screen.getByLabelText('Instance'), { target: { value: tank01 } })
  fireEvent.change(screen.getByLabelText('Category'), { target: { value: 'PROCESS' } })
  fireEvent.change(screen.getByLabelText('Correlation ID'), { target: { value: 'req-0019' } })
  fireEvent.click(screen.getByRole('button', { name: 'Apply' }))

  await waitFor(() => expect(load).toHaveBeenLastCalledWith({
    projectId: plantA, actorId: 'viewer-1', instanceId: tank01, category: 'PROCESS', correlationId: 'req-0019', page: 1, pageSize: 20,
  }, expect.any(AbortSignal)))
})

it('searches the whole flow of a request when its correlation id is clicked', async () => {
  const load = await setup()
  await screen.findByRole('table', { name: 'Audit events' })
  load.mockImplementation(() => Promise.resolve(page(byCorrelation('req-0021'))))

  fireEvent.click(screen.getAllByRole('button', { name: 'Show flow req-0021' })[0])

  await waitFor(() => expect(screen.getAllByRole('button', { name: /^Show flow / })).toHaveLength(2))
  expect(load).toHaveBeenLastCalledWith(expect.objectContaining({ projectId: plantA, correlationId: 'req-0021' }), expect.any(AbortSignal))
  const table = within(screen.getByRole('table', { name: 'Audit events' }))
  expect(table.getByText('command.execute')).toBeTruthy()
  expect(table.getByText('instance.stop')).toBeTruthy()
  expect((screen.getByLabelText('Correlation ID') as HTMLInputElement).value).toBe('req-0021')
})

it('filters by an instance clicked in the table and keeps the other filters', async () => {
  const load = await setup()
  await screen.findByRole('table', { name: 'Audit events' })
  fireEvent.change(screen.getByLabelText('User'), { target: { value: 'operator-1' } })
  fireEvent.click(screen.getByRole('button', { name: 'Apply' }))
  await screen.findByRole('table', { name: 'Audit events' })

  fireEvent.click(screen.getAllByRole('button', { name: 'Filter by instance ' + tank01 })[0])

  await waitFor(() => expect(load).toHaveBeenLastCalledWith(
    expect.objectContaining({ projectId: plantA, actorId: 'operator-1', instanceId: tank01 }), expect.any(AbortSignal)))
  expect((screen.getByLabelText('Instance') as HTMLInputElement).value).toBe(tank01)
})

it('shows an empty state that explains whether filters are applied and can clear them', async () => {
  const load = await setup(vi.fn<Load>(() => Promise.resolve(page([]))))

  expect(await screen.findByText('No events have been recorded yet.')).toBeTruthy()

  fireEvent.change(screen.getByLabelText('User'), { target: { value: 'nobody' } })
  fireEvent.click(screen.getByRole('button', { name: 'Apply' }))
  expect(await screen.findByText('No events match these filters.')).toBeTruthy()

  fireEvent.click(screen.getByRole('button', { name: 'Clear filters' }))
  await screen.findByText('No events have been recorded yet.')
  expect(load).toHaveBeenLastCalledWith(expect.objectContaining({ projectId: plantA, actorId: '' }), expect.any(AbortSignal))
})

it.each([
  [401, 'Sign in to view events.'],
  [404, 'This project is unavailable.'],
  [400, 'These filters cannot be used. Check them and try again.'],
])('shows the %i error without pretending to succeed and loads again on retry', async (status, message) => {
  const load = vi.fn<Load>(() => Promise.resolve(page(byCorrelation('req-0019'))))
  load.mockRejectedValueOnce(new EventsRequestError(status))
  await setup(load)

  expect((await screen.findByRole('alert')).textContent).toContain(message)
  expect(screen.queryByRole('table')).toBeNull()

  fireEvent.click(screen.getByRole('button', { name: 'Retry' }))

  await screen.findByRole('table', { name: 'Audit events' })
  expect(screen.queryByRole('alert')).toBeNull()
  expect(load).toHaveBeenCalledTimes(2)
})

it('shows an error when projects cannot be loaded and loads them again on retry', async () => {
  const loadProjects = vi.fn(() => Promise.resolve(projects))
  loadProjects.mockRejectedValueOnce(new Error('Sign in to view your projects.'))
  render(<EventsPage load={vi.fn<Load>()} loadProjects={loadProjects} />)

  expect((await screen.findByRole('alert')).textContent).toContain('Sign in to view your projects.')

  fireEvent.click(screen.getByRole('button', { name: 'Retry' }))

  expect(await screen.findByRole('option', { name: 'North Plant' })).toBeTruthy()
  expect(screen.queryByRole('alert')).toBeNull()
})

it('shows the previous and new state and the version of a configuration change', async () => {
  await setup(vi.fn<Load>(() => Promise.resolve(page(byCorrelation('req-0005')))))
  await screen.findByRole('table', { name: 'Audit events' })

  fireEvent.click(screen.getByRole('button', { name: 'Show details of alarm_rule.update' }))

  const details = screen.getByText('Previous state').closest('dl')!
  expect(details.textContent).toContain('"threshold": 85')
  expect(details.textContent).toContain('"threshold": 90')
  expect(within(details).getByText('8')).toBeTruthy()
  expect(screen.getByRole('button', { name: 'Hide details of alarm_rule.update' }).getAttribute('aria-expanded')).toBe('true')
})

it('moves between pages and keeps the project and filters', async () => {
  const items = Array.from({ length: 20 }, (_, index) => ({ ...mockEvents[0], eventId: 'event-' + index }))
  const load = await setup(vi.fn<Load>(query => Promise.resolve({ items, totalCount: 45, page: query.page, pageSize: 20 })))

  expect(await screen.findByText('45 events · Page 1 of 3')).toBeTruthy()
  expect((screen.getByRole('button', { name: 'Previous' }) as HTMLButtonElement).disabled).toBe(true)

  fireEvent.click(screen.getByRole('button', { name: 'Next' }))

  expect(await screen.findByText('45 events · Page 2 of 3')).toBeTruthy()
  expect(load).toHaveBeenLastCalledWith(expect.objectContaining({ projectId: plantA, page: 2 }), expect.any(AbortSignal))
})
