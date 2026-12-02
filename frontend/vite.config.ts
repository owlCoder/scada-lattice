import { randomUUID } from 'node:crypto'
import { nameError } from './src/projects/name.ts'
import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'
import type { ProjectSummary } from './src/projects/api.ts'

const names = ['North Plant', 'Assembly Line 04', 'Cold Storage', 'Pumping Station B', 'Storage & Distribution', 'Process Sandbox']
const projects: ProjectSummary[] = names.map((name, index) => ({
  projectId: '16567608-cf84-4186-820b-214944cb000' + index,
  name,
  configVersion: 6 - index,
  status: 'Active',
  createdAt: '2026-11-01T09:00:00Z',
  updatedAt: new Date(Date.UTC(2026, 10, 30 - index, 12)).toISOString(),
}))

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), 'SC01_')
  return {
    plugins: [react(), {
      name: 'sc01-demo-project-list',
      apply: 'serve',
      configureServer(server) {
        if (env.SC01_API_TARGET) return
        const requests = new Map<string, { project: ProjectSummary; sourceId?: string }>()
        const copiedIds = new Set<string>()
        server.middlewares.use(async (req, res, next) => {
          const path = req.url?.split('?')[0]
          const base = '/api/v1/projects'
          function send(status: number, body: unknown) {
            res.writeHead(status, { 'Content-Type': 'application/json' })
            res.end(JSON.stringify(body))
          }
          function reject(status: number, code: string, details: Record<string, string>) {
            send(status, { error: { code, details, correlationId: randomUUID() } })
          }
          if (path === base && req.method === 'GET') return send(200, { projects })
          if (path?.startsWith(base + '/') && req.method === 'GET') {
            const project = projects.find(item => path === base + '/' + item.projectId)
            if (!project) return reject(404, 'NOT_FOUND', {})
            const start = Date.parse(project.createdAt)
            const duration = Date.parse(project.updatedAt) - start
            const versions = Array.from({ length: project.configVersion }, (_, index) => ({
              version: index + 1,
              changedBy: 'demo-user',
              occurredAt: new Date(start + duration * index / Math.max(1, project.configVersion - 1)).toISOString(),
              reason: index > 0 ? 'CONFIG_CHANGED' : copiedIds.has(project.projectId) ? 'COPIED' : 'CREATED',
            }))
            return send(200, { ...project, ownerId: 'demo-user', versions })
          }
          const sourceId = path?.match(/^\/api\/v1\/projects\/([^/]+)\/copy$/)?.[1]
          if (req.method !== 'POST' || (path !== base && !sourceId)) return next()
          if (sourceId && !projects.some(item => item.projectId === sourceId)) return reject(404, 'NOT_FOUND', {})
          const key = req.headers['idempotency-key']
          if (typeof key !== 'string' || !/^[A-Za-z0-9._:-]{1,128}$/.test(key)) {
            return reject(400, 'VALIDATION_ERROR', { reasonCode: 'IDEMPOTENCY_KEY_INVALID' })
          }
          let name: string
          try {
            const chunks: Buffer[] = []
            for await (const chunk of req) chunks.push(Buffer.from(chunk))
            const body = JSON.parse(Buffer.concat(chunks).toString('utf8'))
            name = typeof body?.name === 'string' ? body.name.trim() : ''
          } catch {
            return reject(400, 'VALIDATION_ERROR', {})
          }
          if (nameError(name)) return reject(400, 'VALIDATION_ERROR', { domainCode: 'PROJECT_NAME_INVALID' })
          const requestKey = (sourceId ? 'copy:' : 'create:') + key
          const previous = requests.get(requestKey)
          let project = previous?.project
          if (previous && (previous.project.name !== name || previous.sourceId !== sourceId)) return reject(409, 'CONFLICT', { reasonCode: 'IDEMPOTENCY_CONFLICT' })
          if (!project) {
            if (projects.some(item => item.name === name)) return reject(409, 'CONFLICT', { domainCode: 'DUPLICATE_PROJECT_NAME' })
            const now = new Date().toISOString()
            project = { projectId: randomUUID(), name, configVersion: 1, status: 'Active', createdAt: now, updatedAt: now }
            projects.push(project)
            requests.set(requestKey, { project, sourceId })
            if (sourceId) copiedIds.add(project.projectId)
          }
          res.setHeader('Location', base + '/' + project.projectId)
          send(201, { projectId: project.projectId, configVersion: 1, status: sourceId ? 'COPIED' : 'CREATED' })
        })
      },
    }],
    server: { proxy: env.SC01_API_TARGET ? { '/api': env.SC01_API_TARGET } : undefined },
  }
})


