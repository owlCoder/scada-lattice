import { useEffect, useMemo, useRef, useState } from 'react'
import Icon from '../components/ui/Icon'
import { CommandRequestError } from './api'
import { CommandHistory } from './CommandHistory'
import { ConfirmCommandDialog } from './ConfirmCommandDialog'
import type { CommandIntent } from './ConfirmCommandDialog'
import { createCommandDemo } from './demo'
import type { DemoRole } from './demo'
import { backendDemoCommandApi, commandMode, httpCommandApi } from './environment'
import type { CommandApi, CommandRequest, CommandTarget, CommandValue } from './types'
import './CommandPanel.css'

type Mode = typeof commandMode

type PanelProps = { projectId: string; projectName?: string; mode?: Mode; api?: CommandApi }

export function CommandPanel({ projectId, projectName, mode = commandMode, api }: PanelProps) {
  const [role, setRole] = useState<DemoRole>('operator')
  const [sending, setSending] = useState(false)
  const [demo] = useState(createCommandDemo)
  const selectedApi = useMemo(() => {
    if (api) return api
    if (mode === 'mock') return demo[role]
    if (mode === 'backend-demo') return backendDemoCommandApi(role)
    return httpCommandApi
  }, [api, demo, mode, role])

  return (
    <div className="command-panel">
      <div className="page-heading">
        <div>
          <h1>Simulator commands</h1>
          {projectName && <p>{projectName}</p>}
          {mode === 'mock' && <p>Practice mode · data is simulated in this browser.</p>}
          {mode === 'backend-demo' && <p>Local demo · commands run on the development backend.</p>}
        </div>
        {mode !== 'http' && <label className="command-field">
          <span>Demo role</span>
          <select value={role} disabled={sending}
            onChange={event => setRole(event.target.value === 'viewer' ? 'viewer' : 'operator')}>
            <option value="operator">Operator</option>
            <option value="viewer">Viewer</option>
          </select>
        </label>}
      </div>
      <CommandWorkspace key={projectId + ':' + role} api={selectedApi} projectId={projectId}
        sending={sending} setSending={setSending} />
    </div>
  )
}

type WorkspaceProps = {
  api: CommandApi
  projectId: string
  sending: boolean
  setSending: (sending: boolean) => void
}

type TargetsResult = {
  revision: number
  targets: CommandTarget[]
  error?: string
}

function CommandWorkspace({ api, projectId, sending, setSending }: WorkspaceProps) {
  const [revision, setRevision] = useState(0)
  const [result, setResult] = useState<TargetsResult>()
  const [selected, select] = useState('')
  const refresh = () => setRevision(value => value + 1)

  useEffect(() => {
    const controller = new AbortController()
    api.listTargets(projectId, controller.signal).then(targets => {
      if (!controller.signal.aborted) setResult({ revision, targets })
    }).catch((error: unknown) => {
      if (!controller.signal.aborted) {
        setResult(previous => ({ revision, targets: previous?.targets ?? [],
          error: error instanceof Error ? error.message : 'Could not load simulator targets.' }))
      }
    })
    return () => controller.abort()
  }, [api, projectId, revision])

  const targets = result?.targets ?? []
  const target = targets.find(candidate => candidate.instanceId === selected) ?? targets[0]
  const current = result?.revision === revision ? result : undefined

  return <>
    <div className="command-toolbar">
      {target && <label className="command-field">
        <span>Simulator instance</span>
        <select value={target.instanceId} disabled={sending} onChange={event => select(event.target.value)}>
          {targets.map(candidate => <option key={candidate.instanceId} value={candidate.instanceId}>{candidate.name}</option>)}
        </select>
      </label>}
      <button className="button button--secondary" disabled={sending || !current} onClick={refresh}>Refresh state</button>
    </div>
    {!current && <p role="status">{target ? 'Refreshing simulator state…' : 'Loading simulator instances…'}</p>}
    {current?.error && <div className="command-message command-message--error" role="alert">
      <p>{current.error}</p>
      <button className="button button--secondary" onClick={refresh}>Retry loading instances</button>
    </div>}
    {current && !current.error && !target && <p role="status">This project has no simulator instances.</p>}
    {target && <InstanceCommands key={target.instanceId} api={api} projectId={projectId}
      target={target} fresh={Boolean(current && !current.error)} sending={sending} setSending={setSending}
      refresh={refresh} />}
  </>
}

type Feedback = { message: string; success: boolean; code?: string; correlationId?: string; executionId?: string }

