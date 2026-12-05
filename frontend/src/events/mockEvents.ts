import type { AuditEvent, InstanceOption } from './types'

const plantA = '16567608-cf84-4186-820b-214944cb0000'
const tank01 = '4b0f3a52-7d1e-4c55-9f0a-2a6f1c000001'
const tank02 = '4b0f3a52-7d1e-4c55-9f0a-2a6f1c000002'
const hvac01 = '4b0f3a52-7d1e-4c55-9f0a-2a6f1c000003'

export const mockInstances: InstanceOption[] = [
  { instanceId: tank01, name: 'tank-01' },
  { instanceId: tank02, name: 'tank-02' },
  { instanceId: hvac01, name: 'hvac-01' },
]

type EventValues = Partial<AuditEvent> & Pick<AuditEvent, 'category' | 'action' | 'correlationId'>

function event(number: number, time: string, values: EventValues): AuditEvent {
  return {
    eventId: '9d1f0c2e-5b7a-4e21-8c3d-' + number.toString().padStart(12, '0'),
    occurredAt: '2026-12-05T' + time + 'Z',
    outcome: 'SUCCEEDED',
    reason: null,
    actorId: null,
    projectId: plantA,
    instanceId: null,
    resourceId: null,
    previousState: null,
    newState: null,
    version: null,
    ...values,
  }
}

export const mockEvents: AuditEvent[] = [
  event(1, '08:00:12', { category: 'SECURITY', action: 'auth.login', outcome: 'DENIED', reason: 'UNAUTHENTICATED', correlationId: 'req-0001', projectId: null }),
  event(2, '08:02:40', { category: 'SECURITY', action: 'user.role.assign', correlationId: 'req-0002', actorId: 'admin-1', resourceId: 'operator-2', previousState: '"viewer"', newState: '"operator"' }),
  event(3, '08:10:05', { category: 'CONFIGURATION', action: 'project.create', correlationId: 'req-0003', actorId: 'engineer-1', version: '1' }),
  event(4, '08:15:31', { category: 'CONFIGURATION', action: 'instance.create', correlationId: 'req-0004', actorId: 'engineer-1', instanceId: tank01 }),
  event(5, '08:21:47', { category: 'CONFIGURATION', action: 'alarm_rule.update', correlationId: 'req-0005', actorId: 'engineer-1', resourceId: 'high-level', previousState: '{"threshold":85,"hysteresis":5}', newState: '{"threshold":90,"hysteresis":5}', version: '8' }),
  event(6, '08:30:02', { category: 'CONFIGURATION', action: 'screen.publish', correlationId: 'req-0006', actorId: 'engineer-1', resourceId: 'screen-01', previousState: '"DRAFT"', newState: '"PUBLISHED"', version: '3' }),
  event(7, '08:41:10', { category: 'PROCESS', action: 'instance.start', correlationId: 'req-0007', actorId: 'operator-1', instanceId: tank01, previousState: '"READY"', newState: '"RUNNING"' }),
  event(8, '08:52:33', { category: 'PROCESS', action: 'alarm.activate', correlationId: 'sys-0008', instanceId: tank01, resourceId: 'high-level', previousState: '"NORMAL"', newState: '"ACTIVE_UNACK"' }),
  event(9, '08:53:05', { category: 'PROCESS', action: 'alarm.ack', correlationId: 'req-0009', actorId: 'operator-1', instanceId: tank01, resourceId: 'high-level', previousState: '"ACTIVE_UNACK"', newState: '"ACTIVE_ACK"' }),
  event(10, '09:04:18', { category: 'PROCESS', action: 'command.execute', outcome: 'DENIED', reason: 'FORBIDDEN', correlationId: 'req-0019', actorId: 'viewer-1', instanceId: tank01, resourceId: 'set_pump' }),
  event(11, '09:06:40', { category: 'PROCESS', action: 'command.execute', correlationId: 'req-0020', actorId: 'operator-1', instanceId: tank01, resourceId: 'set_pump', previousState: '{"pump_enabled":false}', newState: '{"pump_enabled":true}' }),
  event(12, '09:12:02', { category: 'PROCESS', action: 'command.execute', correlationId: 'req-0021', actorId: 'operator-1', instanceId: tank02, resourceId: 'stop' }),
  event(13, '09:12:03', { category: 'PROCESS', action: 'instance.stop', correlationId: 'req-0021', actorId: 'operator-1', instanceId: tank02, previousState: '"RUNNING"', newState: '"STOPPED"' }),
  event(14, '09:20:55', { category: 'PROCESS', action: 'command.execute', outcome: 'FAILED', reason: 'DEPENDENCY_UNAVAILABLE', correlationId: 'req-0022', actorId: 'operator-1', instanceId: hvac01, resourceId: 'set_setpoint' }),
  event(15, '09:21:30', { category: 'PROCESS', action: 'tag.quality_change', correlationId: 'sys-0023', instanceId: tank01, resourceId: 'level', previousState: '"GOOD"', newState: '"STALE"' }),
  event(16, '09:25:00', { category: 'PROCESS', action: 'instance.pause', outcome: 'DENIED', reason: 'FORBIDDEN', correlationId: 'req-0024', actorId: 'viewer-1', instanceId: tank02 }),
]
