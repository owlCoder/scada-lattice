import { useEffect, useId, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import type { CommandDescriptor, CommandValue } from './types'

export type CommandIntent = {
  descriptor: CommandDescriptor
  label: string
  args?: Record<string, CommandValue>
}

type Props = {
  intent: CommandIntent
  targetName: string
  stateVersion: number
  onCancel: () => void
  onConfirm: (args: Record<string, CommandValue>) => void
}

export function ConfirmCommandDialog({ intent, targetName, stateVersion, onCancel, onConfirm }: Props) {
  const title = useId()
  const description = useId()
  const dialog = useRef<HTMLDialogElement>(null)
  const [error, setError] = useState('')

  useEffect(() => {
    const element = dialog.current!
    element.showModal()
    return () => element.close()
  }, [])

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (intent.args) {
      onConfirm(intent.args)
      return
    }

    const form = new FormData(event.currentTarget)
    const args = new Map<string, CommandValue>()
    for (const argument of intent.descriptor.arguments) {
      const value = form.get(argument.name)
      if (argument.type === 'boolean') {
        args.set(argument.name, value === 'true')
        continue
      }

      const numeric = Number(value)
      if (typeof value !== 'string' || value === '' || !Number.isFinite(numeric)
        || (argument.type === 'integer' && !Number.isSafeInteger(numeric))) {
        setError('Enter a valid ' + argument.type + ' value for ' + argument.name + '.')
        return
      }
      args.set(argument.name, numeric)
    }

    onConfirm(Object.fromEntries(args))
  }

  return (
    <dialog className="command-dialog" ref={dialog} aria-labelledby={title} aria-describedby={description}
      onCancel={event => { event.preventDefault(); onCancel() }}>
      <h2 id={title}>{intent.label}</h2>
      <p id={description}>{targetName} · State version {stateVersion}</p>
      <form onSubmit={submit}>
        {!intent.args && intent.descriptor.arguments.map(argument => (
          <label className="command-field" key={argument.name}>
            <span>{argument.name}</span>
            {argument.type === 'boolean'
              ? <select name={argument.name} defaultValue="false">
                <option value="false">False</option>
                <option value="true">True</option>
              </select>
              : <input name={argument.name} type="number" required
                step={argument.type === 'integer' ? 1 : 'any'}
                min={argument.minimum ?? undefined} max={argument.maximum ?? undefined} />}
          </label>
        ))}
        {error && <p role="alert">{error}</p>}
        <div className="command-actions">
          <button type="button" className="button button--secondary" onClick={onCancel} autoFocus>Cancel</button>
          <button type="submit" className="button button--primary">Confirm command</button>
        </div>
      </form>
    </dialog>
  )
}
