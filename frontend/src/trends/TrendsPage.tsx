import { lazy, Suspense, useEffect, useState, type FormEvent } from 'react'
import Icon from '../components/ui/Icon'
import { downloadHistoryCsv, getTagHistory, HistoryRequestError, listInstances } from './api'
import {
  aggregations, buildQuery, defaultFilters, filterFieldOf, rangePresets,
  type FilterErrors, type Filters,
} from './filters'
import type { HistoryBucket, HistoryQuery, HistoryReading, HistoryTag, InstanceOption, Quality, TagHistoryResponse, TimeField } from './types'
import './TrendsPage.css'

const TrendChart = lazy(() => import('./TrendChart'))

type Load<T> = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'ready'; result: T }

type TrendsPageProps = {
  projectId?: string
  loadInstances?: typeof listInstances
  loadHistory?: typeof getTagHistory
  downloadCsv?: typeof downloadHistoryCsv
}

const qualityLabels: Record<Quality, string> = {
  GOOD: 'Good',
  UNCERTAIN: 'Uncertain',
  BAD: 'Bad',
  STALE: 'Stale',
}

const utc = new Intl.DateTimeFormat('en-GB', {
  hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23', timeZone: 'UTC',
})

export default function TrendsPage({
  projectId, loadInstances = listInstances, loadHistory = getTagHistory, downloadCsv = downloadHistoryCsv,
}: TrendsPageProps) {
  const [instances, setInstances] = useState<Load<InstanceOption[]>>({ kind: 'loading' })
  const [instanceId, setInstanceId] = useState('')
  const [tags, setTags] = useState<HistoryTag[]>([])
  const [draft, setDraft] = useState<Filters>(defaultFilters)
  const [applied, setApplied] = useState<Filters>(defaultFilters)
  const [errors, setErrors] = useState<FilterErrors>({})
  const [history, setHistory] = useState<Load<TagHistoryResponse>>({ kind: 'loading' })
  const [shownQuery, setShownQuery] = useState<HistoryQuery>()
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    if (!projectId) return
    const controller = new AbortController()
    loadInstances(projectId, controller.signal).then(result => {
      if (controller.signal.aborted) return
      setInstances({ kind: 'ready', result })
      setInstanceId(current => current || result[0]?.instanceId || '')
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) setInstances({ kind: 'error', message: messageOf(error, 'Could not load instances.') })
    })
    return () => controller.abort()
  }, [projectId, loadInstances])

  useEffect(() => {
    if (!projectId || !instanceId) return
    const { query } = buildQuery(projectId, instanceId, applied, Date.now())
    if (!query) return
    const controller = new AbortController()
    loadHistory(query, controller.signal).then(result => {
      if (controller.signal.aborted) return
      setHistory({ kind: 'ready', result })
      setShownQuery(query)
      if (query.tagIds.length === 0) setTags(result.tags)
    }).catch((error: unknown) => {
      if (controller.signal.aborted) return
      const field = error instanceof HistoryRequestError ? filterFieldOf(error.field) : undefined
      if (field) setErrors({ [field]: messageOf(error, 'Invalid value.') })
      setHistory({ kind: 'error', message: messageOf(error, 'Could not load signal history.') })
    })
    return () => controller.abort()
  }, [projectId, instanceId, applied, attempt, loadHistory])

  function reload() {
    setHistory({ kind: 'loading' })
    setAttempt(value => value + 1)
  }

  function selectInstance(next: string) {
    setInstanceId(next)
    setTags([])
    setDraft(current => ({ ...current, tagIds: [] }))
    setApplied(current => ({ ...current, tagIds: [] }))
    setHistory({ kind: 'loading' })
  }

  function edit(change: Partial<Filters>) {
    setDraft(current => ({ ...current, ...change }))
    setErrors({})
  }

  function changeTimeField(timeField: TimeField) {
    edit(draft.range === 'custom' ? { timeField, from: '', to: '' } : { timeField })
  }

  function toggleTag(tagId: string) {
    const selected = draft.tagIds.length ? draft.tagIds : tags.map(tag => tag.tagId)
    const next = selected.includes(tagId) ? selected.filter(id => id !== tagId) : [...selected, tagId]
    edit({ tagIds: next.length === tags.length ? [] : next })
  }

  function submit(event: FormEvent) {
    event.preventDefault()
    if (!projectId || !instanceId) return
    const result = buildQuery(projectId, instanceId, draft, Date.now())
    setErrors(result.errors)
    if (!result.query) return
    setApplied(draft)
    reload()
  }

  function reset() {
    const next = { ...defaultFilters }
    setDraft(next)
    setErrors({})
    setApplied(next)
    reload()
  }

  if (!projectId) {
    return <div className="trends-page">
      <Heading />
      <div className="empty-state" role="status">
        <div className="empty-icon"><Icon name="chart" size={24} /></div>
        <h2>No project open</h2>
        <p>Open a project to see the history of its signals.</p>
      </div>
    </div>
  }

  const custom = draft.range === 'custom'
  const simulated = draft.timeField === 'simulatedAt'
  const isChecked = (tagId: string) => draft.tagIds.length === 0 || draft.tagIds.includes(tagId)
  const checkedCount = draft.tagIds.length || tags.length
  const sourceName = instances.kind === 'ready'
    ? instances.result.find(instance => instance.instanceId === instanceId)?.name ?? instanceId
    : instanceId

  return <div className="trends-page">
    <Heading />

    <form className="toolbar trends-filters" aria-label="Filter signal history" onSubmit={submit} noValidate>
      <div className="trends-filter-row">
        <label className="field">
          <span>Simulator instance</span>
          <select
            value={instanceId}
            disabled={instances.kind !== 'ready' || instances.result.length === 0}
            onChange={event => selectInstance(event.target.value)}
          >
            {instances.kind === 'loading' && <option value="">Loading instances…</option>}
            {instances.kind === 'ready' && instances.result.length === 0 && <option value="">No instances</option>}
            {instances.kind === 'ready' && instances.result.map(instance =>
              <option key={instance.instanceId} value={instance.instanceId}>{instance.name}</option>)}
          </select>
        </label>

        <label className="field">
          <span>Period</span>
          <select value={draft.range} onChange={event => edit({ range: event.target.value as Filters['range'] })}>
            {rangePresets.map(preset => <option key={preset.value} value={preset.value}>{preset.label}</option>)}
          </select>
        </label>

        <label className="field">
          <span>Time axis</span>
          <select value={draft.timeField} onChange={event => changeTimeField(event.target.value as TimeField)}>
            <option value="receivedAt">Real time (UTC)</option>
            <option value="simulatedAt">Simulation time</option>
          </select>
        </label>

        <label className="field">
          <span>Aggregation</span>
          <select value={draft.aggregation} onChange={event => edit({ aggregation: event.target.value as Filters['aggregation'] })}>
            {aggregations.map(item => <option key={item.value} value={item.value}>{item.label}</option>)}
          </select>
        </label>

        {draft.aggregation !== 'raw' && <label className={'field trends-field--short' + (errors.bucketSeconds ? ' field--error' : '')}>
          <span>Interval (s)</span>
          <input
            type="number"
            min="1"
            value={draft.bucketSeconds}
            aria-invalid={Boolean(errors.bucketSeconds)}
            onChange={event => edit({ bucketSeconds: event.target.value })}
          />
          {errors.bucketSeconds && <small>{errors.bucketSeconds}</small>}
        </label>}
      </div>

      {custom && <div className="trends-filter-row">
        <label className={'field' + (errors.from ? ' field--error' : '')}>
          <span>{simulated ? 'From (simulation seconds)' : 'From (UTC)'}</span>
          <input
            type={simulated ? 'number' : 'datetime-local'}
            min={simulated ? '0' : undefined}
            step={simulated ? 'any' : '1'}
            value={draft.from}
            aria-invalid={Boolean(errors.from)}
            onChange={event => edit({ from: event.target.value })}
          />
          {errors.from && <small>{errors.from}</small>}
        </label>
        <label className={'field' + (errors.to ? ' field--error' : '')}>
          <span>{simulated ? 'To (simulation seconds)' : 'To (UTC)'}</span>
          <input
            type={simulated ? 'number' : 'datetime-local'}
            min={simulated ? '0' : undefined}
            step={simulated ? 'any' : '1'}
            value={draft.to}
            aria-invalid={Boolean(errors.to)}
            onChange={event => edit({ to: event.target.value })}
          />
          {errors.to && <small>{errors.to}</small>}
        </label>
      </div>}

      {tags.length > 0 && <fieldset className="trends-tags">
        <legend>Signals</legend>
        {tags.map(tag => <label key={tag.tagId} className="trends-tag">
          <input
            type="checkbox"
            checked={isChecked(tag.tagId)}
            disabled={isChecked(tag.tagId) && checkedCount === 1}
            onChange={() => toggleTag(tag.tagId)}
          />
          <span className="mono">{tag.key}</span>
          {tag.unit && <small>{tag.unit}</small>}
        </label>)}
      </fieldset>}

      <div className="trends-filter-actions">
        <button type="submit" className="button button--primary" disabled={!instanceId}><Icon name="filter" size={14} />Apply</button>
        <button type="button" className="button" disabled={!instanceId} onClick={reset}>Reset</button>
      </div>
    </form>

    {instances.kind === 'error' && <div className="inline-error" role="alert">
      <Icon name="warning" size={14} />
      <span>{instances.message}</span>
    </div>}

    {instances.kind === 'ready' && instances.result.length === 0 && <div className="empty-state" role="status">
      <div className="empty-icon"><Icon name="layers" size={24} /></div>
      <h2>No simulator instances</h2>
      <p>Add a simulator instance to the project to record its signals.</p>
    </div>}

    {instanceId && history.kind === 'loading' && <div className="empty-state" role="status"><p>Loading signal history…</p></div>}

    {instanceId && history.kind === 'error' && <div className="inline-error" role="alert">
      <Icon name="warning" size={14} />
      <span>{history.message}</span>
      <button type="button" className="button button--compact" onClick={reload}>Retry</button>
    </div>}

    {instanceId && history.kind === 'ready' && <>
      {shownQuery && hasData(history.result) && <CsvExport query={shownQuery} download={downloadCsv} />}
      <TagSummary result={history.result} sourceName={sourceName} />
    </>}
  </div>
}

