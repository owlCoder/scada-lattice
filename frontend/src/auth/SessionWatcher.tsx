import { useEffect } from 'react'
import { useNavigate } from 'react-router-dom'
import { onUnauthenticated } from './authFetch'

/** Sends the user back to sign-in when the server rejects their token. Renders nothing. */
export function SessionWatcher() {
  const navigate = useNavigate()
  useEffect(() => onUnauthenticated(() => navigate('/', { replace: true })), [navigate])
  return null
}
