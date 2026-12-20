export type SimulatorTag = {
  id: string
  type: string
  access: string
  unit: string | null
  min: number | null
  max: number | null
}

export type SimulatorDefinition = {
  definitionId: string
  name: string
  schemaVersion: string
  parameters: Record<string, number>
  tags: SimulatorTag[]
  commands: { id: string; args: Record<string, string> }[]
}

export type SimulatorInstance = {
  instanceId: string
  projectId: string
  definitionId: string
  name: string
  state: string
  stateVersion: number
  parameters: Record<string, number>
}

export type NewInstance = {
  projectId: string
  definitionId: string
  name: string
  parameters: Record<string, number>
}

export type RegisteredInstance = {
  instanceId: string
  state: string
  stateVersion: number
  projectConfigVersion: number
  tags: SimulatorTag[]
}

export type RemovedInstance = {
  instanceId: string
  projectConfigVersion: number
  removedTagCount: number
}