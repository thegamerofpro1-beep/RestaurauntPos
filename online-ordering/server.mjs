import http from 'node:http';
import { DatabaseSync } from 'node:sqlite';
import { randomBytes, randomUUID, timingSafeEqual, createHash, createHmac, pbkdf2Sync } from 'node:crypto';
import { mkdirSync, readFileSync, writeFileSync, existsSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { isIP } from 'node:net';

const root = dirname(fileURLToPath(import.meta.url));
const fail = (status, message) => Object.assign(new Error(message), { status });
const text = (value, max, required = false) => {
  if (typeof value !== 'string' || value.length > max || /[\u0000-\u0008\u000b\u000c\u000e-\u001f]/.test(value) || (required && !value.trim())) throw fail(400, 'Please check the entered details.');
  return value.trim();
};
const integer = (value, min, max) => {
  if (!Number.isSafeInteger(value) || value < min || value > max) throw fail(400, 'Invalid amount or quantity.');
  return value;
};
const hash = value => createHash('sha256').update(value).digest('hex');
const sameSecret = (left, right) => {
  const a = createHash('sha256').update(String(left)).digest(), b = createHash('sha256').update(String(right)).digest();
  return timingSafeEqual(a, b);
};

// Compatible with POS Security/PinSecurity.vb PBKDF2-HMAC-SHA1 format: P1$<salt>$<hash>
export function verifyPinHash(pin, stored) {
  if (typeof pin !== 'string' || !pin || typeof stored !== 'string' || !stored.startsWith('P1$')) return false;
  const parts = stored.trim().split('$');
  if (parts.length !== 3) return false;
  try {
    const decodeCompact = value => {
      const normalized = value.replace(/-/g, '+').replace(/_/g, '/');
      const padded = normalized + '='.repeat((4 - normalized.length % 4) % 4);
      return Buffer.from(padded, 'base64');
    };
    const salt = decodeCompact(parts[1]), expected = decodeCompact(parts[2]);
    if (salt.length !== 8 || expected.length !== 24) return false;
    const derived = pbkdf2Sync(Buffer.from(pin, 'utf8'), salt, 100000, 24, 'sha1');
    return timingSafeEqual(expected, derived);
  } catch {
    return false;
  }
}

function normalizeModifiers(raw) {
  if (raw == null) return [];
  if (!Array.isArray(raw) || raw.length > 30) throw fail(400, 'Invalid dish modifiers.');
  const combined = new Map();
  for (const entry of raw) {
    if (!entry || typeof entry !== 'object' || Array.isArray(entry)) throw fail(400, 'Invalid modifier.');
    const id = text(entry.id, 64, true);
    const quantity = integer(entry.quantity ?? 1, 1, 20);
    combined.set(id, integer((combined.get(id) ?? 0) + quantity, 1, 20));
  }
  return [...combined].sort(([a], [b]) => a.localeCompare(b)).map(([id, quantity]) => ({ id, quantity }));
}

function normalizeOrderItems(rawItems) {
  if (!Array.isArray(rawItems) || rawItems.length < 1 || rawItems.length > 50) throw fail(400, 'Choose between 1 and 50 menu items.');
  const combined = new Map();
  for (const item of rawItems) {
    if (!item || typeof item !== 'object' || Array.isArray(item)) throw fail(400, 'Invalid menu item.');
    const id = text(item.id, 64, true);
    const quantity = integer(item.quantity, 1, 99);
    const modifiers = normalizeModifiers(item.modifiers);
    const note = text(item.note ?? '', 200);
    const key = JSON.stringify([id, modifiers, note]);
    const existing = combined.get(key);
    combined.set(key, { id, quantity: integer((existing?.quantity ?? 0) + quantity, 1, 99), modifiers, note });
  }
  return [...combined.entries()].sort(([a], [b]) => a.localeCompare(b)).map(([, value]) => value);
}

function checkoutInput(request, waiterSession = null) {
  if (!['dinein', 'takeaway', 'delivery'].includes(request.mode)) throw fail(400, 'Invalid order option.');
  const items = normalizeOrderItems(request.items);
  const isWaiter = !!waiterSession;
  const rawName = text(request.customer?.name ?? '', 150, !isWaiter);
  const customer = {
    name: rawName || (isWaiter ? `Table ${text(request.table ?? '', 30)}` : ''),
    phone: text(request.customer?.phone ?? '', 50, !isWaiter && request.mode !== 'dinein'),
    address: text(request.customer?.address ?? '', 250, request.mode === 'delivery')
  };
  if (customer.phone && !/^[+\d ()-]{6,50}$/.test(customer.phone)) throw fail(400, 'Please check the contact number.');
  return {
    menuVersion: text(request.menuVersion, 80, true),
    mode: request.mode,
    items,
    customer,
    notes: text(request.notes ?? '', 500),
    table: request.mode === 'dinein' ? text(request.table, 30, true) : '',
    tableToken: request.mode === 'dinein' && !isWaiter ? text(request.tableToken, 80, true) : '',
    waiter: isWaiter ? { id: waiterSession.userId, name: waiterSession.name } : null
  };
}

export function roundRatio(value, numerator, denominator) {
  const n = BigInt(value) * BigInt(numerator), d = BigInt(denominator);
  const q = n / d, r = n % d;
  return Number(q + (r * 2n > d || (r * 2n === d && q % 2n !== 0n) ? 1n : 0n));
}

export function quoteOrder(menu, request) {
  const mode = request.mode;
  if (!menu.modes.includes(mode)) throw fail(400, 'This order option is unavailable.');
  const normalizedItems = normalizeOrderItems(request.items);
  const byId = new Map(menu.items.map(item => [item.id, item]));
  let subtotalCents = 0, sstCents = 0, serviceCents = 0, itemsTotalCents = 0, quantity = 0;
  const lines = [];
  for (const entry of normalizedItems) {
    const item = byId.get(entry.id);
    if (!item || item.available === false || item.prices[mode] == null) throw fail(409, 'An item is no longer available. Refresh the menu.');
    const baseRateCents = integer(item.prices[mode], 0, 100000000);
    const modById = new Map((item.modifiers ?? []).map(m => [m.id, m]));
    let modifierRateCents = 0;
    const modifiers = [];
    for (const selected of entry.modifiers) {
      const mod = modById.get(selected.id);
      if (!mod) throw fail(409, 'A selected modifier is no longer available. Refresh the menu.');
      const modRate = integer(mod.rateCents, 0, 100000000);
      modifierRateCents = integer(modifierRateCents + modRate * selected.quantity, 0, 100000000);
      modifiers.push({ id: mod.id, name: mod.name, rateCents: modRate, quantity: selected.quantity });
    }
    const rateCents = integer(baseRateCents + modifierRateCents, 0, 100000000);
    const amountCents = rateCents * entry.quantity, inclusive = menu.taxType === 'Inclusive';
    const lineSst = roundRatio(amountCents, item.sstBps, inclusive ? 10000 + item.sstBps : 10000);
    const lineService = roundRatio(amountCents, item.serviceBps, inclusive ? 10000 + item.serviceBps : 10000);
    const totalCents = amountCents + (inclusive ? 0 : lineSst + lineService);
    lines.push({
      id: entry.id,
      name: item.name,
      category: item.category,
      baseRateCents,
      rateCents,
      quantity: entry.quantity,
      amountCents,
      sstBps: item.sstBps,
      sstCents: lineSst,
      serviceBps: item.serviceBps,
      serviceCents: lineService,
      totalCents,
      modifiers,
      note: entry.note
    });
    subtotalCents += amountCents; sstCents += lineSst; serviceCents += lineService; itemsTotalCents += totalCents; quantity += entry.quantity;
  }
  integer(quantity, 1, 500);
  const chargeCents = mode === 'delivery' ? menu.deliveryCents : mode === 'takeaway' ? menu.parcelCents : 0;
  const beforeRounding = integer(itemsTotalCents + chargeCents, 0, 1000000000);
  const grandTotalCents = Math.floor((beforeRounding + 5) / 10) * 10;
  return { lines, quantity, subtotalCents, sstCents, serviceCents, chargeCents, roundingCents: grandTotalCents - beforeRounding, grandTotalCents, taxType: menu.taxType, currency: 'MYR' };
}

export function createOrderingService(options = {}) {
  const dataDirectory = resolve(options.dataDirectory ?? process.env.DATA_DIR ?? join(root, 'data'));
  mkdirSync(dataDirectory, { recursive: true, mode: 0o700 });
  let apiKey = options.apiKey ?? process.env.POS_API_KEY;
  const keyFile = join(dataDirectory, 'pos-connection.key');
  if (!apiKey) {
    if (!existsSync(keyFile)) writeFileSync(keyFile, randomBytes(32).toString('base64url'), { flag: 'wx', mode: 0o600 });
    apiKey = readFileSync(keyFile, 'utf8').trim();
  }
  if (!/^[A-Za-z0-9_-]{32,256}$/.test(apiKey)) throw new Error('The POS connection key must be 32–256 letters, digits, underscores or hyphens.');
  let publicOrigin = options.publicOrigin ?? process.env.PUBLIC_ORIGIN ?? '';
  const managedHosting = options.managedHosting ?? process.env.MANAGED_HOSTING === '1';
  let localOrigins = options.localOrigins ?? JSON.parse(process.env.LOCAL_ORIGINS ?? '[]');
  const validLocalOrigin = value => {
    try { const u = new URL(value); return u.origin === value && u.protocol === 'http:' && (u.hostname === 'localhost' || u.hostname === '127.0.0.1' || /^10\./.test(u.hostname) || /^192\.168\./.test(u.hostname) || /^172\.(1[6-9]|2\d|3[01])\./.test(u.hostname)) && (u.hostname === 'localhost' || isIP(u.hostname) === 4); } catch { return false; }
  };
  if (!Array.isArray(localOrigins) || localOrigins.length > 30 || localOrigins.some(value => !validLocalOrigin(value))) throw new Error('Invalid local ordering addresses.');
  const isLoopback = req => ['127.0.0.1', '::1', '::ffff:127.0.0.1'].includes(req.socket.remoteAddress);
  if (process.env.NODE_ENV === 'production' && !publicOrigin && !managedHosting) throw new Error('Set PUBLIC_ORIGIN to the public HTTPS website address before production startup.');
  if (publicOrigin && (new URL(publicOrigin).protocol !== 'https:' || new URL(publicOrigin).origin !== publicOrigin || new URL(publicOrigin).username || new URL(publicOrigin).password)) throw new Error('PUBLIC_ORIGIN must be the website HTTPS origin without a path.');

  const db = new DatabaseSync(join(dataDirectory, 'orders.sqlite'));
  db.exec(`PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;
    CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY,value TEXT NOT NULL);
    CREATE TABLE IF NOT EXISTS images(hash TEXT PRIMARY KEY,mime TEXT NOT NULL,data BLOB NOT NULL);
    CREATE TABLE IF NOT EXISTS orders(sequence INTEGER PRIMARY KEY AUTOINCREMENT,id TEXT NOT NULL UNIQUE,tracking TEXT NOT NULL UNIQUE,
      idempotency TEXT NOT NULL UNIQUE,body_hash TEXT NOT NULL,created TEXT NOT NULL,status TEXT NOT NULL DEFAULT 'Pending',
      payload TEXT NOT NULL,acked INTEGER NOT NULL DEFAULT 0,reason TEXT NOT NULL DEFAULT '');`);
  const getSetting = key => db.prepare('SELECT value FROM settings WHERE key=?').get(key)?.value;
  const setSetting = (key, value) => db.prepare('INSERT INTO settings(key,value) VALUES(?,?) ON CONFLICT(key) DO UPDATE SET value=excluded.value').run(key, value);
  if (!getSetting('merchantId')) setSetting('merchantId', randomUUID());
  const merchantId = getSetting('merchantId');
  let menu = getSetting('menu') ? JSON.parse(getSetting('menu')) : null;
  let staff = getSetting('staff') ? JSON.parse(getSetting('staff')) : [];
  let tableStatuses = getSetting('tableStatuses') ? JSON.parse(getSetting('tableStatuses')) : [];
  let heartbeat = 0;
  const online = () => !!menu && Date.now() - heartbeat < (options.heartbeatWindowMs ?? 90000);
  const tableToken = table => createHmac('sha256', apiKey).update(`${merchantId}\n${table}`).digest('base64url');
  const tableValid = (table, token) => typeof table === 'string' && typeof token === 'string' && menu?.tables.includes(table) && sameSecret(tableToken(table), token);

  // Signed stateless waiter tokens (12h validity, bound to merchantId + apiKey + active staff list)
  const signWaiterToken = user => {
    const payload = Buffer.from(JSON.stringify({ u: user.userId, n: user.name, r: user.userType, exp: Date.now() + 12 * 3600 * 1000 }), 'utf8').toString('base64url');
    const sig = createHmac('sha256', apiKey).update(`waiter\n${merchantId}\n${payload}`).digest('base64url');
    return `${payload}.${sig}`;
  };
  const verifyWaiterToken = req => {
    const raw = String(req.headers['x-waiter-token'] ?? '').trim();
    if (!raw || raw.length > 1024) return null;
    const dot = raw.indexOf('.');
    if (dot <= 0 || dot >= raw.length - 1) return null;
    const payload = raw.slice(0, dot), sig = raw.slice(dot + 1);
    const expected = createHmac('sha256', apiKey).update(`waiter\n${merchantId}\n${payload}`).digest('base64url');
    if (!sameSecret(sig, expected)) return null;
    try {
      const data = JSON.parse(Buffer.from(payload, 'base64url').toString('utf8'));
      if (!data || typeof data.u !== 'string' || typeof data.exp !== 'number' || Date.now() > data.exp) return null;
      const activeUser = staff.find(s => s.userId.toLowerCase() === data.u.toLowerCase());
      if (!activeUser) return null;
      return { userId: activeUser.userId, name: activeUser.name, userType: activeUser.userType };
    } catch {
      return null;
    }
  };

  const limits = new Map();
  function clientIp(req) {
    const fromPublicTunnel = managedHosting && publicOrigin && isLoopback(req) && req.headers.host === new URL(publicOrigin).host;
    if (process.env.TRUST_PROXY === '1' || fromPublicTunnel) {
      const header = String(req.headers['x-forwarded-for'] ?? '');
      const candidate = fromPublicTunnel ? header.split(',')[0]?.trim() : header.split(',').at(-1)?.trim();
      if (candidate && isIP(candidate)) return candidate;
    }
    return req.socket.remoteAddress ?? 'unknown';
  }
  function limit(req, key, maximum, windowMs) {
    const bucket = `${clientIp(req)}:${key}`;
    const now = Date.now(), entry = limits.get(bucket);
    if (!entry && limits.size > 20000) throw fail(503, 'Ordering is temporarily busy.');
    if (!entry || now > entry.until) limits.set(bucket, { count: 1, until: now + windowMs });
    else if (++entry.count > maximum) throw fail(429, 'Too many requests. Please wait and try again.');
    if (limits.size > 10000) for (const [k, v] of limits) if (v.until < now) limits.delete(k);
    if (limits.size > 20000) throw fail(503, 'Ordering is temporarily busy.');
  }
  async function body(req, maximum = 64000) {
    if ((req.headers['content-type'] ?? '').split(';')[0].trim().toLowerCase() !== 'application/json') throw fail(415, 'JSON request required.');
    const chunks = []; let size = 0;
    for await (const chunk of req) { size += chunk.length; if (size > maximum) throw fail(413, 'Request is too large.'); chunks.push(chunk); }
    try { const value = JSON.parse(Buffer.concat(chunks).toString('utf8')); if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error(); return value; } catch { throw fail(400, 'Invalid request.'); }
  }
  async function rawBody(req, maximum = 512000) {
    const chunks = []; let size = 0;
    for await (const chunk of req) { size += chunk.length; if (size > maximum) throw fail(413, 'Image is too large.'); chunks.push(chunk); }
    return Buffer.concat(chunks);
  }
  function respond(res, status, value, contentType = 'application/json; charset=utf-8', cacheControl = 'no-store') {
    res.writeHead(status, {
      'Content-Type': contentType,
      'Cache-Control': cacheControl,
      'X-Content-Type-Options': 'nosniff',
      'Referrer-Policy': 'no-referrer',
      'X-Frame-Options': 'DENY',
      'Content-Security-Policy': "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'"
    });
    res.end(contentType.startsWith('application/json') ? JSON.stringify(value) : value);
  }

  function sanitizeTableStatuses(rawList, fallbackTables = []) {
    if (!Array.isArray(rawList) || rawList.length === 0) {
      return fallbackTables.map(t => ({ tableNo: t, floor: 'Main', status: 'available', openTotalCents: 0, openKots: 0, elapsedMinutes: 0, operator: '' }));
    }
    if (rawList.length > 1000) throw fail(400, 'Too many tables.');
    const allowedStatus = new Set(['available', 'occupied', 'billing', 'reserved']);
    return rawList.map(entry => {
      if (!entry || typeof entry !== 'object' || Array.isArray(entry)) throw fail(400, 'Invalid table status.');
      const st = String(entry.status ?? 'available');
      return {
        tableNo: text(entry.tableNo, 30, true),
        floor: text(entry.floor ?? 'Main', 50) || 'Main',
        status: allowedStatus.has(st) ? st : 'available',
        openTotalCents: integer(entry.openTotalCents ?? 0, 0, 1000000000),
        openKots: integer(entry.openKots ?? 0, 0, 1000),
        elapsedMinutes: integer(entry.elapsedMinutes ?? 0, 0, 1000000),
        operator: text(entry.operator ?? '', 100)
      };
    });
  }

  function sanitizeStaff(rawStaff) {
    if (!Array.isArray(rawStaff)) return [];
    if (rawStaff.length > 500) throw fail(400, 'Too many staff accounts.');
    const seen = new Set();
    const result = [];
    for (const entry of rawStaff) {
      if (!entry || typeof entry !== 'object' || Array.isArray(entry)) throw fail(400, 'Invalid staff record.');
      const userId = text(entry.userId, 100, true);
      const key = userId.toLowerCase();
      if (seen.has(key)) continue;
      seen.add(key);
      const pinHash = text(entry.pinHash, 100, true);
      if (!pinHash.startsWith('P1$')) throw fail(400, 'Invalid staff credential hash.');
      result.push({
        userId,
        name: text(entry.name || userId, 150, true),
        userType: text(entry.userType || 'Waiter', 30, true),
        pinHash
      });
    }
    return result;
  }

  const server = http.createServer(async (req, res) => {
    try {
      const url = new URL(req.url, 'http://localhost');
      const isPos = url.pathname.startsWith('/api/pos/');
      // Managed POS operations are loopback-only and never forwarded from ngrok/LAN.
      if (isPos && managedHosting && (!isLoopback(req) || ![`127.0.0.1:${server.address().port}`, `localhost:${server.address().port}`].includes(req.headers.host) || req.headers['x-forwarded-for'] || req.headers['forwarded'] || req.headers['x-forwarded-host'])) throw fail(403, 'POS management is available only on the restaurant computer.');
      if (isPos && !sameSecret(req.headers.authorization ?? '', `Bearer ${apiKey}`)) { limit(req, 'auth', 20, 60000); throw fail(401, 'POS connection not authorized.'); }
      if (req.headers.origin && req.headers.origin !== publicOrigin && !localOrigins.includes(req.headers.origin)) {
        const loopbackOrigin = !publicOrigin && isLoopback(req) && (req.headers.origin === `http://127.0.0.1:${server.address().port}` || req.headers.origin === `http://localhost:${server.address().port}`);
        if (!loopbackOrigin) throw fail(403, 'This request did not originate from the ordering website.');
      }
      if (managedHosting && !localOrigins.some(value => new URL(value).host === req.headers.host) && req.headers.host !== `localhost:${server.address().port}` && (!publicOrigin || new URL(publicOrigin).host !== req.headers.host)) throw fail(403, 'Unknown ordering address.');
      if (isPos) limit(req, 'pos', 600, 60000); else limit(req, 'public', 1200, 60000);

      // Managed hosting endpoints
      if (managedHosting && isPos && req.method === 'GET' && url.pathname === '/api/pos/hosting') return respond(res, 200, { publicOrigin, localOrigins, instanceId: process.env.RPOS_HOST_INSTANCE ?? '' });
      if (managedHosting && isPos && req.method === 'POST' && url.pathname === '/api/pos/shutdown') {
        await body(req); respond(res, 200, { stopped: true });
        setImmediate(() => { server.closeAllConnections(); server.close(() => db.close()); }); return;
      }
      if (managedHosting && isPos && req.method === 'PUT' && url.pathname === '/api/pos/hosting') {
        const supplied = await body(req);
        if (supplied.publicOrigin !== undefined) {
          const value = supplied.publicOrigin;
          if (typeof value !== 'string' || (value !== '' && (!/^https:\/\/[^/]+$/.test(value) || new URL(value).origin !== value || !/\.(ngrok-free\.app|ngrok-free\.dev|ngrok\.app|ngrok\.dev|ngrok\.io)$/.test(new URL(value).hostname)))) throw fail(400, 'Invalid ngrok public address.');
          publicOrigin = value;
        }
        if (supplied.localOrigins !== undefined) {
          if (!Array.isArray(supplied.localOrigins) || supplied.localOrigins.length === 0 || supplied.localOrigins.length > 30 || supplied.localOrigins.some(v => !validLocalOrigin(v))) throw fail(400, 'Invalid local ordering addresses.');
          localOrigins = [...new Set(supplied.localOrigins)];
        }
        return respond(res, 200, { publicOrigin, localOrigins });
      }

      // Public health & images
      if (req.method === 'GET' && url.pathname === '/api/health') return respond(res, 200, { orderingAvailable: online(), configured: !!menu });
      if (req.method === 'GET' && /^\/api\/images\/[a-f0-9]{64}$/.test(url.pathname)) {
        const imgHash = url.pathname.split('/').pop();
        const row = db.prepare('SELECT mime,data FROM images WHERE hash=?').get(imgHash);
        if (!row) throw fail(404, 'Image not found.');
        return respond(res, 200, Buffer.from(row.data), row.mime, 'public, max-age=86400, immutable');
      }

      // Waiter login / session / live table status
      if (req.method === 'POST' && url.pathname === '/api/waiter/login') {
        limit(req, 'waiter-login', 10, 60000);
        const supplied = await body(req);
        const userId = text(supplied.userId ?? '', 100, true);
        const password = text(supplied.password ?? '', 50, true);
        const user = staff.find(s => s.userId.toLowerCase() === userId.toLowerCase());
        if (!user || !verifyPinHash(password, user.pinHash)) throw fail(401, 'Invalid waiter ID or password.');
        const token = signWaiterToken(user);
        return respond(res, 200, { token, waiter: { userId: user.userId, name: user.name, userType: user.userType } });
      }
      if (req.method === 'GET' && url.pathname === '/api/waiter/me') {
        const session = verifyWaiterToken(req);
        if (!session) throw fail(401, 'Please sign in as a waiter.');
        return respond(res, 200, { waiter: session });
      }
      if (req.method === 'GET' && url.pathname === '/api/waiter/tables') {
        const session = verifyWaiterToken(req);
        if (!session) throw fail(401, 'Please sign in as a waiter.');
        const tables = tableStatuses.length ? tableStatuses : (menu?.tables ?? []).map(t => ({ tableNo: t, floor: 'Main', status: 'available', openTotalCents: 0, openKots: 0, elapsedMinutes: 0, operator: '' }));
        return respond(res, 200, { orderingAvailable: online(), waiter: session, tables });
      }

      // Menu endpoint (supports both customer QR & authenticated waiter)
      if (req.method === 'GET' && url.pathname === '/api/menu') {
        if (!menu) return respond(res, 503, { error: 'The restaurant is preparing its online menu. Please check back shortly.' });
        const waiterSession = verifyWaiterToken(req);
        const requestedTable = url.searchParams.get('table') ?? '';
        const verified = waiterSession
          ? (requestedTable !== '' && menu.tables.includes(requestedTable))
          : tableValid(requestedTable, url.searchParams.get('token'));
        const { tables, ...publicMenu } = menu;
        return respond(res, 200, {
          ...publicMenu,
          merchantId,
          orderingAvailable: online(),
          hasWaiterLogin: staff.length > 0,
          waiter: waiterSession,
          dineInTable: verified ? requestedTable : '',
          modes: menu.modes.filter(mode => mode !== 'dinein' || verified)
        });
      }

      // Quote & Order submission
      if (req.method === 'POST' && (url.pathname === '/api/quote' || url.pathname === '/api/orders')) {
        limit(req, 'checkout', 60, 60000);
        const request = await body(req);
        const waiterSession = verifyWaiterToken(req);
        let input, key, fingerprint;
        if (url.pathname === '/api/orders') {
          input = checkoutInput(request, waiterSession);
          key = text(req.headers['idempotency-key'] ?? '', 80, true);
          if (!/^[a-zA-Z0-9-]{16,80}$/.test(key)) throw fail(400, 'Invalid order reference. Refresh and try again.');
          fingerprint = hash(JSON.stringify(input));
          const existing = db.prepare('SELECT tracking,body_hash FROM orders WHERE idempotency=?').get(key);
          if (existing) {
            if (existing.body_hash !== fingerprint) throw fail(409, 'This order reference was already used for different items. Please refresh.');
            return respond(res, 200, { tracking: existing.tracking });
          }
        }
        if (!menu || !online()) throw fail(503, 'The restaurant is currently offline. Please order again when it reconnects.');
        if (request.menuVersion !== menu.version) throw fail(409, 'The menu changed. Refresh it before placing your order.');
        if (request.mode === 'dinein') {
          if (waiterSession) {
            if (!menu.tables.includes(request.table)) throw fail(400, 'The selected table is not available.');
          } else if (!tableValid(request.table, request.tableToken)) {
            throw fail(400, 'Please scan the table QR code to order for dine in.');
          }
        }
        const quote = quoteOrder(menu, request);
        if (url.pathname === '/api/quote') return respond(res, 200, quote);
        const orderData = {
          mode: input.mode,
          customer: input.customer,
          notes: input.notes,
          table: input.table,
          waiter: input.waiter,
          restaurant: { name: menu.name, address: menu.address, logoHash: menu.logoHash ?? '' },
          quote,
          menuVersion: menu.version
        };
        limit(req, 'new-order', 60, 300000);
        const id = randomUUID(), tracking = randomBytes(32).toString('base64url'), created = new Date().toISOString();
        const payload = { id, merchantId, created, ...orderData };
        db.prepare('INSERT INTO orders(id,tracking,idempotency,body_hash,created,payload) VALUES(?,?,?,?,?,?)').run(id, tracking, key, fingerprint, created, JSON.stringify(payload));
        return respond(res, 201, { tracking });
      }

      // E-Receipt & live order tracking (omits customer contact details for privacy)
      if (req.method === 'GET' && /^\/api\/orders\/[a-zA-Z0-9_-]{43}$/.test(url.pathname)) {
        const order = db.prepare('SELECT sequence,status,payload,created,reason FROM orders WHERE tracking=?').get(url.pathname.split('/').pop());
        if (!order) throw fail(404, 'Order not found.');
        const payload = JSON.parse(order.payload);
        return respond(res, 200, {
          reference: `ON-${order.sequence}`,
          status: order.status,
          reason: order.reason,
          created: order.created,
          mode: payload.mode,
          table: payload.table,
          waiterName: payload.waiter?.name ?? '',
          notes: payload.notes ?? '',
          restaurant: payload.restaurant ?? { name: menu?.name ?? 'Restaurant', address: menu?.address ?? '' },
          quote: payload.quote
        });
      }

      // POS: Publish menu (items, modifiers, quickNotes, staff hashes, tableStatuses)
      if (req.method === 'PUT' && url.pathname === '/api/pos/menu') {
        const supplied = await body(req, 8000000);
        if (!Array.isArray(supplied.items) || supplied.items.length > 10000 || !Array.isArray(supplied.tables) || supplied.tables.length > 1000) throw fail(400, 'Invalid menu.');
        const ids = new Set();
        const items = supplied.items.map(item => {
          if (!item || typeof item !== 'object' || Array.isArray(item)) throw fail(400, 'Invalid menu item.');
          const id = text(item.id, 64, true); if (ids.has(id)) throw fail(400, 'Duplicate menu identifier.'); ids.add(id);
          const prices = {};
          for (const mode of ['dinein', 'takeaway', 'delivery']) if (item.prices?.[mode] != null) prices[mode] = integer(item.prices[mode], 0, 100000000);
          const imageHash = item.imageHash ? text(item.imageHash, 64, false) : '';
          if (imageHash && !/^[a-f0-9]{64}$/.test(imageHash)) throw fail(400, 'Invalid image hash.');
          const modIds = new Set();
          const modifiers = Array.isArray(item.modifiers) ? item.modifiers.slice(0, 50).map(m => {
            if (!m || typeof m !== 'object' || Array.isArray(m)) throw fail(400, 'Invalid modifier.');
            const mId = text(m.id, 64, true); if (modIds.has(mId)) throw fail(400, 'Duplicate modifier identifier.'); modIds.add(mId);
            return { id: mId, name: text(m.name, 250, true), rateCents: integer(m.rateCents, 0, 100000000) };
          }) : [];
          return {
            id,
            name: text(item.name, 250, true),
            category: text(item.category ?? '', 250),
            prices,
            sstBps: integer(item.sstBps, 0, 10000),
            serviceBps: integer(item.serviceBps, 0, 10000),
            available: item.available !== false,
            imageHash,
            modifiers
          };
        });
        if (!Array.isArray(supplied.modes) || supplied.modes.length < 1 || supplied.modes.some(mode => !['dinein', 'takeaway', 'delivery'].includes(mode))) throw fail(400, 'Invalid order modes.');
        const quickNotes = Array.isArray(supplied.quickNotes) ? [...new Set(supplied.quickNotes.slice(0, 50).map(n => text(n, 100, true)))] : [];
        const tables = [...new Set(supplied.tables.map(table => text(table, 30, true)))];
        const logoHash = supplied.logoHash ? text(supplied.logoHash, 64, false) : '';
        if (logoHash && !/^[a-f0-9]{64}$/.test(logoHash)) throw fail(400, 'Invalid logo hash.');
        const next = {
          name: text(supplied.name, 150, true),
          address: text(supplied.address ?? '', 500),
          logoHash,
          version: text(supplied.version, 80, true),
          taxType: supplied.taxType === 'Inclusive' ? 'Inclusive' : 'Exclusive',
          parcelCents: integer(supplied.parcelCents, 0, 1000000),
          deliveryCents: integer(supplied.deliveryCents, 0, 1000000),
          modes: [...new Set(supplied.modes)],
          tables,
          quickNotes,
          items
        };
        setSetting('menu', JSON.stringify(next)); menu = next;
        if (supplied.staff !== undefined) {
          staff = sanitizeStaff(supplied.staff);
          setSetting('staff', JSON.stringify(staff));
        }
        if (supplied.tableStatuses !== undefined) {
          tableStatuses = sanitizeTableStatuses(supplied.tableStatuses, tables);
          setSetting('tableStatuses', JSON.stringify(tableStatuses));
        }
        heartbeat = Date.now();
        return respond(res, 200, { merchantId, itemCount: items.length });
      }

      // POS: Image sync (check missing hashes & upload JPEG/PNG thumbnails)
      if (req.method === 'POST' && url.pathname === '/api/pos/images/missing') {
        const supplied = await body(req, 512000);
        if (!Array.isArray(supplied.hashes) || supplied.hashes.length > 5000) throw fail(400, 'Invalid image list.');
        const stmt = db.prepare('SELECT 1 FROM images WHERE hash=?');
        const missing = [];
        for (const h of supplied.hashes) {
          if (typeof h !== 'string' || !/^[a-f0-9]{64}$/.test(h)) throw fail(400, 'Invalid image hash.');
          if (!stmt.get(h)) missing.push(h);
        }
        return respond(res, 200, { missing });
      }
      if (req.method === 'PUT' && /^\/api\/pos\/images\/[a-f0-9]{64}$/.test(url.pathname)) {
        const imgHash = url.pathname.split('/').pop();
        const mime = (req.headers['content-type'] ?? '').split(';')[0].trim().toLowerCase();
        if (!['image/jpeg', 'image/png', 'image/webp'].includes(mime)) throw fail(415, 'JPEG, PNG or WebP image required.');
        const data = await rawBody(req, 512000);
        if (data.length < 16) throw fail(400, 'Invalid image data.');
        const actual = createHash('sha256').update(data).digest('hex');
        if (actual !== imgHash) throw fail(400, 'Image digest mismatch.');
        db.prepare('INSERT OR REPLACE INTO images(hash,mime,data) VALUES(?,?,?)').run(imgHash, mime, data);
        return respond(res, 200, { stored: imgHash });
      }

      // POS: QR links
      if (req.method === 'GET' && url.pathname === '/api/pos/qr-links') {
        if (!menu) throw fail(409, 'Publish the menu first.');
        let origin = '';
        if (url.searchParams.get('scope') === 'local' && managedHosting) {
          const requestedOrigin = url.searchParams.get('origin') ?? '';
          if (requestedOrigin) {
            if (!localOrigins.includes(requestedOrigin)) throw fail(400, 'Selected local ordering address is not active.');
            origin = requestedOrigin;
          } else {
            origin = localOrigins.find(value => !['localhost', '127.0.0.1'].includes(new URL(value).hostname)) ?? localOrigins[0] ?? '';
          }
        } else {
          origin = publicOrigin || (isLoopback(req) ? `http://127.0.0.1:${server.address().port}` : '');
        }
        if (!origin) throw fail(409, 'Configure the public HTTPS website address on the server before generating QR links.');
        const links = [{ table: '', url: `${origin}/` }, ...menu.tables.map(table => ({ table, url: `${origin}/?table=${encodeURIComponent(table)}&token=${tableToken(table)}` }))];
        return respond(res, 200, { links });
      }

      // POS: Poll new orders + update live table statuses & staff
      if (req.method === 'POST' && url.pathname === '/api/pos/poll') {
        const supplied = await body(req, 2000000);
        if (supplied.tableStatuses !== undefined) {
          tableStatuses = sanitizeTableStatuses(supplied.tableStatuses, menu?.tables ?? []);
          setSetting('tableStatuses', JSON.stringify(tableStatuses));
        }
        if (supplied.staff !== undefined) {
          staff = sanitizeStaff(supplied.staff);
          setSetting('staff', JSON.stringify(staff));
        }
        heartbeat = Date.now();
        const pending = db.prepare('SELECT sequence,payload FROM orders WHERE acked=0 ORDER BY sequence LIMIT 25').all();
        return respond(res, 200, { merchantId, orders: pending.map(row => ({ ...JSON.parse(row.payload), reference: `ON-${row.sequence}` })) });
      }

      if (req.method === 'POST' && url.pathname === '/api/pos/ack') {
        const request = await body(req);
        if (!Array.isArray(request.ids) || request.ids.length > 100) throw fail(400, 'Invalid acknowledgement.');
        const statement = db.prepare('UPDATE orders SET acked=1 WHERE id=?');
        db.exec('BEGIN IMMEDIATE');
        try { for (const id of request.ids) statement.run(text(id, 36, true)); db.exec('COMMIT'); } catch (error) { db.exec('ROLLBACK'); throw error; }
        return respond(res, 200, { received: request.ids.length });
      }

      if (req.method === 'POST' && /^\/api\/pos\/orders\/[a-f0-9-]{36}\/status$/.test(url.pathname)) {
        const request = await body(req), id = url.pathname.split('/')[4];
        const order = db.prepare('SELECT status FROM orders WHERE id=?').get(id);
        if (!order) throw fail(404, 'Order not found.');
        const allowed = { Pending: ['Accepted', 'Rejected', 'Cancelled'], Accepted: ['Preparing', 'Ready', 'Completed', 'Cancelled'], Preparing: ['Ready', 'Completed', 'Cancelled'], Ready: ['Completed', 'Cancelled'], Rejected: [], Completed: ['Cancelled'], Cancelled: [] };
        if (request.status !== order.status && !allowed[order.status].includes(request.status)) throw fail(409, 'Order status changed. Refresh before trying again.');
        db.prepare('UPDATE orders SET status=?,reason=? WHERE id=?').run(request.status, text(request.reason ?? '', 250), id);
        return respond(res, 200, { status: request.status });
      }

      const staticAssets = {
        '/': ['index.html', 'text/html; charset=utf-8', 'no-store'],
        '/app.js': ['app.js', 'text/javascript; charset=utf-8', 'no-store'],
        '/style.css': ['style.css', 'text/css; charset=utf-8', 'no-store'],
        '/bg-pattern.svg': ['bg-pattern.svg', 'image/svg+xml; charset=utf-8', 'public, max-age=86400'],
        '/default-logo.svg': ['default-logo.svg', 'image/svg+xml; charset=utf-8', 'public, max-age=86400'],
        '/hero-art.jpg': ['hero-art.jpg', 'image/jpeg', 'public, max-age=86400']
      };
      if (req.method === 'GET' && Object.hasOwn(staticAssets, url.pathname)) {
        const [name, mime, cache] = staticAssets[url.pathname];
        const filePath = join(root, 'public', name);
        if (!existsSync(filePath)) throw fail(404, 'Not found.');
        return respond(res, 200, readFileSync(filePath), mime, cache);
      }
      throw fail(404, 'Not found.');
    } catch (error) {
      if (!res.headersSent) respond(res, error.status ?? 500, { error: error.status ? error.message : 'The service could not complete this request. Please try again.' });
      else res.destroy();
    }
  });
  server.requestTimeout = 30000; server.headersTimeout = 15000; server.keepAliveTimeout = 5000; server.maxHeadersCount = 50;
  return { server, close: () => { server.closeAllConnections(); server.close(); db.close(); }, dataDirectory };
}
if (process.argv[1] && pathToFileURL(resolve(process.argv[1])).href === import.meta.url) {
  const service = createOrderingService();
  service.server.listen(Number(process.env.PORT ?? 8080), process.env.HOST ?? '127.0.0.1', () => console.log('Restaurant ordering service started. Keep the data directory and POS connection key private.'));
  process.on('SIGTERM', () => service.close()); process.on('SIGINT', () => service.close());
}
