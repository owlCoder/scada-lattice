import { useEffect, useRef, useState, type CSSProperties } from 'react'
import Icon from '../components/ui/Icon'
import { canRun, operationLabels, stateLabels } from './lifecycle'
import type { LifecycleOperation, ProcessInstance } from './types'

/** Fixed position for the menu next to its button; upwards when there is no room below. */
function menuPositionFor(button: HTMLElement | null): CSSProperties | undefined {
  const rect = button?.getBoundingClientRect()
  if (!rect) return undefined
  const right = window.innerWidth - rect.right
  return window.innerHeight - rect.bottom < 120
    ? { bottom: window.innerHeight - rect.top + 6, right }
    : { top: rect.bottom + 6, right }
}

type Props = {
  instance: ProcessInstance
  /** True while any operation of this project waits for the server: one request at a time. */
  busy: boolean
  /** The operation of this instance that is waiting, if any. */
  pending?: LifecycleOperation
  onRun: (operation: LifecycleOperation) => void
}

/**
 * Controls column of the Processes table: start or resume, pause, stop, and a menu with reset.
 * A button is enabled only for a transition the state allows. This helps the user;
 * the server still checks the state, the version and the user's rights.
 */
export function LifecycleControls({ instance, busy, pending, onRun }: Props) {
  // Where the open menu is drawn. It is fixed to the window, because the table card scrolls and would cut it off.
  const [menuPosition, setMenuPosition] = useState<CSSProperties>()
  const menuOpen = menuPosition !== undefined
  const menu = useRef<HTMLDivElement>(null)
  const moreButton = useRef<HTMLButtonElement>(null)
  const { state, name } = instance

  useEffect(() => {
    if (!menuOpen) return
    const close = (event: Event) => {
      if (event instanceof KeyboardEvent ? event.key === 'Escape' : !menu.current?.contains(event.target as Node)) setMenuPosition(undefined)
    }
    // The menu follows its button when the page or the table scrolls, or the window is resized.
    const follow = () => setMenuPosition(position => position && menuPositionFor(moreButton.current))
    document.addEventListener('mousedown', close)
    document.addEventListener('keydown', close)
    window.addEventListener('scroll', follow, true)
    window.addEventListener('resize', follow)
    return () => {
      document.removeEventListener('mousedown', close)
      document.removeEventListener('keydown', close)
      window.removeEventListener('scroll', follow, true)
      window.removeEventListener('resize', follow)
    }
  }, [menuOpen])

  const reason = (operation: LifecycleOperation) => canRun(state, operation)
    ? operationLabels[operation] + ' ' + name
    : operationLabels[operation] + ' is not possible while the instance is ' + stateLabels[state].toLowerCase() + '.'

  function button(operation: LifecycleOperation, icon: string) {
    const allowed = canRun(state, operation)
    return <button
      type="button"
      className="icon-button"
      aria-label={operationLabels[operation] + ' ' + name}
      title={pending === operation ? operationLabels[operation] + ' in progress…' : reason(operation)}
      aria-busy={pending === operation || undefined}
      disabled={busy || !allowed}
      onClick={() => onRun(operation)}
    >
      <Icon name={pending === operation ? 'clock' : icon} />
    </button>
  }

  // One play/pause slot as in the design: pause while running, otherwise start or resume.
  const primary = state === 'RUNNING' ? button('pause', 'pause') : state === 'PAUSED' ? button('resume', 'play') : button('start', 'play')

  return <div className="row-actions processes-controls" ref={menu}>
    {primary}
    {button('stop', 'stop')}
    <button
      type="button"
      className="icon-button"
      aria-label={'More actions for ' + name}
      aria-haspopup="menu"
      aria-expanded={menuOpen}
      disabled={busy}
      ref={moreButton}
      onClick={() => setMenuPosition(menuOpen ? undefined : menuPositionFor(moreButton.current))}
    >
      <Icon name="more" />
    </button>
    {menuOpen && <div className="processes-menu" role="menu" aria-label={'Actions for ' + name} style={menuPosition}>
      <button
        type="button"
        role="menuitem"
        disabled={!canRun(state, 'reset')}
        title={reason('reset')}
        onClick={() => {
          setMenuPosition(undefined)
          onRun('reset')
        }}
      >
        <Icon name="reset" />
        <span>
          <strong>Reset</strong>
          <small>Back to the initial parameters and simulation time 0</small>
        </span>
      </button>
    </div>}
  </div>
}