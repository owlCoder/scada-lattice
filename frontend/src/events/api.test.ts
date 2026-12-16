import { expect, it } from 'vitest'
import { listEvents } from './api'
import type { EventQuery } from './types'

const query = (values: Partial<EventQuery> = {}): EventQuery =>
  ({ actorId: '', instanceId: '', category: '', correlationId: '', page: 1, pageSize: 20, ...values })
const signal = () => new AbortController().signal

it('returns events newest first', async () => {
  const result = await listEvents(query(), signal())

  const times = result.items.map(event => Date.parse(event.occurredAt))
  expect(times).toEqual([...times].sort((a, b) => b - a))
  expect(result.totalCount).toBe(result.items.length)
})

it('combines filters and ignores surrounding spaces', async () => {
  const result = await listEvents(query({ actorId: ' viewer-1 ', category: 'PROCESS' }), signal())

  expect(result.items.length).toBeGreaterThan(0)
  expect(result.items.every(event => event.actorId === 'viewer-1' && event.category === 'PROCESS')).toBe(true)
  expect(result.items.every(event => event.outcome === 'DENIED' && event.reason === 'FORBIDDEN')).toBe(true)
})

it('links a command to its final result by correlation id', async () => {
  const result = await listEvents(query({ correlationId: 'req-0021' }), signal())

  expect(result.items.map(event => event.action)).toEqual(['instance.stop', 'command.execute'])
})

it('splits results into pages and reports the total', async () => {
  const first = await listEvents(query({ pageSize: 5 }), signal())
  const last = await listEvents(query({ pageSize: 5, page: 4 }), signal())

  expect(first.items).toHaveLength(5)
  expect(last.items).toHaveLength(first.totalCount - 15)
  expect(last.totalCount).toBe(first.totalCount)
})

it('stops when the request is aborted', async () => {
  const controller = new AbortController()
  const pending = listEvents(query(), controller.signal)
  controller.abort()

  await expect(pending).rejects.toMatchObject({ name: 'AbortError' })
})
