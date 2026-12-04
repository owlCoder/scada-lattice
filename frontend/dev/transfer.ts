import { createHash } from 'node:crypto'
import type { ProjectSummary } from '../src/projects/types.ts'
import { nameError } from '../src/projects/name.ts'

type Source = Pick<ProjectSummary, 'projectId' | 'name' | 'configVersion'>
const format = 'scadalattice-project'
const schemaVersion = '1.0'

function checksum(exportedAt: string, source: Source) {
  const encodedName = JSON.stringify(source.name).replace(/\\"|[^\x20-\x7e]|[<>&'+`]/g, char =>
    '\u005c\u0075' + (char === '\\"' ? 34 : char.charCodeAt(0)).toString(16).toUpperCase().padStart(4, '0'))
  const content = '{"format":"' + format + '","schemaVersion":"1.0","exportedAt":"' + exportedAt +
    '","source":{"projectId":"' + source.projectId.toLowerCase() + '","name":' + encodedName +
    ',"configVersion":' + source.configVersion + '},"sections":[]}'
  return 'sha256:' + createHash('sha256').update(content).digest('hex')
}

export function demoExport({ projectId, name, configVersion }: ProjectSummary) {
  const exportedAt = new Date().toISOString().replace(/\.\d{3}Z$/, '+00:00')
  const source = { projectId, name, configVersion }
  return { format, schemaVersion, exportedAt, source, sections: [], checksum: checksum(exportedAt, source) }
}

function invalid(path: string) {
  return { status: 400, details: { reasonCode: 'IMPORT_FORMAT_INVALID', errors: [{ path, message: 'Invalid export field.' }] } } as const
}

export function readDemoExport(raw: Buffer) {
  let doc
  try { doc = JSON.parse(raw.toString('utf8')) } catch { return invalid('$') }
  if (doc?.format !== format) return invalid('$.format')
  if (typeof doc.schemaVersion !== 'string') return invalid('$.schemaVersion')
  if (doc.schemaVersion !== schemaVersion) return { status: 422, details: { domainCode: 'UNSUPPORTED_SCHEMA_VERSION' } } as const
  const extra = Object.keys(doc).find(k => !['format','schemaVersion','exportedAt','source','sections','checksum'].includes(k))
  if (extra) return invalid('$.' + extra)
  const src = doc.source
  if (!src || typeof src !== 'object') return invalid('$.source')
  const extraSource = Object.keys(src).find(k => !['projectId','name','configVersion'].includes(k))
  if (extraSource) return invalid('$.source.' + extraSource)
  if (typeof src.projectId !== 'string' || !/^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i.test(src.projectId)) return invalid('$.source.projectId')
  if (typeof src.name !== 'string' || nameError(src.name)) return invalid('$.source.name')
  if (!Number.isInteger(src.configVersion) || src.configVersion < 1) return invalid('$.source.configVersion')
  if (typeof doc.exportedAt !== 'string' || !/(Z|\+00:00)$/.test(doc.exportedAt) || !Number.isFinite(Date.parse(doc.exportedAt))) return invalid('$.exportedAt')
  if (!Array.isArray(doc.sections)) return invalid('$.sections')
  if (doc.sections.length) return { status: 422, details: { domainCode: 'UNKNOWN_SECTION', sectionPath: '$.sections[0]' } } as const
  if (typeof doc.checksum !== 'string' || !/^sha256:[a-f0-9]{64}$/.test(doc.checksum)) return invalid('$.checksum')
  const time = doc.exportedAt.replace(/Z$/, '+00:00').replace(/(\.\d*?)0+(?=\+)/, '$1').replace('.+', '+')
  if (doc.checksum !== checksum(time, src)) return { status: 422, details: { domainCode: 'CHECKSUM_MISMATCH' } } as const
  return { name: String(src.name) } as const
}
