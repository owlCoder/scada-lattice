import type { AlarmData, AlarmOccurrence, AlarmRule } from './types'

const second = 10_000_000

export const levelTag = '7c1e2d3f-0000-4000-8000-000000000001'

export const mockTagNames: Record<string, string> = {
  [levelTag]: 'tank01.level',
}

export const highLevel = 'a1a1a1a1-0000-4000-8000-000000000001'
export const levelStale = 'a1a1a1a1-0000-4000-8000-000000000002'

export const mockRules: AlarmRule[] = [
  {
    id: highLevel,
    name: 'Tank level high',
    condition: { kind: 'threshold', tagId: levelTag, direction: 'high', activationThreshold: 85, hysteresis: 5, delayTicks: 2 * second },
    severity: 'WARNING',
    priority: 2,
  },
  {
    id: levelStale,
    name: 'Level signal stale',
    condition: { kind: 'quality', tagId: levelTag, qualities: ['STALE'] },
    severity: 'MAJOR',
    priority: 1,
  },
]

type OccurrenceValues = Pick<AlarmOccurrence, 'alarmRuleId' | 'state' | 'acknowledgedByUserId' | 'acknowledgedAt' | 'activatedAt' | 'clearedAt'> & {
  value: number | null
  quality: string
  simulatedAtSeconds: number
}

function occurrence(number: number, values: OccurrenceValues): AlarmOccurrence {
  const rule = mockRules.find(item => item.id === values.alarmRuleId)!
  return {
    id: 'b2b2b2b2-0000-4000-8000-' + number.toString().padStart(12, '0'),
    alarmRuleId: rule.id,
    conditionSnapshot: rule.condition,
    severity: rule.severity,
    priority: rule.priority,
    state: values.state,
    acknowledgedByUserId: values.acknowledgedByUserId,
    acknowledgedAt: values.acknowledgedAt,
    activatedAt: values.activatedAt,
    clearedAt: values.clearedAt,
    triggerContext: [{ tagId: levelTag, value: values.value, quality: values.quality, simulatedAtSeconds: values.simulatedAtSeconds }],
  }
}

export const mockOccurrences: AlarmOccurrence[] = [
  occurrence(5, { alarmRuleId: highLevel, state: 'ACTIVE_UNACK', acknowledgedByUserId: null, acknowledgedAt: null, activatedAt: '2026-12-29T09:41:02Z', clearedAt: null, value: 86.1, quality: 'GOOD', simulatedAtSeconds: 1842 }),
  occurrence(4, { alarmRuleId: levelStale, state: 'CLEARED_UNACK', acknowledgedByUserId: null, acknowledgedAt: null, activatedAt: '2026-12-29T09:21:30Z', clearedAt: '2026-12-29T09:23:10Z', value: 52.5, quality: 'STALE', simulatedAtSeconds: 670 }),
  occurrence(3, { alarmRuleId: highLevel, state: 'ACTIVE_ACK', acknowledgedByUserId: 'operator-1', acknowledgedAt: '2026-12-29T08:53:05Z', activatedAt: '2026-12-29T08:52:33Z', clearedAt: null, value: 85.4, quality: 'GOOD', simulatedAtSeconds: 3125 }),
  occurrence(2, { alarmRuleId: highLevel, state: 'CLEARED_ACK', acknowledgedByUserId: 'operator-2', acknowledgedAt: '2026-12-28T14:11:12Z', activatedAt: '2026-12-28T14:10:00Z', clearedAt: '2026-12-28T14:16:40Z', value: 87.0, quality: 'GOOD', simulatedAtSeconds: 905 }),
  occurrence(1, { alarmRuleId: levelStale, state: 'CLEARED_ACK', acknowledgedByUserId: 'operator-1', acknowledgedAt: '2026-12-28T11:05:00Z', activatedAt: '2026-12-28T11:02:00Z', clearedAt: '2026-12-28T11:02:45Z', value: 40.2, quality: 'STALE', simulatedAtSeconds: 214 }),
]

export const mockAlarmData: AlarmData = { rules: mockRules, occurrences: mockOccurrences }