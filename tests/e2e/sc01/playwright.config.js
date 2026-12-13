import { defineConfig } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { fileURLToPath } from 'node:url'

const frontend = fileURLToPath(new URL('../../../frontend/', import.meta.url))
const token = process.env.SC01_E2E_TOKEN ||= randomUUID()

export default defineConfig({
  testDir: '.',
  testMatch: 'projects.spec.js',
  workers: 1,
  use: {
    baseURL: 'http://127.0.0.1:5179',
    channel: process.env.SC01_BROWSER_CHANNEL || undefined,
    extraHTTPHeaders: { 'X-SC01-Test': token },
    trace: 'retain-on-failure',
  },
  webServer: [
    {
      command: 'dotnet run --project host/Sc01E2E.csproj --no-launch-profile',
      url: 'http://127.0.0.1:5271/ready',
      env: { SC01_E2E_TOKEN: token },
      timeout: 120000,
    },
    {
      command: 'npm run dev -- --host 127.0.0.1 --port 5179 --strictPort',
      cwd: frontend,
      env: { SC01_API_TARGET: 'http://127.0.0.1:5271' },
      url: 'http://127.0.0.1:5179',
    },
  ],
})
