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
        server.middlewares.use((req, res, next) => {
          if (req.method !== 'GET' || req.url?.split('?')[0] !== '/api/v1/projects') return next()
          res.setHeader('Content-Type', 'application/json')
          res.end(JSON.stringify({ projects }))
        })
      },
    }],
    server: { proxy: env.SC01_API_TARGET ? { '/api': env.SC01_API_TARGET } : undefined },
  }
})
