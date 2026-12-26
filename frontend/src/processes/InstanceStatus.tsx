import { stateLabels } from './lifecycle'
import type { InstanceState } from './types'

/** State badge from the Processes design: RUNNING has a pulsing dot, STOPPED is dashed. */
export function InstanceStatus({ state }: { state: InstanceState }) {
  return <span className={'status status--' + state.toLowerCase()} title={stateLabels[state]}>
    {state === 'RUNNING' && <span className="status-dot status-dot--pulse" aria-hidden="true" />}
    {state}
  </span>
}