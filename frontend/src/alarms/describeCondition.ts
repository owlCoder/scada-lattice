import type { AlarmCondition } from './types'

export function describeCondition(condition: AlarmCondition, tagNames: Record<string, string>): string {
  switch (condition.kind) {
    case 'threshold': {
      const tag = tagNames[condition.tagId] ?? condition.tagId
      const high = condition.direction === 'high'
      const clear = high ? condition.activationThreshold - condition.hysteresis : condition.activationThreshold + condition.hysteresis
      const seconds = condition.delayTicks / 10_000_000
      return `${tag} ${high ? '≥' : '≤'} ${condition.activationThreshold} · clears ${high ? '≤' : '≥'} ${clear} · delay ${seconds} s`
    }
    case 'quality':
      return `${tagNames[condition.tagId] ?? condition.tagId} quality ${condition.qualities.join(' or ')}`
    case 'all':
    case 'any':
      return condition.conditions.map(child => '(' + describeCondition(child, tagNames) + ')').join(condition.kind === 'all' ? ' and ' : ' or ')
  }
}