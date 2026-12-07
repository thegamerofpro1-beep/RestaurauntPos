import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, dirname, resolve, basename } from 'node:path';
import { randomBytes, randomUUID, createHash } from 'node:crypto';
import { once } from 'node:events';
import { createOrderingService, quoteOrder } from '../server.mjs';

const sample = () => ({ name: 'Test Kitchen', address: 'Synthetic test menu', version: 'fixture-v1', taxType: 'Exclusive', parcelCents: 0, deliveryCents: 300,
  modes: ['dinein', 'takeaway', 'delivery'], tables: ["Chef's 台 10"], items: [{ id: 'cereal', name: 'Cereal', category: 'Breakfast', prices: { dinein: 2500, takeaway: 2500, delivery: 2600 }, sstBps: 600, serviceBps: 0 },
    { id: 'tea', name: 'Tea', category: 'Drinks', prices: { dinein: 105, takeaway: 105, delivery: 105 }, sstBps: 0, serviceBps: 0 }] });
async function fixture(fn, options = {}) {
  const dir = mkdtempSync(join(tmpdir(), 'hitech-online-test-')), key = randomBytes(32).toString('base64url');
  const service = createOrderingService({ dataDirectory: dir, apiKey: key, publicOrigin: 'https://orders.example.test', ...options });
  service.server.listen(0, '127.0.0.1'); await once(service.server, 'listening');
  const base = `http://127.0.0.1:${service.server.address().port}`;
  if (options.managedHosting) options.localOrigins.push(base, 'http://192.168.2.20:8080');
  const request = async (path, data, auth = false, method = 'POST', extra = {}) => {
    const response = await fetch(base + path, { method, headers: { ...(data === undefined ? {} : { 'Content-Type': 'application/json' }), ...(auth ? { Authorization: `Bearer ${key}` } : {}), ...extra }, body: data === undefined ? undefined : JSON.stringify(data) });
    return { status: response.status, data: await response.json() };
  };
  try { await fn({ service, request, base, dir, key }); }
  finally {
    const closing = once(service.server, 'close'); service.close(); await closing;
    assert.equal(dirname(resolve(dir)), resolve(tmpdir())); assert.ok(basename(dir).startsWith('hitech-online-test-'));
    rmSync(dir, { recursive: true });
  }
}
test('Money: exclusive/inclusive tax, service charge, quantities and 10-sen rounding', () => {
  const menu = sample(); menu.items[0].serviceBps = 1000;
  const q = quoteOrder(menu, { mode: 'takeaway', items: [{ id: 'cereal', quantity: 2 }, { id: 'tea', quantity: 1 }] });
  assert.equal(q.subtotalCents, 5105); assert.equal(q.sstCents, 300); assert.equal(q.serviceCents, 500); assert.equal(q.grandTotalCents, 5910);
  menu.taxType = 'Inclusive';
  const inclusive = quoteOrder(menu, { mode: 'takeaway', items: [{ id: 'cereal', quantity: 1 }] });
  assert.equal(inclusive.grandTotalCents, 2500); assert.equal(inclusive.sstCents, 142); assert.equal(inclusive.serviceCents, 227);
  assert.throws(() => quoteOrder(menu, { mode: 'takeaway', items: [{ id: 'tea', quantity: -1 }] }));
  assert.throws(() => quoteOrder(menu, { mode: 'takeaway', items: [{ id: 'tea', quantity: 1.2 }] }));
});
test('Order survives delivery/retry, prices are server-owned, status and tracking are private', async () => fixture(async ({ request }) => {
  assert.equal((await request('/api/pos/poll', {})).status, 401);
  assert.equal((await request('/api/menu', undefined, false, 'GET')).status, 503);
  assert.equal((await request('/api/pos/menu', sample(), true, 'PUT')).status, 200);
  const visible = await request('/api/menu', undefined, false, 'GET'); assert.equal(visible.data.tables, undefined); assert.equal(visible.data.modes.includes('dinein'), false);
  const body = { menuVersion: 'fixture-v1', mode: 'takeaway', items: [{ id: 'cereal', quantity: 1, price: 1 }], customer: { name: 'Fixture', phone: '0123456789' } };
  const key = randomUUID();
  const order = await request('/api/orders', body, false, 'POST', { 'Idempotency-Key': key }); assert.equal(order.status, 201);
  const replay = await request('/api/orders', body, false, 'POST', { 'Idempotency-Key': key }); assert.equal(replay.data.tracking, order.data.tracking);
  const tracking = await request(`/api/orders/${order.data.tracking}`, undefined, false, 'GET'); assert.equal(tracking.data.quote.grandTotalCents, 2650); assert.equal(tracking.data.customer, undefined);
  const polled = await request('/api/pos/poll', {}, true); assert.equal(polled.data.orders.length, 1);
  const id = polled.data.orders[0].id;
  assert.equal((await request(`/api/pos/orders/${id}/status`, { status: 'Completed' }, true)).status, 409);
  assert.equal((await request(`/api/pos/orders/${id}/status`, { status: 'Accepted' }, true)).status, 200);
  assert.equal((await request('/api/pos/ack', { ids: [id] }, true)).status, 200);
  assert.equal((await request('/api/pos/poll', {}, true)).data.orders.length, 0);
  assert.equal((await request(`/api/orders/${order.data.tracking}`, undefined, false, 'GET')).data.status, 'Accepted');
  assert.equal((await request('/api/orders', { ...body, items: [{ id: 'tea', quantity: 2 }] }, false, 'POST', { 'Idempotency-Key': key })).status, 409);
}));
test('Signed QR table, Unicode labels, stale menus and cross-origin requests', async () => fixture(async ({ request }) => {
  await request('/api/pos/menu', sample(), true, 'PUT');
  const links = await request('/api/pos/qr-links', undefined, true, 'GET');
  const url = new URL(links.data.links[1].url);
  const visible = await request('/api/menu' + url.search, undefined, false, 'GET'); assert.equal(visible.data.dineInTable, "Chef's 台 10");
  const body = { menuVersion: 'fixture-v1', mode: 'dinein', table: url.searchParams.get('table'), tableToken: url.searchParams.get('token'), items: [{ id: 'tea', quantity: 1 }], customer: { name: 'Test' } };
  assert.equal((await request('/api/orders', { ...body, tableToken: 'fake' }, false, 'POST', { 'Idempotency-Key': randomUUID() })).status, 400);
  assert.equal((await request('/api/orders', body, false, 'POST', { 'Idempotency-Key': randomUUID() })).status, 201);
  assert.equal((await request('/api/quote', { ...body, menuVersion: 'old' })).status, 409);
  assert.equal((await request('/api/quote', body, false, 'POST', { Origin: 'https://attacker.example' })).status, 403);
}));
test('Restart preserves orders and keys; a lost response can be retried while offline', async () => fixture(async ({ service, request, dir, key }) => {
  await request('/api/pos/menu', sample(), true, 'PUT');
  const body = { menuVersion: 'fixture-v1', mode: 'takeaway', items: [{ id: 'tea', quantity: 1 }], customer: { name: 'Restart fixture', phone: '0123456789' } };
  const retryKey = randomUUID(), first = await request('/api/orders', body, false, 'POST', { 'Idempotency-Key': retryKey });
  const updated = sample(); updated.version = 'fixture-v2'; updated.items[1].prices.takeaway = 999;
  await request('/api/pos/menu', updated, true, 'PUT');
  assert.equal((await request('/api/orders', body, false, 'POST', { 'Idempotency-Key': retryKey })).data.tracking, first.data.tracking);
  const restarted = createOrderingService({ dataDirectory: dir, apiKey: key, publicOrigin: 'https://orders.example.test' });
  restarted.server.listen(0, '127.0.0.1'); await once(restarted.server, 'listening');
  const base = `http://127.0.0.1:${restarted.server.address().port}`;
  try {
    assert.equal((await (await fetch(base + '/api/menu')).json()).orderingAvailable, false);
    const replay = await fetch(base + '/api/orders', { method: 'POST', headers: { 'Content-Type': 'application/json', 'Idempotency-Key': retryKey }, body: JSON.stringify(body) });
    assert.equal(replay.status, 200); assert.equal((await replay.json()).tracking, first.data.tracking);
    const offline = await fetch(base + '/api/orders', { method: 'POST', headers: { 'Content-Type': 'application/json', 'Idempotency-Key': randomUUID() }, body: JSON.stringify({ ...body, menuVersion: 'fixture-v2' }) });
    assert.equal(offline.status, 503);
    const poll = await fetch(base + '/api/pos/poll', { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${key}` }, body: '{}' });
    const orders = (await poll.json()).orders; assert.equal(orders.length, 1); assert.equal(orders[0].quote.grandTotalCents, 110);
    const cancelled = await fetch(base + `/api/pos/orders/${orders[0].id}/status`, { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${key}` }, body: JSON.stringify({ status: 'Cancelled', reason: 'Fixture cancellation' }) });
    assert.equal(cancelled.status, 200);
    assert.equal((await (await fetch(base + '/api/orders/' + first.data.tracking)).json()).status, 'Cancelled');
  } finally { const closing = once(restarted.server, 'close'); restarted.close(); await closing; }
}));
test('Invalid input fails without creating orders', async () => fixture(async ({ request, base }) => {
  await request('/api/pos/menu', sample(), true, 'PUT');
  assert.equal((await request('/api/quote', [])).status, 400);
  assert.equal((await request('/api/quote', { mode: 'takeaway', menuVersion: 'fixture-v1', items: [null] })).status, 400);
  assert.equal((await request('/api/orders', { mode: 'takeaway', customer: null, items: [] }, false, 'POST', { 'Idempotency-Key': randomUUID() })).status, 400);
  const oversized = await fetch(base + '/api/quote', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ notes: 'x'.repeat(65000) }) });
  assert.equal(oversized.status, 413);
  assert.equal((await request('/api/pos/poll', {}, true)).data.orders.length, 0);
}));
test('Managed local and ngrok addresses share orders; management is never forwarded publicly', async () => fixture(async ({ request }) => {
  await request('/api/pos/menu', sample(), true, 'PUT');
  const local = await request('/api/pos/qr-links?scope=local', undefined, true, 'GET');
  assert.ok(local.data.links[0].url.startsWith('http://192.168.2.20:8080/'));
  assert.equal((await request('/api/pos/hosting', { publicOrigin: 'http://unsafe.example' }, true, 'PUT')).status, 400);
  assert.equal((await request('/api/pos/hosting', { publicOrigin: 'https://orders.ngrok-free.app' }, true, 'PUT')).status, 200);
  const links = await request('/api/pos/qr-links', undefined, true, 'GET');
  assert.ok(links.data.links[0].url.startsWith('https://orders.ngrok-free.app/'));
  assert.equal((await request('/api/pos/poll', {}, true, 'POST', { 'X-Forwarded-For': '198.51.100.20' })).status, 403);
  assert.equal((await request('/api/pos/hosting', undefined, false, 'GET')).status, 401);
  const body = { menuVersion: 'fixture-v1', mode: 'takeaway', items: [{ id: 'tea', quantity: 1 }], customer: { name: 'Local fixture', phone: '0000000000' } };
  assert.equal((await request('/api/orders', body, false, 'POST', { Origin: 'http://192.168.2.20:8080', 'Idempotency-Key': randomUUID() })).status, 201);
  assert.equal((await request('/api/orders', body, false, 'POST', { Origin: 'https://orders.ngrok-free.app', 'Idempotency-Key': randomUUID() })).status, 201);
  assert.equal((await request('/api/pos/poll', {}, true)).data.orders.length, 2);
  assert.equal((await request('/api/orders', body, false, 'POST', { Origin: 'https://attacker.example', 'Idempotency-Key': randomUUID() })).status, 403);
  await request('/api/pos/hosting', { publicOrigin: '' }, true, 'PUT');
  assert.equal((await request('/api/quote', body, false, 'POST', { Origin: 'https://orders.ngrok-free.app' })).status, 403);
  assert.equal((await request('/api/quote', body, false, 'POST', { Origin: 'http://192.168.2.20:8080' })).status, 200);
}, { managedHosting: true, localOrigins: [] }));