function InstanceCommands({ api, projectId, target, fresh, sending, setSending, refresh }: WorkspaceProps & {
  target: CommandTarget
  fresh: boolean
  refresh: () => void
}) {
  const [draft, setDraft] = useState<(CommandIntent & { stateVersion: number })>()
  const [feedback, setFeedback] = useState<Feedback>()
  const [retryRequest, setRetryRequest] = useState<CommandRequest>()
  const [historyRevision, refreshHistory] = useState(0)
  const inFlight = useRef(false)

  async function execute(request: CommandRequest) {
    if (inFlight.current) return
    inFlight.current = true
    setSending(true)
    setFeedback(undefined)
    try {
      const result = await api.execute(projectId, target.instanceId, request)
      setRetryRequest(undefined)
      setFeedback({ message: 'Command applied.', success: true, correlationId: result.correlationId,
        executionId: result.commandExecutionId })
      refresh()
    } catch (error) {
      const failure = error instanceof CommandRequestError
        ? error : new CommandRequestError('The command outcome could not be confirmed.', 0)
      setFeedback({ message: failure.message, success: false, code: failure.code, correlationId: failure.correlationId })
      setRetryRequest(failure.canRetry ? request : undefined)
      if (failure.requiresRefresh) refresh()
    } finally {
      inFlight.current = false
      setSending(false)
      refreshHistory(value => value + 1)
    }
  }

  function confirm(args: Record<string, CommandValue>) {
    if (!draft || inFlight.current) return
    const request = {
      commandId: draft.descriptor.commandId,
      args,
      expectedStateVersion: draft.stateVersion,
      idempotencyKey: crypto.randomUUID(),
    }
    setDraft(undefined)
    void execute(request)
  }

  const disabled = !fresh || sending || Boolean(retryRequest) || target.state !== 'RUNNING'
  const open = (intent: CommandIntent) => setDraft({ ...intent, stateVersion: target.stateVersion })

  return (
    <>
      <section className="command-instance" aria-label="Simulator controls">
        <h2>{target.name}</h2>
        <dl className="command-readings">
          <div><dt>Instance state</dt><dd>{target.state}</dd></div>
          <div><dt>State version</dt><dd>{target.stateVersion}</dd></div>
          {target.pumpEnabled !== null && <div><dt>Pump</dt><dd>{target.pumpEnabled ? 'On' : 'Off'}</dd></div>}
          {target.levelPercent !== null && <div>
            <dt>Tank level</dt><dd>{target.levelPercent.toLocaleString(undefined, { maximumFractionDigits: 2 })}%
              <meter min={0} max={100} value={target.levelPercent} aria-label="Tank level" /></dd>
          </div>}
        </dl>
        {fresh && target.state !== 'RUNNING' && <p>Commands are available when the simulator is running.</p>}
        {target.commands.length === 0 && <p>No commands are available for this instance.</p>}
        <div className="command-actions">
          {target.commands.map(descriptor => {
            const pumpCommand = descriptor.commandId === 'set_pump'
              && descriptor.arguments.length === 1
              && descriptor.arguments[0].name === 'enabled' && descriptor.arguments[0].type === 'boolean'
            return pumpCommand ? (
              <div className="command-actions" key={descriptor.commandId}>
                <button className="button button--primary" disabled={disabled || target.pumpEnabled === true}
                  onClick={() => open({ descriptor, label: 'Start pump', args: { enabled: true } })}>
                  <Icon name="play" /> Start pump
                </button>
                <button className="button button--secondary" disabled={disabled || target.pumpEnabled === false}
                  onClick={() => open({ descriptor, label: 'Stop pump', args: { enabled: false } })}>
                  <Icon name="stop" /> Stop pump
                </button>
              </div>
            ) : <button className="button button--secondary" disabled={disabled} key={descriptor.commandId}
              onClick={() => open({ descriptor, label: descriptor.commandId })}>{descriptor.commandId}</button>
          })}
        </div>
        {sending && <p role="status">Sending command…</p>}
        {feedback && <div role={feedback.success ? 'status' : 'alert'}
          className={'command-message' + (feedback.success ? ' command-message--success' : ' command-message--error')}>
          <p>{feedback.message}</p>
          {feedback.code && <small>Code <code>{feedback.code}</code></small>}
          {feedback.correlationId && <small>Correlation ID <code>{feedback.correlationId}</code></small>}
          {feedback.executionId && <small>Execution ID <code>{feedback.executionId}</code></small>}
          {retryRequest && <button className="button button--secondary" disabled={sending}
            onClick={() => void execute(retryRequest)}>Retry same command</button>}
        </div>}
      </section>
      <CommandHistory key={historyRevision} api={api} projectId={projectId} instanceId={target.instanceId} />
      {draft && <ConfirmCommandDialog intent={draft} targetName={target.name} stateVersion={draft.stateVersion}
        onCancel={() => setDraft(undefined)} onConfirm={confirm} />}
    </>
  )
}
