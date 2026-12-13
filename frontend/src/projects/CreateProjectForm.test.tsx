import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { CreateProjectForm } from './CreateProjectForm'
import { ProjectHistory } from './ProjectHistory'

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

function setup() {
  const post = vi.fn()
  const created = vi.fn()
  const refresh = vi.fn()
  vi.stubGlobal('fetch', post)
  render(<CreateProjectForm onCreated={created} onRefresh={refresh} />)
  const change = (value: string) => fireEvent.change(screen.getByLabelText('Project name'), { target: { value } })
  const submit = () => fireEvent.click(screen.getByRole('button', { name: 'Create project' }))
  return { post, created, refresh, change, submit }
}

it('shows an inline error before sending an empty name', () => {
  const { post, submit } = setup()
  submit()
  expect(screen.getByRole('alert').textContent).toBe('Enter a project name.')
  expect(post).not.toHaveBeenCalled()
})

it('keeps the same key after a network failure and reports the created project', async () => {
  const { post, created, change, submit } = setup()
  const result = { projectId: 'project-1', configVersion: 1, status: 'CREATED' }
  post.mockRejectedValueOnce(new Error()).mockResolvedValueOnce(Response.json(result, { status: 201 }))
  change('  New plant  ')
  submit()
  await screen.findByText(/Could not confirm creation/)
  submit()
  await waitFor(() => expect(created).toHaveBeenCalledWith(result))
  expect(post.mock.calls[0][1]).toEqual(post.mock.calls[1][1])
  expect(JSON.parse(post.mock.calls[0][1].body)).toEqual({ name: 'New plant' })
  expect(post.mock.calls[0][1].headers['Idempotency-Key']).toBeTruthy()
})

it('marks a duplicate name, offers refresh and uses a new key for an edited name', async () => {
  const { post, refresh, change, submit } = setup()
  post.mockResolvedValueOnce(Response.json({ error: { details: { domainCode: 'DUPLICATE_PROJECT_NAME' } } }, { status: 409 }))
  post.mockResolvedValueOnce(Response.json({}, { status: 403 }))
  change('North Plant')
  submit()
  await screen.findByText(/already have a project/)
  fireEvent.click(screen.getByRole('button', { name: 'Refresh projects' }))
  expect(refresh).toHaveBeenCalledOnce()
  change('New Plant')
  submit()
  await screen.findByText(/do not have permission/)
  expect(post.mock.calls[0][1].headers['Idempotency-Key']).not.toBe(post.mock.calls[1][1].headers['Idempotency-Key'])
})

it('loads the selected project and renders its configuration history', async () => {
  const fetchProject = vi.fn().mockResolvedValue(Response.json({
    projectId: 'project-1', name: 'Primer postrojenja', configVersion: 1,
    versions: [{ version: 1, changedBy: 'operator-2', occurredAt: '2026-12-02T12:00:00Z', reason: 'CREATED' }],
  }))
  vi.stubGlobal('fetch', fetchProject)
  render(<ProjectHistory id="project-1" />)
  await screen.findByText('Primer postrojenja')
  expect(screen.getByText('v1 · CREATED')).toBeTruthy()
  expect(fetchProject.mock.calls[0][0]).toBe('/api/v1/projects/project-1')
})

it('copies the selected project and retries an uncertain response with the same key', async () => {
  const result = { projectId: 'copy-id', configVersion: 1, status: 'COPIED' }
  const post = vi.fn().mockRejectedValueOnce(new Error()).mockResolvedValueOnce(Response.json(result, { status: 201 }))
  const saved = vi.fn()
  vi.stubGlobal('fetch', post)
  render(<CreateProjectForm source={{ projectId: 'source-id', name: 'Plant' }} onCreated={saved} onRefresh={vi.fn()} />)
  const submit = screen.getByRole('button', { name: 'Copy project' })
  fireEvent.click(submit)
  await screen.findByText(/Could not confirm copying/)
  fireEvent.click(submit)
  await waitFor(() => expect(saved).toHaveBeenCalledWith(result))
  expect(post.mock.calls[0][0]).toBe('/api/v1/projects/source-id/copy')
  expect(JSON.parse(post.mock.calls[0][1].body)).toEqual({ name: 'Plant (copy)' })
  expect(post.mock.calls[0][1].headers['Idempotency-Key']).toBeTruthy()
  expect(post.mock.calls[1]).toEqual(post.mock.calls[0])
})
