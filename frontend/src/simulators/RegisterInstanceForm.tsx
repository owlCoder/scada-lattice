import { useEffect, useState, type FormEvent } from 'react'
import { listDefinitions, registerInstance, SimulatorRequestError } from './api'
import type { RegisteredInstance, SimulatorDefinition } from './types'

type Props = { projectId: string; onRegistered: (result: RegisteredInstance) => void }

// Manifest defaults as text, because the inputs keep what the user typed.
function defaultValues(definition: SimulatorDefinition) {
  const values: Record<string, string> = {}
  for (const [key, value] of Object.entries(definition.parameters)) values[key] = String(value)
  return values
}

export function RegisterInstanceForm({ projectId, onRegistered }: Props) {
  const [definitions, setDefinitions] = useState<SimulatorDefinition[]>()
  const [loadError, setLoadError] = useState('')
  const [definitionId, setDefinitionId] = useState('')
  const [name, setName] = useState('')
  const [values, setValues] = useState<Record<string, string>>({})
  // Keys are 'name' or 'parameters.<parameter>', the same as details.field from the server.
  const [errors, setErrors] = useState<Record<string, string>>({})
  const [failure, setFailure] = useState<Error>()
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    const controller = new AbortController()
    listDefinitions(controller.signal).then(result => {
      if (controller.signal.aborted) return
      setDefinitions(result)
      if (result.length) {
        setDefinitionId(result[0].definitionId)
        setValues(defaultValues(result[0]))
      }
    }).catch(error => {
      if (!controller.signal.aborted) setLoadError(error instanceof Error ? error.message : 'Could not load simulator definitions.')
    })
    return () => controller.abort()
  }, [])

  function clearErrors() {
    setErrors({})
    setFailure(undefined)
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    const found: Record<string, string> = {}
    const trimmed = name.trim()
    if (!trimmed) found.name = 'Enter an instance name.'
    else if (trimmed.length > 64) found.name = 'Use at most 64 characters.'
    const parameters: Record<string, number> = {}
    for (const [key, text] of Object.entries(values)) {
      parameters[key] = Number(text)
      if (!text.trim() || !Number.isFinite(parameters[key])) found['parameters.' + key] = 'Enter a number.'
    }
    setErrors(found)
    setFailure(undefined)
    if (Object.keys(found).length) return
    setBusy(true)
    try {
      onRegistered(await registerInstance({ projectId, definitionId, name: trimmed, parameters }))
      setName('')
    } catch (error) {
      if (error instanceof SimulatorRequestError) {
        const field = error.field ?? ''
        if (error.reason === 'DUPLICATE_INSTANCE_NAME') setErrors({ name: 'This project already has an instance with this name.' })
        else if (error.reason === 'INSTANCE_INVALID' && field === 'name') setErrors({ name: 'Choose a valid instance name.' })
        else if (error.reason === 'INSTANCE_INVALID' && field.startsWith('parameters.') && field.slice(11) in values) setErrors({ [field]: 'The server rejected this value.' })
        setFailure(error)
      } else {
        setFailure(new Error('Could not register the instance. Try again.'))
      }
    } finally {
      setBusy(false)
    }
  }

  if (loadError) return <p role="alert">{loadError}</p>
  if (!definitions) return <p role="status">Loading simulator definitions…</p>
  if (!definitions.length) return <p role="status">No simulator definitions are available.</p>

  const hasFieldError = Object.keys(errors).length > 0
  return <form onSubmit={submit}>
    <label htmlFor="sim-definition">Simulator</label>
    <select id="sim-definition" value={definitionId} disabled={busy} onChange={e => {
      const selected = definitions.find(item => item.definitionId === e.target.value)!
      setDefinitionId(selected.definitionId)
      setValues(defaultValues(selected))
      clearErrors()
    }}>
      {definitions.map(item => <option key={item.definitionId} value={item.definitionId}>{item.name}</option>)}
    </select>
    <label htmlFor="sim-name">Instance name</label>
    <input id="sim-name" value={name} disabled={busy} aria-invalid={!!errors.name}
      aria-describedby={errors.name ? 'sim-name-error' : undefined} onChange={e => {
        setName(e.target.value)
        clearErrors()
      }} />
    {errors.name && <p id="sim-name-error" role="alert">{errors.name}</p>}
    {Object.keys(values).map(key => {
      const error = errors['parameters.' + key]
      return <div key={key}>
        <label htmlFor={'sim-param-' + key}>{key}</label>
        <input id={'sim-param-' + key} type="number" step="any" value={values[key]} disabled={busy} aria-invalid={!!error}
          aria-describedby={error ? 'sim-param-' + key + '-error' : undefined} onChange={e => {
            setValues({ ...values, [key]: e.target.value })
            clearErrors()
          }} />
        {error && <p id={'sim-param-' + key + '-error'} role="alert">{error}</p>}
      </div>
    })}
    {failure && <div role="alert">
      {!hasFieldError && <p>{failure.message}</p>}
      {failure instanceof SimulatorRequestError && failure.correlationId && <p>Reference: {failure.correlationId}</p>}
    </div>}
    <button className="primary" disabled={busy}>{busy ? 'Registering…' : 'Register instance'}</button>
  </form>
}