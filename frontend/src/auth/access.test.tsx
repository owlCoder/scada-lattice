import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, render, screen } from '@testing-library/react'
import { getProjectAccess } from './access'
import { PermissionButton } from './PermissionButton'
import { ProjectAccessSummary } from './ProjectAccessSummary'
import { clearSession, saveSession } from './session'

const future = () => new Date(Date.now() + 60 * 60 * 1000).toISOString()
const operatorInA = { projectId: 'a', role: 'Operator', permissions: ['ProjectRead', 'CommandExecute', 'AlarmAck'] }
const viewerInB = { projectId: 'b', role: 'Viewer', permissions: ['ProjectRead'] }

afterEach(() => {
  cleanup()
  clearSession()
  vi.unstubAllGlobals()
})

it('asks the server for the role in the project, with the token', async () => {
  saveSession({ accessToken: 'jwt-1', expiresAt: future(), userId: 'sc12-operator' })
  const fetcher = vi.fn().mockResolvedValue(Response.json(operatorInA))
  vi.stubGlobal('fetch', fetcher)

  const access = await getProjectAccess('a')

  expect(access?.role).toBe('Operator')
  expect(fetcher.mock.calls[0][0]).toBe('/api/v1/projects/a/me')
  expect(fetcher.mock.calls[0][1].headers.Authorization).toBe('Bearer jwt-1')
})

it('treats a project without a role as no access', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json(
    { error: { code: 'NOT_FOUND', correlationId: 'c-1' } }, { status: 404 })))

  expect(await getProjectAccess('b')).toBeNull()
})

it('shows what the role allows and what it does not', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json(operatorInA)))

  render(<ProjectAccessSummary projectId="a" />)

  expect((await screen.findByRole('heading')).textContent).toBe('Your role: Operator')
  const [allowed, denied] = screen.getAllByRole('list')
  expect(allowed.textContent).toContain('Send commands')
  expect(allowed.textContent).not.toContain('Edit screens')
  expect(denied.textContent).toContain('Edit screens')
})

it('does not carry a role over when the project changes', async () => {
  const fetcher = vi.fn()
    .mockResolvedValueOnce(Response.json(operatorInA))
    .mockReturnValueOnce(new Promise(() => {}))
  vi.stubGlobal('fetch', fetcher)

  const { rerender } = render(<ProjectAccessSummary projectId="a" />)
  await screen.findByText('Operator')
  rerender(<ProjectAccessSummary projectId="b" />)

  expect(screen.getByRole('status').textContent).toBe('Loading your permissions…')
  expect(screen.queryByText('Operator')).toBeNull()
  expect(fetcher.mock.calls[1][0]).toBe('/api/v1/projects/b/me')
})

it('says so when the user has no role in the project', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 404 })))

  render(<ProjectAccessSummary projectId="b" />)

  await screen.findByText('You have no role in this project.')
})

it('disables a button the role does not allow and explains why', () => {
  const can = (permission: string) => viewerInB.permissions.includes(permission)
  const send = vi.fn()

  render(<>
    <PermissionButton permission="CommandExecute" can={can} onClick={send}>Start pump</PermissionButton>
    <PermissionButton permission="ProjectRead" can={can}>Open</PermissionButton>
  </>)

  const start = screen.getByRole('button', { name: 'Start pump' }) as HTMLButtonElement
  expect(start.disabled).toBe(true)
  expect(start.title).toBe('Your role in this project does not allow this: Send commands.')
  start.click()
  expect(send).not.toHaveBeenCalled()
  expect((screen.getByRole('button', { name: 'Open' }) as HTMLButtonElement).disabled).toBe(false)
})
