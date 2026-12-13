import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import TrendsPage from './TrendsPage'
import type { HistoryQuery, TagHistoryResponse } from './types'

vi.mock('./TrendChart', () => ({ default: () => null }))
afterEach(cleanup)

const instances = [{ instanceId: 'i1', name: 'tank-01' }, { instanceId: 'i2', name: 'tank-02' }]
const loadInstances = async () => instances

async function loadHistory(query: HistoryQuery): Promise<TagHistoryResponse> {
  const source = { tagId: query.instanceId + '-level', key: 'level', sourceKind: 'simulator', sourceId: query.instanceId }
  return {
    projectId: query.projectId, instanceId: query.instanceId, timeField: query.timeField, aggregation: query.aggregation,
    limit: 10_000, truncated: false, buckets: [], tags: [{ ...source, dataType: 'float', unit: '%' }],
    readings: [{ ...source, value: 50, quality: 'GOOD', sequence: 1, simulatedAtSeconds: 1, receivedAt: '2026-12-12T10:00:00Z' }],
  }
}

it('exports the shown instance', async () => {
  const download = vi.fn().mockResolvedValue(undefined)
  render(<TrendsPage projectId="p1" loadInstances={loadInstances} loadHistory={loadHistory} downloadCsv={download} />)
  await screen.findByRole('button', { name: 'Export CSV' })
  fireEvent.change(screen.getByLabelText('Simulator instance'), { target: { value: 'i2' } })
  fireEvent.click(await screen.findByRole('button', { name: 'Export CSV' }))
  await waitFor(() => expect(download).toHaveBeenCalledWith(expect.objectContaining({ projectId: 'p1', instanceId: 'i2' })))
})

it('shows why an export failed and allows another try', async () => {
  const download = vi.fn().mockRejectedValue(new Error('Narrow the range or the tags.'))
  render(<TrendsPage projectId="p1" loadInstances={loadInstances} loadHistory={loadHistory} downloadCsv={download} />)
  fireEvent.click(await screen.findByRole('button', { name: 'Export CSV' }))
  expect((await screen.findByRole('alert')).textContent).toContain('Narrow the range or the tags.')
  expect((screen.getByRole('button', { name: 'Export CSV' }) as HTMLButtonElement).disabled).toBe(false)
})

it('offers no export when nothing was recorded', async () => {
  const empty = async (query: HistoryQuery) => ({ ...await loadHistory(query), readings: [] })
  render(<TrendsPage projectId="p1" loadInstances={loadInstances} loadHistory={empty} />)
  await screen.findByText('No readings')
  expect(screen.queryByRole('button', { name: 'Export CSV' })).toBeNull()
})
