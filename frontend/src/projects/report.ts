type Snapshot = {
  exportedAt: string
  source: { projectId: string; name: string; configVersion: number }
  sections: { name: string; version: string; data: unknown }[]
}

function escape(value: string) {
  return value.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
}

export function projectReport(snapshot: Snapshot) {
  const { source, sections } = snapshot
  const title = escape(source.name)
  const contents = sections.map(section =>
    '<section><h3>' + escape(section.name) + ' · v' + escape(section.version) +
    '</h3><pre>' + escape(JSON.stringify(section.data, null, 2)) + '</pre></section>'
  ).join('')
  return `<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
<title>${title} | SCADALattice</title><style>
body { max-width: 48rem; margin: 3rem auto; padding: 0 1.5rem; color: #172d38; font: 16px/1.6 system-ui,sans-serif; overflow-wrap: anywhere }
h1 { line-height: 1.2 } dt { color: #46616c } dd { margin: 0 0 1rem } pre { padding: 1rem; background: #edf4f5; white-space: pre-wrap }
</style></head><body><main><p>SCADALattice · Project report</p><h1>${title}</h1>
<dl><dt>Project ID</dt><dd>${escape(source.projectId)}</dd><dt>Configuration version</dt><dd>${escape(String(source.configVersion))}</dd>
<dt>Exported at (UTC)</dt><dd>${escape(new Date(snapshot.exportedAt).toUTCString())}</dd></dl>
<h2>Configuration sections</h2>${contents || '<p>No configuration sections in this export.</p>'}</main></body></html>`
}
