import { formatSimulationTime } from './lifecycle'

/**
 * Simulated time of the model, never the wall clock (specification 8.2).
 * Without a value from the server it shows a dash instead of guessing.
 */
export function SimulationTime({ seconds }: { seconds?: number }) {
  if (seconds === undefined) {
    return <span className="mono muted" title="The server has not reported the simulation time yet.">—</span>
  }
  return <span className="mono" title={'Simulation time: ' + seconds.toFixed(1) + ' s'}>{formatSimulationTime(seconds)}</span>
}