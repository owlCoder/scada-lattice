export type AlarmSeverity = 'INFO' | 'WARNING' | 'MAJOR' | 'CRITICAL'

export type AlarmState = 'ACTIVE_UNACK' | 'ACTIVE_ACK' | 'CLEARED_UNACK' | 'CLEARED_ACK'

export type ThresholdCondition = {
  kind: 'threshold'
  tagId: string
  direction: 'high' | 'low'
  activationThreshold: number
  hysteresis: number
  delayTicks: number
}

export type QualityCondition = {
  kind: 'quality'
  tagId: string
  qualities: string[]
}

export type GroupCondition = {
  kind: 'all' | 'any'
  conditions: AlarmCondition[]
}

export type AlarmCondition = ThresholdCondition | QualityCondition | GroupCondition

export type AlarmRule = {
  id: string
  name: string
  condition: AlarmCondition
  severity: AlarmSeverity
  priority: number
}

export type AlarmTriggerSample = {
  tagId: string
  value: number | boolean | null
  quality: string
  simulatedAtSeconds: number
}

export type AlarmOccurrence = {
  id: string
  alarmRuleId: string
  conditionSnapshot: AlarmCondition
  severity: AlarmSeverity
  priority: number
  state: AlarmState
  acknowledgedByUserId: string | null
  acknowledgedAt: string | null
  activatedAt: string
  clearedAt: string | null
  triggerContext: AlarmTriggerSample[]
}

export type AlarmData = {
  rules: AlarmRule[]
  occurrences: AlarmOccurrence[]
}