// The access token lives in memory, with a sessionStorage copy so a page reload keeps the user signed in.
// sessionStorage is cleared when the tab closes. The token never goes into a URL or localStorage.

export type Session = { accessToken: string; expiresAt: string; userId: string }

const storageKey = 'scadalattice.session'
let current: Session | null | undefined

function isSession(value: unknown): value is Session {
  const session = value as Session | null
  return typeof session?.accessToken === 'string'
    && typeof session.expiresAt === 'string'
    && typeof session.userId === 'string'
}

function load(): Session | null {
  if (current !== undefined) return current
  try {
    const parsed: unknown = JSON.parse(sessionStorage.getItem(storageKey) ?? 'null')
    current = isSession(parsed) ? parsed : null
  } catch {
    current = null
  }
  return current
}

/** Returns the signed-in session, or null when there is none or it has expired. */
export function getSession(now = Date.now()): Session | null {
  const session = load()
  if (!session) return null
  if (!(Date.parse(session.expiresAt) > now)) {
    clearSession()
    return null
  }
  return session
}

export function saveSession(session: Session) {
  current = session
  try {
    sessionStorage.setItem(storageKey, JSON.stringify(session))
  } catch {
    // Storage can be unavailable; the session then lasts until the page reloads.
  }
}

export function clearSession() {
  current = null
  try {
    sessionStorage.removeItem(storageKey)
  } catch {
    // Nothing stored.
  }
}
