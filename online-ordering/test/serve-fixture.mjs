import { createOrderingService } from '../server.mjs';
import { randomBytes } from 'node:crypto';
import { mkdirSync, writeFileSync, existsSync } from 'node:fs';
import { resolve, basename, join } from 'node:path';
const directory = resolve(process.argv[2] ?? '');
if (!/^CodexOnlineTest_[a-f0-9]{32}$/.test(basename(directory))) throw new Error('A generated integration-test directory is required.');
mkdirSync(directory, { recursive: true });
const key = randomBytes(32).toString('base64url');
const service = createOrderingService({ dataDirectory: join(directory, 'web-data'), apiKey: key });
let heartbeat;
service.server.listen(0, '127.0.0.1', async () => {
  const url = `http://127.0.0.1:${service.server.address().port}`;
  writeFileSync(join(directory, 'connection.json'), JSON.stringify({ url: `http://127.0.0.1:${service.server.address().port}`, key }), { mode: 0o600 });
  if (process.argv.includes('--preview')) {
    const dishes = [['Nasi Lemak', 'House favourites', 1250], ['Chicken Rice', 'House favourites', 1400], ['Roti Canai', 'From the griddle', 250], ['Masala Thosai', 'From the griddle', 650], ['Mee Goreng', 'House favourites', 1050], ['Teh Tarik', 'Drinks', 350], ['Iced Kopi', 'Drinks', 400], ['Fresh Lime', 'Drinks', 450], ['Cereal Breakfast', 'Breakfast', 2500]];
    const menu = { name: 'The Daily Table', address: 'Local preview · Synthetic menu, no real orders', version: 'preview-v1', taxType: 'Exclusive', parcelCents: 0, deliveryCents: 0, modes: ['dinein', 'takeaway'], tables: ['10'], items: dishes.map(([name, category, cents], i) => ({ id: `dish-${i}`, name, category, prices: { dinein: cents, takeaway: cents }, sstBps: 600, serviceBps: 0 })) };
    await fetch(url + '/api/pos/menu', { method: 'PUT', headers: { Authorization: `Bearer ${key}`, 'Content-Type': 'application/json' }, body: JSON.stringify(menu) });
    heartbeat = setInterval(() => fetch(url + '/api/pos/poll', { method: 'POST', headers: { Authorization: `Bearer ${key}`, 'Content-Type': 'application/json' }, body: '{}' }).catch(() => {}), 15000);
  }
  console.log('Synthetic integration service ready.');
});
const timer = setInterval(() => { if (existsSync(join(directory, 'stop'))) { clearInterval(timer); clearInterval(heartbeat); service.close(); } }, 500);
