import { saveSession, type Session } from './session'

export class LoginError extends Error {
  status: number
  correlationId?: string

  constructor(status: number, message: string, correlationId?: string) {
    super(message)
    this.status = status
    this.correlationId = correlationId
  }
}

const messages: Record<number, string> = {
  400: 'Enter a valid user ID and password.',
  401: 'User ID or password is incorrect.',
}

/** Signs in and stores the session. The response has no role: roles are per project. */
export async function login(userId: string, password: string): Promise<Session> {
  let response: Response
  try {
    response = await fetch('/api/v1/auth/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ userId, password }),
    })
  } catch {
    throw new LoginError(0, 'Could not reach the server. Check your connection and try again.')
  }

  if (!response.ok) {
    const body = await response.json().catch(() => null) as { error?: { correlationId?: string } } | null
    throw new LoginError(response.status, messages[response.status] ?? 'Sign-in failed. Please try again.',
      body?.error?.correlationId)
  }

  const body = await response.json() as Session
  const session = { accessToken: body.accessToken, expiresAt: body.expiresAt, userId: body.userId }
  saveSession(session)
  return session
}
