import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { webcrypto } from 'node:crypto';
import { runInNewContext } from 'node:vm';
test('Checkout keys work on HTTP Wi-Fi pages without crypto.randomUUID', () => {
  const source = readFileSync(new URL('../public/app.js', import.meta.url), 'utf8');
  const prefix = source.slice(0, source.indexOf('const params ='));
  const keys = runInNewContext(prefix + '; Array.from({length:100},()=>newOrderKey())', { crypto: { getRandomValues: value => webcrypto.getRandomValues(value) } });
  assert.equal(new Set(keys).size, 100);
  for (const key of keys) assert.match(key, /^[a-f0-9]{8}-[a-f0-9]{4}-4[a-f0-9]{3}-[89ab][a-f0-9]{3}-[a-f0-9]{12}$/);
});