function Heading() {
  return <div className="page-heading">
    <div>
      <span className="overline">Signal history</span>
      <h1>Trends</h1>
      <p>Recorded values of each simulator instance, with their quality and source.</p>
    </div>
  </div>
}

function CsvExport({ query, download }: { query: HistoryQuery; download: typeof downloadHistoryCsv }) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  async function run() {
    setBusy(true)
    setError('')
    try {
      await download(query)
    } catch (failure) {
      setError(messageOf(failure, 'Could not export signal history.'))
    } finally {
      setBusy(false)
    }
  }

  return <>
    <div className="trends-export">
      <p>CSV contains the raw readings of the period and signals shown below, with time, quality and source.</p>
      <button type="button" className="button button--secondary" disabled={busy} onClick={run}>
        <Icon name="download" size={14} />{busy ? 'Exporting…' : 'Export CSV'}
      </button>
    </div>
    {error && <div className="inline-error" role="alert">
      <Icon name="warning" size={14} />
      <span>CSV was not exported. {error}</span>
    </div>}
  </>
}

function TagSummary({ result, sourceName }: { result: TagHistoryResponse; sourceName: string }) {
  if (!hasData(result)) {
    return <div className="empty-state" role="status">
      <div className="empty-icon"><Icon name="chart" size={24} /></div>
      <h2>No readings</h2>
      <p>Nothing was recorded for this instance in the selected period.</p>
    </div>
  }

  return <>
    {result.truncated && <div className="trends-notice" role="status">
      <Icon name="warning" size={14} />
      <span>Only the first {result.limit.toLocaleString('en-GB')} readings are shown. Choose a shorter period or an aggregation.</span>
    </div>}
    <section className="trends-summary" aria-label="Latest values">
      {result.tags.map(tag => result.aggregation === 'raw'
        ? <ReadingCard key={tag.tagId} tag={tag} timeField={result.timeField} readings={result.readings.filter(reading => reading.tagId === tag.tagId)} />
        : <BucketCard key={tag.tagId} tag={tag} result={result} buckets={result.buckets.filter(bucket => bucket.tagId === tag.tagId)} />)}
    </section>
    <Suspense fallback={<div className="empty-state" role="status"><p>Loading chart…</p></div>}>
      <TrendChart result={result} sourceName={sourceName} />
    </Suspense>
  </>
}

