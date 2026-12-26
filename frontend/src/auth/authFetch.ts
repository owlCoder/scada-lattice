import { clearSession, getSession } from './session'

type Listener = () => void
const listeners = new Set<Listener>()

/** Runs when the server rejects the current token (expired or revoked). Returns an unsubscribe function. */
export function onUnauthenticated(listener: Listener) {
  listeners.add(listener)
  return () => {
    listeners.delete(listener)
  }
}

function headerRecord(headers: HeadersInit | undefined): Record<string, string> {
  if (!headers) return {}
  if (headers instanceof Headers) return Object.fromEntries(headers.entries())
  if (Array.isArray(headers)) return Object.fromEntries(headers)
  return { ...headers }
}

/**
 * fetch that sends the signed-in user's token. Without a session the request is sent exactly as given.
 * Hiding buttons in the UI is not access control: the server checks every request.
 */
export async function authFetch(input: string, init?: RequestInit): Promise<Response> {
  const session = getSession()
  if (!session) return init === undefined ? fetch(input) : fetch(input, init)

  const response = await fetch(input, {
    ...init,
    headers: { ...headerRecord(init?.headers), Authorization: 'Bearer ' + session.accessToken },
  })
  if (response.status === 401) {
    clearSession()
    listeners.forEach(listener => listener())
  }
  return response
}
