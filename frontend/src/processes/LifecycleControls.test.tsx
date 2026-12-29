import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { LifecycleControls } from './LifecycleControls'
import type { InstanceState, ProcessInstance } from './types'

afterEach(cleanup)

const instance = (state: InstanceState): ProcessInstance => ({
  instanceId: '7c1f0a52-0000-4000-8000-000000000001', projectId: 'p', definitionId: 'tank-model',
  name: 'Raw Water Tank', state, stateVersion: 3, parameters: {},
})
const control = (name: string) => screen.getByRole('button', { name: name + ' Raw Water Tank' }) as HTMLButtonElement

it('offers pause and stop while running', () => {
  const onRun = vi.fn()
  render(<LifecycleControls instance={instance('RUNNING')} busy={false} onRun={onRun} />)

  expect(control('Pause').disabled).toBe(false)
  expect(control('Stop').disabled).toBe(false)
  fireEvent.click(control('Pause'))
  expect(onRun).toHaveBeenCalledWith('pause')
})

it('offers resume instead of start when paused', () => {
  const onRun = vi.fn()
  render(<LifecycleControls instance={instance('PAUSED')} busy={false} onRun={onRun} />)

  expect(screen.queryByRole('button', { name: 'Start Raw Water Tank' })).toBeNull()
  fireEvent.click(control('Resume'))
  expect(onRun).toHaveBeenCalledWith('resume')
})

it('explains why a control is disabled', () => {
  render(<LifecycleControls instance={instance('STOPPED')} busy={false} onRun={vi.fn()} />)

  expect(control('Start').disabled).toBe(true)
  expect(control('Stop').title).toBe('Stop is not possible while the instance is stopped.')
})

it('resets from the more menu only when the state allows it', () => {
  const onRun = vi.fn()
  const { rerender } = render(<LifecycleControls instance={instance('RUNNING')} busy={false} onRun={onRun} />)
  fireEvent.click(screen.getByRole('button', { name: 'More actions for Raw Water Tank' }))
  expect((screen.getByRole('menuitem', { name: /Reset/ }) as HTMLButtonElement).disabled).toBe(true)

  rerender(<LifecycleControls instance={instance('ERROR')} busy={false} onRun={onRun} />)
  fireEvent.click(screen.getByRole('menuitem', { name: /Reset/ }))
  expect(onRun).toHaveBeenCalledWith('reset')
  expect(screen.queryByRole('menu')).toBeNull()
})

it('closes the menu with Escape', () => {
  render(<LifecycleControls instance={instance('ERROR')} busy={false} onRun={vi.fn()} />)
  fireEvent.click(screen.getByRole('button', { name: 'More actions for Raw Water Tank' }))
  fireEvent.keyDown(document, { key: 'Escape' })
  expect(screen.queryByRole('menu')).toBeNull()
})

it('disables every control while a request is waiting', () => {
  render(<LifecycleControls instance={instance('RUNNING')} busy pending="pause" onRun={vi.fn()} />)

  expect(control('Pause').disabled).toBe(true)
  expect(control('Pause').getAttribute('aria-busy')).toBe('true')
  expect(control('Stop').disabled).toBe(true)
  expect((screen.getByRole('button', { name: 'More actions for Raw Water Tank' }) as HTMLButtonElement).disabled).toBe(true)
})