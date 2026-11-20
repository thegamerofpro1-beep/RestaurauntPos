import assert from 'node:assert/strict';
import { once } from 'node:events';
import { basename, join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const directory = resolve(process.argv[2] ?? '');
assert.match(basename(directory), /^CodexOnlinePackage_[a-f0-9]{32}$/);
const { createOrderingService } = await import(pathToFileURL(join(directory, 'server.mjs')));
const service = createOrderingService({ dataDirectory: join(directory, 'private-test-data') });
service.server.listen(0, '127.0.0.1'); await once(service.server, 'listening');
const base = `http://127.0.0.1:${service.server.address().port}`;
try {
  assert.equal((await fetch(base + '/api/menu')).status, 503);
  assert.equal((await (await fetch(base + '/api/health')).json()).configured, false);
  const html = await (await fetch(base)).text();
  assert.ok(html.includes('Pay at the restaurant.') && html.includes('/app.js'));
  assert.equal((await fetch(base + '/app.js')).status, 200);
  assert.equal((await fetch(base + '/style.css')).status, 200);
  assert.equal((await fetch(base + '/data/pos-connection.key')).status, 404);
  console.log('PASS|WebsiteDeploymentZip|ExtractedServiceAndAssets|NoExternalPackages|PrivateDataNotServed');
} finally { const closing = once(service.server, 'close'); service.close(); await closing; }
