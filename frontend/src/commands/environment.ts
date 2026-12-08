import { createHttpCommandApi } from './api'
import type { CommandFetch } from './api'
import type { DemoRole } from './demo'

const setting = import.meta.env.VITE_SC06_API_MODE
export const commandMode = import.meta.env.DEV && setting === 'backend-demo'
  ? 'backend-demo'
  : import.meta.env.DEV && setting !== 'http' ? 'mock' : 'http'

// The SC-12 client becomes available when its frontend is merged. The command API stays
// independent of token storage and can use a same-origin session in the meantime.
const auth = import.meta.glob<{ authFetch: CommandFetch }>('../auth/authFetch.ts', { eager: true })
const sameOriginFetch: CommandFetch = auth['../auth/authFetch.ts']?.authFetch ?? ((url, options) => fetch(url, options))

export const httpCommandApi = createHttpCommandApi(sameOriginFetch)

export function backendDemoCommandApi(role: DemoRole) {
  return createHttpCommandApi((url, options) => {
    const headers = new Headers(options?.headers)
    headers.set('X-SC06-Demo-Role', role)
    return fetch(url, { ...options, headers })
  })
}
