import { useEffect, useState } from 'react'
import type { CommandApi, CommandHistoryPage } from './types'

type Result = {
  query: string
  history?: CommandHistoryPage
  error?: string
}

const utc = new Intl.DateTimeFormat('en-GB', {
  timeZone: 'UTC', dateStyle: 'short', timeStyle: 'medium',
})

function formatUtc(value: string) {
  const time = Date.parse(value)
  return Number.isFinite(time) ? utc.format(time) : '—'
}

export function CommandHistory({ api, projectId, instanceId }: {
  api: CommandApi
  projectId: string
  instanceId: string
}) {
  const [page, setPage] = useState(1)
  const [attempt, retry] = useState(0)
  const [result, setResult] = useState<Result>()
  const query = [projectId, instanceId, page, attempt].join(':')

  useEffect(() => {
    const controller = new AbortController()
    api.listHistory(projectId, instanceId, page, controller.signal).then(history => {
      if (!controller.signal.aborted) setResult({ query, history })
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) {
        setResult({ query, error: error instanceof Error ? error.message : 'Could not load command history.' })
      }
    })
    return () => controller.abort()
  }, [api, projectId, instanceId, page, query])

  const current = result?.query === query ? result : undefined
  const history = current?.history
  const lastPage = history ? Math.ceil(history.totalCount / history.pageSize) : 0

  return (
    <section className="command-history" aria-label="Command history">
      <h2>Command history</h2>
      {!current && <p role="status">Loading command history…</p>}
      {current?.error && <div className="command-message command-message--error" role="alert">
        <p>{current.error}</p>
        <button className="button button--secondary" onClick={() => retry(value => value + 1)}>Retry history</button>
      </div>}
      {history?.totalCount === 0 && <p role="status">No command executions yet.</p>}
      {history && history.totalCount > 0 && <>
        <div className="command-table">
          <table>
            <thead>
              <tr><th scope="col">Time (UTC)</th><th scope="col">User</th><th scope="col">Command</th>
                <th scope="col">Outcome</th><th scope="col">Reason</th><th scope="col">Correlation ID</th></tr>
            </thead>
            <tbody>{history.items.map(item => (
              <tr key={item.commandExecutionId}>
                <td><time dateTime={item.receivedAt}>{formatUtc(item.receivedAt)}</time></td>
                <td>{item.actorId}</td>
                <td>{item.commandId}<small>{Object.entries(item.args).map(([name, value]) => name + '=' + value).join(', ')}</small></td>
                <td>{item.outcome}</td>
                <td>{item.reason ?? item.reasonCode ?? '—'}</td>
                <td><code>{item.correlationId}</code></td>
              </tr>
            ))}</tbody>
          </table>
        </div>
        {lastPage > 1 && <nav className="command-actions" aria-label="Command history pages">
          <button className="button button--secondary" disabled={page === 1} onClick={() => setPage(page - 1)}>Previous</button>
          <span>Page {page} of {lastPage}</span>
          <button className="button button--secondary" disabled={page >= lastPage} onClick={() => setPage(page + 1)}>Next</button>
        </nav>}
      </>}
    </section>
  )
}
