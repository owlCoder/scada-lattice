import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { ProjectSimulators } from './ProjectSimulators'

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

const tankA = { instanceId: 'instance-a', projectId: 'project-1', definitionId: 'tank-model', name: 'Tank A', state: 'READY', stateVersion: 1, parameters: { capacityM3: 10, initialM3: 4 } }
const tankB = { ...tankA, instanceId: 'instance-b', name: 'Tank B' }

// Answers by URL and method; removeReply is what DELETE returns.
function setup(removeReply: () => Response) {
  let instances = [tankA, tankB]
  const fetcher = vi.fn(async (url: string, options?: RequestInit) => {
    if (url.endsWith('/definitions')) return Response.json({ definitions: [] })
    if (options?.method !== 'DELETE') return Response.json({ instances })
    const reply = removeReply()
    if (reply.ok) instances = [tankB]
    return reply
  })
  const changed = vi.fn()
  vi.stubGlobal('fetch', fetcher)
  render(<ProjectSimulators projectId="project-1" projectName="North Plant" onChanged={changed} />)
  const listCalls = () => fetcher.mock.calls.filter(call => call[0] === '/api/v1/simulators/instances?projectId=project-1')
  return { fetcher, changed, listCalls }
}

it('lists the instances of the project', async () => {
  const { listCalls } = setup(() => Response.json({}))
  await screen.findByText('Tank A')
  expect(screen.getByText('Tank B')).toBeTruthy()
  expect(screen.getAllByText('tank-model · READY')).toHaveLength(2)
  expect(screen.getAllByText('capacityM3 = 10, initialM3 = 4')).toHaveLength(2)
  expect(listCalls()).toHaveLength(1)
})

it('removes an instance with DELETE and reloads the list', async () => {
  const { fetcher, changed, listCalls } = setup(() => Response.json({ instanceId: 'instance-a', projectConfigVersion: 3, removedTagCount: 2 }))
  fireEvent.click(await screen.findByRole('button', { name: 'Remove Tank A' }))
  await waitFor(() => expect(screen.queryByText('Tank A')).toBeNull())
  expect(screen.getByText('Tank B')).toBeTruthy()
  const remove = fetcher.mock.calls.find(call => call[1]?.method === 'DELETE')!
  expect(remove[0]).toBe('/api/v1/simulators/instances/instance-a?projectId=project-1')
  expect(listCalls()).toHaveLength(2)
  expect(changed).toHaveBeenCalledOnce()
})

it('keeps the instance and shows a message when remove fails', async () => {
  const { changed } = setup(() => Response.json({ error: { code: 'NOT_FOUND', correlationId: 'req-9', details: { domainCode: 'INSTANCE_NOT_FOUND' } } }, { status: 404 }))
  fireEvent.click(await screen.findByRole('button', { name: 'Remove Tank A' }))
  await screen.findByText('This project or instance is unavailable. Reference: req-9')
  expect(screen.getByText('Tank A')).toBeTruthy()
  expect(changed).not.toHaveBeenCalled()
})