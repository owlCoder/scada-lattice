import { expect, it } from 'vitest'
import { canRun, formatSimulationTime, needsConfirmation } from './lifecycle'
import type { InstanceState, LifecycleOperation } from './types'

const operations: LifecycleOperation[] = ['start', 'pause', 'resume', 'stop', 'reset']
const allowedOf = (state: InstanceState) => operations.filter(operation => canRun(state, operation))

it('allows the same transitions as the backend domain model', () => {
  expect(allowedOf('CREATED')).toEqual([])
  expect(allowedOf('READY')).toEqual(['start'])
  expect(allowedOf('RUNNING')).toEqual(['pause', 'stop'])
  expect(allowedOf('PAUSED')).toEqual(['resume', 'stop', 'reset'])
  expect(allowedOf('STOPPED')).toEqual(['reset'])
  expect(allowedOf('ERROR')).toEqual(['reset'])
})

it('asks for confirmation only before stop and reset', () => {
  expect(operations.filter(needsConfirmation)).toEqual(['stop', 'reset'])
})

it('formats simulation time as hours, minutes and seconds past one day', () => {
  expect(formatSimulationTime(0)).toBe('00:00:00')
  expect(formatSimulationTime(16338.9)).toBe('04:32:18')
  expect(formatSimulationTime(90061)).toBe('25:01:01')
  expect(formatSimulationTime(-3)).toBe('00:00:00')
})