function ReadingCard({ tag, timeField, readings }: { tag: HistoryTag; timeField: TimeField; readings: HistoryReading[] }) {
  const latest = readings.at(-1)
  const unreliable = readings.filter(reading => reading.quality !== 'GOOD').length
  return <article className={'trends-card' + (latest && latest.quality !== 'GOOD' ? ' trends-card--unreliable' : '')}>
    <header>
      <strong className="mono">{tag.key}</strong>
      {latest && <span className={'status status--' + latest.quality.toLowerCase()}>{qualityLabels[latest.quality]}</span>}
    </header>
    <p className="trends-value">
      {latest ? formatValue(latest.value) : '—'}
      {tag.unit && <small>{tag.unit}</small>}
    </p>
    <footer>
      <span>{readings.length} readings · {unreliable} unreliable</span>
      {latest && <TimeLabel timeField={timeField} utcTime={latest.receivedAt} seconds={latest.simulatedAtSeconds} />}
    </footer>
  </article>
}

function BucketCard({ tag, result, buckets }: { tag: HistoryTag; result: TagHistoryResponse; buckets: HistoryBucket[] }) {
  const latest = buckets.at(-1)
  const unreliable = buckets.filter(bucket => bucket.hasBadOrStale).length
  const label = aggregations.find(item => item.value === result.aggregation)?.label

  if (tag.dataType === 'boolean') {
    return <article className="trends-card trends-card--muted">
      <header>
        <strong className="mono">{tag.key}</strong>
        <span className="status status--stopped">On/off signal</span>
      </header>
      <p className="trends-value">Not aggregated</p>
      <footer>
        <span>{label} applies to numeric signals only. Choose raw readings to see this signal.</span>
      </footer>
    </article>
  }

  return <article className={'trends-card' + (latest?.hasBadOrStale ? ' trends-card--unreliable' : '')}>
    <header>
      <strong className="mono">{tag.key}</strong>
      {latest && (latest.hasBadOrStale
        ? <span className="status status--stale">Includes bad or stale</span>
        : <span className="status status--good">No bad or stale</span>)}
    </header>
    <p className="trends-value">
      {latest ? formatValue(latest.value) : '—'}
      {tag.unit && result.aggregation !== 'count' && <small>{tag.unit}</small>}
    </p>
    <footer>
      <span>{label} · {buckets.length} intervals · {unreliable} with bad or stale data</span>
      {latest && <TimeLabel timeField={result.timeField} utcTime={latest.bucketStartUtc} seconds={latest.bucketStartSimulatedSeconds} />}
    </footer>
  </article>
}

function TimeLabel({ timeField, utcTime, seconds }: { timeField: TimeField; utcTime: string | null; seconds: number | null }) {
  if (timeField === 'simulatedAt' && seconds !== null) return <time className="mono">t = {seconds} s</time>
  if (utcTime) return <time className="mono" dateTime={utcTime}>{utc.format(new Date(utcTime))} UTC</time>
  return null
}

function hasData(result: TagHistoryResponse) {
  return result.readings.length > 0 || result.buckets.length > 0
}

function formatValue(value: HistoryReading['value']) {
  if (value === null) return 'No value'
  if (typeof value === 'boolean') return value ? 'On' : 'Off'
  return value.toLocaleString('en-GB', { maximumFractionDigits: 2 })
}

function messageOf(error: unknown, fallback: string) {
  return error instanceof Error && error.message ? error.message : fallback
}
