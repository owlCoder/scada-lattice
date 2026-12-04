import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import LoginPage from './LoginPage'
import { clearSession, getSession } from '../auth/session'

afterEach(() => {
  cleanup()
  clearSession()
  vi.unstubAllGlobals()
})

function setup() {
  render(<MemoryRouter initialEntries={['/']}>
    <Routes>
      <Route path="/" element={<LoginPage />} />
      <Route path="/dashboard" element={<p>Dashboard page</p>} />
    </Routes>
  </MemoryRouter>)
  const type = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } })
  const submit = () => fireEvent.click(screen.getByRole('button', { name: /Log in/ }))
  return { type, submit }
}

it('starts with empty fields and asks for both values before sending', () => {
  const fetcher = vi.fn()
  vi.stubGlobal('fetch', fetcher)
  const { submit } = setup()

  expect((screen.getByLabelText('User ID') as HTMLInputElement).value).toBe('')
  expect((screen.getByLabelText('Password') as HTMLInputElement).value).toBe('')
  submit()

  expect(screen.getByRole('alert').textContent).toContain('Enter your user ID and password')
  expect(fetcher).not.toHaveBeenCalled()
})

it('shows the server error and clears the password after a failed sign-in', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json(
    { error: { code: 'UNAUTHENTICATED', correlationId: 'c-7' } }, { status: 401 })))
  const { type, submit } = setup()

  type('User ID', 'sc12-viewer')
  type('Password', 'wrong')
  submit()

  expect((await screen.findByRole('alert')).textContent).toContain('User ID or password is incorrect. Reference: c-7')
  expect((screen.getByLabelText('Password') as HTMLInputElement).value).toBe('')
  expect(getSession()).toBeNull()
})

it('signs in and opens the dashboard', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json({
    tokenType: 'Bearer', accessToken: 'jwt-1', expiresAt: new Date(Date.now() + 3_600_000).toISOString(), userId: 'sc12-viewer',
  })))
  const { type, submit } = setup()

  type('User ID', '  sc12-viewer ')
  type('Password', 'secret')
  submit()

  await screen.findByText('Dashboard page')
  expect(getSession()?.userId).toBe('sc12-viewer')
})
