import { expect, it } from 'vitest'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { demoExport, readDemoExport } from './transfer'

it('reads the contract examples and rejects changed content', () => {
  const examples = resolve(process.cwd(), '../contracts/project-export/examples')
  const valid = readFileSync(resolve(examples, 'project-export.valid.json'))
  expect(readDemoExport(valid)).toEqual({ name: 'Postrojenje A' })
  expect(readDemoExport(readFileSync(resolve(examples, 'project-export.unsupported-version.json'))).details?.domainCode).toBe('UNSUPPORTED_SCHEMA_VERSION')
  expect(readDemoExport(Buffer.from(valid.toString().replace('Postrojenje A', 'Postrojenje B'))).status).toBe(422)
})

it('reads an exported demo project', () => {
  const doc = demoExport({ projectId: '6f1c2b7e-1d2a-4c3b-9e8f-0a1b2c3d4e5f', name: 'Čačak A', configVersion: 3, status: 'Active', createdAt: '', updatedAt: '' })
  expect(readDemoExport(Buffer.from(JSON.stringify(doc)))).toEqual({ name: 'Čačak A' })
})
