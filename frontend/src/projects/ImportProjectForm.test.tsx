import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { ImportProjectForm } from './ImportProjectForm'
import { downloadProject } from './api'

afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks() })

function setup() {
  const fetcher = vi.fn()
  const imported = vi.fn()
  vi.stubGlobal('fetch', fetcher)
  render(<ImportProjectForm onImported={imported} onRefresh={vi.fn()} />)
  const select = (file: File) => fireEvent.change(screen.getByLabelText('Project export file'), { target: { files: [file] } })
  const submit = () => fireEvent.click(screen.getByRole('button', { name: 'Import project' }))
  return { fetcher, imported, select, submit }
}

it('sends the original file and repeats an uncertain import with the same key', async () => {
  const { fetcher, imported, select, submit } = setup()
  const file = new File(['{"value":1.0}'], 'project.json')
  select(file)
  fireEvent.change(screen.getByLabelText(/New project name/), { target: { value: 'Imported A' } })
  fetcher.mockRejectedValueOnce(new Error()).mockResolvedValueOnce(Response.json({ projectId: 'abc', configVersion: 1, status: 'CREATED' }))
  submit()
  await screen.findByText(/Could not confirm import/)
  submit()
  await waitFor(() => expect(imported).toHaveBeenCalledOnce())
  const [url, options] = fetcher.mock.calls[0]
  expect(url).toBe('/api/v1/projects/import?name=Imported+A')
  expect(options.body).toBe(file)
  expect(options.headers['Idempotency-Key']).toBeTruthy()
  expect(fetcher.mock.calls[1]).toEqual(fetcher.mock.calls[0])
})

it('shows unsupported version and field errors without reporting success', async () => {
  const { fetcher, imported, select, submit } = setup()
  select(new File(['{}'], 'unknown.json'))
  fetcher.mockResolvedValueOnce(Response.json({ error: { details: { domainCode: 'UNSUPPORTED_SCHEMA_VERSION' } } }, { status: 422 }))
  submit()
  await screen.findByText(/unsupported schema version/)
  fetcher.mockResolvedValueOnce(Response.json({ error: { correlationId: 'req-1', details: {
    reasonCode: 'IMPORT_FORMAT_INVALID', errors: [{ path: '$.source', message: 'Missing source.' }],
  } } }, { status: 400 }))
  submit()
  await screen.findByText('$.source — Missing source.')
  expect(screen.getByText('Reference: req-1')).toBeTruthy()
  expect(imported).not.toHaveBeenCalled()
})

it('rejects oversized files locally', async () => {
  const { fetcher, select, submit } = setup()
  const file = new File([], 'large.json')
  Object.defineProperty(file, 'size', { value: 10 * 1024 * 1024 + 1 })
  select(file)
  submit()
  expect(screen.getByText(/10 MB or less/)).toBeTruthy()
  expect(fetcher).not.toHaveBeenCalled()
})

it('downloads the returned attachment using the server filename', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('{}', { headers: { 'Content-Disposition': 'attachment; filename="my-project.json"' } })))
  vi.stubGlobal('URL', { createObjectURL: () => 'blob:export', revokeObjectURL: vi.fn() })
  vi.useFakeTimers()
  try {
    let filename = ''
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) { filename = this.download })
    await downloadProject('abc')
    expect(filename).toBe('my-project.json')
    vi.runAllTimers()
    expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:export')
  } finally { vi.useRealTimers() }
})
