import { test, expect } from '@playwright/test'
import { fileURLToPath } from 'node:url'

const button = (page, name) => page.getByRole('button', { name, exact: true })
const dialog = page => page.getByRole('dialog')
const example = fileURLToPath(new URL('../../../examples/sc01/postrojenje-a.json', import.meta.url))
const unsupported = fileURLToPath(new URL('../../../contracts/project-export/examples/project-export.unsupported-version.json', import.meta.url))

async function projects(page) {
  const result = await page.request.get('/api/v1/projects')
  expect(result.ok()).toBeTruthy()
  return (await result.json()).projects
}

async function create(page, name) {
  await button(page, '+ New project').click()
  await page.getByLabel('Project name', { exact: true }).fill(name)
  await button(page, 'Create project').click()
  await expect(dialog(page).getByRole('heading', { name, exact: true })).toBeVisible()
  const id = await dialog(page).locator('dd').first().innerText()
  await expect(dialog(page).getByText('v1 · CREATED')).toBeVisible()
  await button(page, 'Close').click()
  return id
}

async function startImport(page, file, name) {
  await button(page, 'Import').click()
  await page.getByLabel('Project export file').setInputFiles(file)
  if (name) await page.getByLabel('New project name (optional)').fill(name)
  await button(page, 'Import project').click()
}

test.beforeEach(async ({ page }) => {
  await page.goto('/projects')
  await expect(page.getByRole('status').filter({ hasText: 'Loading projects' })).toHaveCount(0)
})

test('creates Primer postrojenja with a visible ID and initial version', async ({ page }) => {
  const id = await create(page, 'Primer postrojenja')
  expect(id).toMatch(/^[\da-f-]{36}$/i)
  await expect(button(page, 'Primer postrojenja').last()).toBeVisible()
  expect(await projects(page)).toContainEqual(expect.objectContaining({ projectId: id, configVersion: 1 }))
})

test('copies a project and preserves the original', async ({ page }) => {
  const name = 'Source ' + crypto.randomUUID()
  const id = await create(page, name)
  const source = await (await page.request.get('/api/v1/projects/' + id)).json()
  await button(page, 'Copy ' + name).click()
  await page.getByLabel('Copy name').fill(name + ' copy')
  await button(page, 'Copy project').click()
  await button(page, name + ' copy').click()
  await expect(dialog(page).getByText('v1 · COPIED')).toBeVisible()
  expect(await dialog(page).locator('dd').first().innerText()).not.toBe(id)
  expect(await (await page.request.get('/api/v1/projects/' + id)).json()).toEqual(source)
})

test('imports the example, downloads its JSON and imports it as a new project', async ({ page }, info) => {
  const name = 'Postrojenje A ' + crypto.randomUUID()
  await startImport(page, example, name)
  await button(page, 'Export ' + name).click()
  const downloading = page.waitForEvent('download')
  await button(page, 'Download project JSON').click()
  const download = await downloading
  const file = info.outputPath('export.json')
  await download.saveAs(file)
  await button(page, 'Close').click()
  await startImport(page, file, name + ' imported')
  await button(page, name + ' imported').click()
  await expect(dialog(page).getByText('v1 · IMPORTED')).toBeVisible()
  const list = await projects(page)
  const source = list.find(p => p.name === name)
  const imported = list.find(p => p.name === name + ' imported')
  expect(download.suggestedFilename()).toBe('project-' + source.projectId + '.json')
  expect(imported.configVersion).toBe(1)
  expect(imported.projectId).not.toBe(source.projectId)
})

test('rejects an unsupported version without adding a project', async ({ page }) => {
  const before = await projects(page)
  const response = page.waitForResponse(r => r.url().includes('/projects/import') && r.request().method() === 'POST')
  await startImport(page, unsupported)
  expect((await response).status()).toBe(422)
  await expect(page.getByText('This export uses an unsupported schema version.')).toBeVisible()
  expect(await projects(page)).toEqual(before)
})
