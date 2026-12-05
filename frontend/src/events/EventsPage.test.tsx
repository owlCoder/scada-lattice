import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import EventsPage from './EventsPage'
import { instances } from './api'
import { mockEvents } from './mockEvents'
import type { AuditEvent, EventPage, EventQuery } from './types'

afterEach(cleanup)

type Load = (query: EventQuery, signal: AbortSignal) => Promise<EventPage>

const page = (items: AuditEvent[]): EventPage => ({ items, totalCount: items.length, page: 1, pageSize: 20 })
const byCorrelation = (correlationId: string) => mockEvents.filter(event => event.correlationId === correlationId)
const rowOf = (correlationId: string) => screen.getByRole('button', { name: 'Show flow ' + correlationId }).closest('tr')!

it('shows a loading state, then tells succeeded, denied and failed operations apart', async () => {
  render(<EventsPage />)

  expect(screen.getByRole('status').textContent).toBe('Loading events…')
  await screen.findByRole('table', { name: 'Audit events' })

  const denied = within(rowOf('req-0019'))
  expect(denied.getByText('Denied').className).toContain('status--denied')
  expect(denied.getByText('FORBIDDEN')).toBeTruthy()
  expect(denied.getByText('viewer-1')).toBeTruthy()

  const succeeded = within(rowOf('req-0020'))
  expect(succeeded.getByText('Succeeded').className).toContain('status--succeeded')

  const failed = within(rowOf('req-0022'))
  expect(failed.getByText('Failed').className).toContain('status--warning')
  expect(failed.getByText('DEPENDENCY_UNAVAILABLE')).toBeTruthy()
})

it('sends every filter to the event source', async () => {
  const load = vi.fn<Load>(() => Promise.resolve(page([])))
  render(<EventsPage load={load} />)
  await screen.findByText('No events found')
  const tank02 = instances.find(instance => instance.name === 'tank-02')!

  fireEvent.change(screen.getByLabelText('User'), { target: { value: 'viewer-1' } })
  fireEvent.change(screen.getByLabelText('Instance'), { target: { value: tank02.instanceId } })
  fireEvent.change(screen.getByLabelText('Category'), { target: { value: 'PROCESS' } })
  fireEvent.change(screen.getByLabelText('Correlation ID'), { target: { value: 'req-0024' } })
  fireEvent.click(screen.getByRole('button', { name: 'Apply' }))

  await waitFor(() => expect(load).toHaveBeenLastCalledWith({
    actorId: 'viewer-1',
    instanceId: tank02.instanceId,
    category: 'PROCESS',
    correlationId: 'req-0024',
    page: 1,
    pageSize: 20,
  }, expect.any(AbortSignal)))
})

it('shows the whole flow of a request when its correlation id is clicked', async () => {
  render(<EventsPage />)
  await screen.findByRole('table', { name: 'Audit events' })

  fireEvent.click(screen.getAllByRole('button', { name: 'Show flow req-0021' })[0])

  await waitFor(() => expect(screen.getAllByRole('button', { name: /^Show flow / })).toHaveLength(2))
  const table = within(screen.getByRole('table', { name: 'Audit events' }))
  expect(table.getByText('command.execute')).toBeTruthy()
  expect(table.getByText('instance.stop')).toBeTruthy()
  expect((screen.getByLabelText('Correlation ID') as HTMLInputElement).value).toBe('req-0021')
})

it('shows an empty state that explains whether filters are applied and can clear them', async () => {
  const load = vi.fn<Load>(() => Promise.resolve(page([])))
  render(<EventsPage load={load} />)

  expect(await screen.findByText('No events have been recorded yet.')).toBeTruthy()

  fireEvent.change(screen.getByLabelText('User'), { target: { value: 'nobody' } })
  fireEvent.click(screen.getByRole('button', { name: 'Apply' }))
  expect(await screen.findByText('No events match these filters.')).toBeTruthy()

  fireEvent.click(screen.getByRole('button', { name: 'Clear filters' }))
  await screen.findByText('No events have been recorded yet.')
  expect(load).toHaveBeenLastCalledWith(expect.objectContaining({ actorId: '', correlationId: '' }), expect.any(AbortSignal))
  expect((screen.getByLabelText('User') as HTMLInputElement).value).toBe('')
})

it('shows an error without pretending to succeed and loads again on retry', async () => {
  const load = vi.fn<Load>(() => Promise.resolve(page(byCorrelation('req-0019'))))
  load.mockRejectedValueOnce(new Error('Could not load events. Please try again.'))
  render(<EventsPage load={load} />)

  expect((await screen.findByRole('alert')).textContent).toContain('Could not load events. Please try again.')
  expect(screen.queryByRole('table')).toBeNull()

  fireEvent.click(screen.getByRole('button', { name: 'Retry' }))

  await screen.findByRole('table', { name: 'Audit events' })
  expect(screen.queryByRole('alert')).toBeNull()
  expect(load).toHaveBeenCalledTimes(2)
})

it('shows the previous and new state and the version of a configuration change', async () => {
  render(<EventsPage load={() => Promise.resolve(page(byCorrelation('req-0005')))} />)
  await screen.findByRole('table', { name: 'Audit events' })

  fireEvent.click(screen.getByRole('button', { name: 'Show details of alarm_rule.update' }))

  const details = screen.getByText('Previous state').closest('dl')!
  expect(details.textContent).toContain('"threshold": 85')
  expect(details.textContent).toContain('"threshold": 90')
  expect(within(details).getByText('8')).toBeTruthy()
  expect(screen.getByRole('button', { name: 'Hide details of alarm_rule.update' }).getAttribute('aria-expanded')).toBe('true')
})

it('moves between pages and keeps the filters', async () => {
  const items = Array.from({ length: 20 }, (_, index) => ({ ...mockEvents[0], eventId: 'event-' + index }))
  const load = vi.fn<Load>(query => Promise.resolve({ items, totalCount: 45, page: query.page, pageSize: 20 }))
  render(<EventsPage load={load} />)

  expect(await screen.findByText('45 events · Page 1 of 3')).toBeTruthy()
  expect((screen.getByRole('button', { name: 'Previous' }) as HTMLButtonElement).disabled).toBe(true)

  fireEvent.click(screen.getByRole('button', { name: 'Next' }))

  expect(await screen.findByText('45 events · Page 2 of 3')).toBeTruthy()
  expect(load).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2 }), expect.any(AbortSignal))
})
