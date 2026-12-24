import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { login, LoginError } from './api'
import { authFetch, onUnauthenticated } from './authFetch'
import { clearSession, getSession, saveSession } from './session'

const future = () => new Date(Date.now() + 60 * 60 * 1000).toISOString()

beforeEach(() => clearSession())
afterEach(() => {
  clearSession()
  vi.unstubAllGlobals()
})

it('stores the session after a successful login and sends the token afterwards', async () => {
  const fetcher = vi.fn()
    .mockResolvedValueOnce(Response.json({ tokenType: 'Bearer', accessToken: 'jwt-1', expiresAt: future(), userId: 'sc12-operator' }))
    .mockResolvedValueOnce(Response.json({ projects: [] }))
  vi.stubGlobal('fetch', fetcher)

  const session = await login('sc12-operator', 'secret')
  await authFetch('/api/v1/projects', { headers: { 'Idempotency-Key': 'k1' } })

  expect(session.userId).toBe('sc12-operator')
  expect(JSON.parse(fetcher.mock.calls[0][1].body)).toEqual({ userId: 'sc12-operator', password: 'secret' })
  expect(fetcher.mock.calls[1][1].headers).toEqual({ 'Idempotency-Key': 'k1', Authorization: 'Bearer jwt-1' })
})

it('reports a wrong password without storing anything', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json(
    { error: { code: 'UNAUTHENTICATED', correlationId: 'c-42' } }, { status: 401 })))

  const failure = await login('sc12-operator', 'wrong').catch((error: unknown) => error)

  expect(failure).toBeInstanceOf(LoginError)
  expect((failure as LoginError).message).toBe('User ID or password is incorrect.')
  expect((failure as LoginError).correlationId).toBe('c-42')
  expect(getSession()).toBeNull()
})

it('sends requests unchanged when nobody is signed in', async () => {
  const fetcher = vi.fn().mockResolvedValue(Response.json({}))
  vi.stubGlobal('fetch', fetcher)

  await authFetch('/api/v1/projects/1/export')

  expect(fetcher.mock.calls[0]).toEqual(['/api/v1/projects/1/export'])
})

it('drops a rejected token and tells the app to return to sign-in', async () => {
  saveSession({ accessToken: 'jwt-old', expiresAt: future(), userId: 'sc12-viewer' })
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 401 })))
  const signedOut = vi.fn()
  const stop = onUnauthenticated(signedOut)

  const response = await authFetch('/api/v1/projects')
  stop()

  expect(response.status).toBe(401)
  expect(signedOut).toHaveBeenCalledOnce()
  expect(getSession()).toBeNull()
})

it('ignores an expired session', () => {
  saveSession({ accessToken: 'jwt-old', expiresAt: new Date(Date.now() - 1000).toISOString(), userId: 'sc12-viewer' })

  expect(getSession()).toBeNull()
})
