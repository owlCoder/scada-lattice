import { afterEach, expect, it, vi } from 'vitest'
import { EventsRequestError, searchEvents } from './api'
import { mockEvents } from './mockEvents'
import type { EventSearch } from './types'

afterEach(() => vi.unstubAllGlobals())

const projectId = '16567608-cf84-4186-820b-214944cb0000'
const search = (values: Partial<EventSearch> = {}): EventSearch =>
  ({ projectId, actorId: '', instanceId: '', category: '', correlationId: '', page: 1, pageSize: 20, ...values })
const signal = () => new AbortController().signal

function stubFetch(response: Response) {
  const fetch = vi.fn(() => Promise.resolve(response))
  vi.stubGlobal('fetch', fetch)
  return fetch
}

function requestedUrl(fetch: ReturnType<typeof stubFetch>) {
  return new URL(String((fetch.mock.calls[0] as unknown[])[0]), 'http://localhost')
}

it('asks for one page of a project and returns the response', async () => {
  const body = { items: mockEvents.slice(0, 2), totalCount: 7, page: 2, pageSize: 2 }
  const fetch = stubFetch(Response.json(body))

  const result = await searchEvents(search({ page: 2, pageSize: 2 }), signal())

  const url = requestedUrl(fetch)
  expect(url.pathname).toBe('/api/v1/events')
  expect(Object.fromEntries(url.searchParams)).toEqual({ projectId, page: '2', pageSize: '2' })
  expect(result).toEqual(body)
})

it('sends only the filters that are set, without surrounding spaces', async () => {
  const fetch = stubFetch(Response.json({ items: [], totalCount: 0, page: 1, pageSize: 20 }))

  await searchEvents(search({ actorId: ' viewer-1 ', category: 'PROCESS', correlationId: 'req-0019', instanceId: '  ' }), signal())

  expect(Object.fromEntries(requestedUrl(fetch).searchParams)).toEqual({
    projectId, page: '1', pageSize: '20', actorId: 'viewer-1', category: 'PROCESS', correlationId: 'req-0019',
  })
})

it('reads the audit reason code of a rejected query from the error details', async () => {
  stubFetch(Response.json({
    error: { code: 'VALIDATION_ERROR', correlationId: 'req-0042', details: { reasonCode: 'AUDIT_QUERY_INVALID' } },
  }, { status: 400 }))

  const error = await searchEvents(search(), signal()).catch((reason: unknown) => reason)

  expect(error).toBeInstanceOf(EventsRequestError)
  expect(error).toMatchObject({
    status: 400,
    reason: 'AUDIT_QUERY_INVALID',
    correlationId: 'req-0042',
    message: 'These filters cannot be used. Check them and try again.',
  })
})

it.each([
  [401, 'Sign in to view events.'],
  [403, 'You do not have permission to view these events.'],
  [404, 'This project is unavailable.'],
  [503, 'Could not load events. Please try again.'],
])('explains a %i response without revealing details', async (status, message) => {
  stubFetch(new Response('not json', { status }))

  await expect(searchEvents(search(), signal())).rejects.toMatchObject({ status, message })
})

it('passes the abort signal to the request', async () => {
  const fetch = stubFetch(Response.json({ items: [], totalCount: 0, page: 1, pageSize: 20 }))
  const controller = new AbortController()

  await searchEvents(search(), controller.signal)

  expect((fetch.mock.calls[0] as unknown[])[1]).toEqual({ signal: controller.signal })
})
