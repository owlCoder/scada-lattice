import { demoExport, readDemoExport } from './dev/transfer.ts'
import { createHash, randomUUID } from 'node:crypto'
import { nameError } from './src/projects/name.ts'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { defineConfig, loadEnv } from 'vite'
import type { ProjectSummary } from './src/projects/types.ts'

const names = ['North Plant', 'Assembly Line 04', 'Cold Storage', 'Pumping Station B', 'Storage & Distribution', 'Process Sandbox']
const commandRoute = '^/api/v1/projects/[^/]+/(?:command-targets|instances/[^/]+/commands)(?:[/?]|$)'
const commandPath = new RegExp(commandRoute)
const loopback = new Set(['127.0.0.1', '::1', '::ffff:127.0.0.1'])
const projects: ProjectSummary[] = names.map((name, index) => ({
  projectId: '16567608-cf84-4186-820b-214944cb000' + index,
  name,
  configVersion: 6 - index,
  status: 'Active',
  createdAt: '2026-11-01T09:00:00Z',
  updatedAt: new Date(Date.UTC(2026, 10, 30 - index, 12)).toISOString(),
}))

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), ['SC01_', 'SC06_', 'VITE_SC06_'])
  const backendDemo = mode !== 'production' && env.VITE_SC06_API_MODE === 'backend-demo'
  if (backendDemo && (!env.SC06_API_TARGET || !env.SC06_DEMO_OPERATOR_TOKEN || !env.SC06_DEMO_VIEWER_TOKEN)) {
    throw new Error('SC-06 backend demo requires SC06_API_TARGET and both demo role tokens.')
  }
  if (backendDemo && !['localhost', '127.0.0.1', '[::1]'].includes(new URL(env.SC06_API_TARGET).hostname)) {
    throw new Error('SC-06 backend demo credentials can only be sent to a loopback API target.')
  }

  return {
    plugins: [react(), tailwindcss(), {
      name: 'sc01-demo-project-list',
      apply: 'serve',
      configureServer(server) {
        if (env.SC01_API_TARGET) return
        const requests = new Map<string, { project: ProjectSummary; sourceId?: string; fingerprint?: string }>()
        const importedIds = new Set<string>()
        const copiedIds = new Set<string>()
        server.middlewares.use(async (req, res, next) => {
          const path = req.url?.split('?')[0]
          if (path && commandPath.test(path)) return next()
          const base = '/api/v1/projects'
          function send(status: number, body: unknown) {
            res.writeHead(status, { 'Content-Type': 'application/json' })
            res.end(JSON.stringify(body))
          }
          function reject(status: number, code: string, details: Record<string, unknown>) {
            send(status, { error: { code, details, correlationId: randomUUID() } })
          }
          if (path === base && req.method === 'GET') return send(200, { projects })
          if (req.method === 'GET' && path?.endsWith('/export')) {
            const project = projects.find(item => path === base + '/' + item.projectId + '/export')
            if (!project) return reject(404, 'NOT_FOUND', {})
            res.setHeader('Content-Disposition', 'attachment; filename=project-' + project.projectId + '.json')
            return send(200, demoExport(project))
          }
          if (path?.startsWith(base + '/') && req.method === 'GET') {
            const project = projects.find(item => path === base + '/' + item.projectId)
            if (!project) return reject(404, 'NOT_FOUND', {})
            const start = Date.parse(project.createdAt)
            const duration = Date.parse(project.updatedAt) - start
            const versions = Array.from({ length: project.configVersion }, (_, index) => ({
              version: index + 1,
              changedBy: 'demo-user',
              occurredAt: new Date(start + duration * index / Math.max(1, project.configVersion - 1)).toISOString(),
              reason: index > 0 ? 'CONFIG_CHANGED' : importedIds.has(project.projectId) ? 'IMPORTED' : copiedIds.has(project.projectId) ? 'COPIED' : 'CREATED',
            }))
            return send(200, { ...project, ownerId: 'demo-user', versions })
          }
          const importing = path === base + '/import'
          const sourceId = path?.match(/^\/api\/v1\/projects\/([^/]+)\/copy$/)?.[1]
          if (req.method !== 'POST' || (path !== base && !sourceId && !importing)) return next()
          if (sourceId && !projects.some(item => item.projectId === sourceId)) return reject(404, 'NOT_FOUND', {})
          const key = req.headers['idempotency-key']
          if (typeof key !== 'string' || !/^[A-Za-z0-9._:-]{1,128}$/.test(key)) {
            return reject(400, 'VALIDATION_ERROR', { reasonCode: 'IDEMPOTENCY_KEY_INVALID' })
          }
          let fingerprint: string | undefined
          let name: string
          try {
            const chunks: Buffer[] = []
            let length = 0
            for await (const chunk of req) {
              length += chunk.length
              if (length <= 10 * 1024 * 1024) chunks.push(Buffer.from(chunk))
            }
            if (length > 10 * 1024 * 1024) return reject(413, 'VALIDATION_ERROR', { reasonCode: 'IMPORT_TOO_LARGE' })
            const raw = Buffer.concat(chunks)
            if (importing) {
              const parsed = readDemoExport(raw)
              if (parsed.status) return reject(parsed.status, parsed.status === 400 ? 'VALIDATION_ERROR' : 'DOMAIN_RULE', parsed.details)
              const override = new URL(req.url!, 'http://localhost').searchParams.get('name')
              name = (override ?? parsed.name).trim()
              fingerprint = createHash('sha256').update(raw).digest('hex')
            } else {
              const body = JSON.parse(raw.toString('utf8'))
              name = typeof body?.name === 'string' ? body.name.trim() : ''
            }
          } catch {
            return reject(400, 'VALIDATION_ERROR', {})
          }
          if (nameError(name)) return reject(400, 'VALIDATION_ERROR', { domainCode: 'PROJECT_NAME_INVALID' })
          const requestKey = (importing ? 'import:' : sourceId ? 'copy:' : 'create:') + key
          const previous = requests.get(requestKey)
          let project = previous?.project
          if (previous && (previous.project.name !== name || previous.sourceId !== sourceId || previous.fingerprint !== fingerprint)) return reject(409, 'CONFLICT', { reasonCode: 'IDEMPOTENCY_CONFLICT' })
          if (!project) {
            if (projects.some(item => item.name === name)) return reject(409, 'CONFLICT', { domainCode: 'DUPLICATE_PROJECT_NAME' })
            const now = new Date().toISOString()
            project = { projectId: randomUUID(), name, configVersion: 1, status: 'Active', createdAt: now, updatedAt: now }
            projects.push(project)
            requests.set(requestKey, { project, sourceId, fingerprint })
            if (importing) importedIds.add(project.projectId)
            if (sourceId) copiedIds.add(project.projectId)
          }
          res.setHeader('Location', base + '/' + project.projectId)
          send(201, { projectId: project.projectId, configVersion: 1, status: sourceId ? 'COPIED' : 'CREATED' })
        })
      },
    }],
    server: {
      proxy: {
        ...(env.SC06_API_TARGET && {
          [commandRoute]: {
            target: env.SC06_API_TARGET,
            configure(proxy) {
              proxy.on('proxyReq', (proxyRequest, request) => {
                const role = request.headers['x-sc06-demo-role']
                proxyRequest.removeHeader('X-SC06-Demo-Role')
                if (!backendDemo || !request.socket.remoteAddress || !loopback.has(request.socket.remoteAddress)) return
                const token = role === 'operator' ? env.SC06_DEMO_OPERATOR_TOKEN
                  : role === 'viewer' ? env.SC06_DEMO_VIEWER_TOKEN : undefined
                if (token) proxyRequest.setHeader('Authorization', 'Bearer ' + token)
              })
            },
          },
        }),
        ...(env.SC01_API_TARGET && { '/api': env.SC01_API_TARGET }),
      },
    },
  }
})
