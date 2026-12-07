const $ = id => document.getElementById(id);
const money = cents => `RM ${(cents / 100).toFixed(2)}`;
// HTTP on restaurant Wi-Fi is not a secure browser context. getRandomValues is
// available there even when randomUUID is not; never use Math.random for keys.
const newOrderKey = () => {
  if (typeof crypto.randomUUID === 'function') return crypto.randomUUID();
  const bytes = crypto.getRandomValues(new Uint8Array(16)); bytes[6] = (bytes[6] & 15) | 64; bytes[8] = (bytes[8] & 63) | 128;
  const value = [...bytes].map(byte => byte.toString(16).padStart(2, '0')).join('');
  return `${value.slice(0,8)}-${value.slice(8,12)}-${value.slice(12,16)}-${value.slice(16,20)}-${value.slice(20)}`;
};
const params = new URLSearchParams(location.search), table = params.get('table') ?? '', tableToken = params.get('token') ?? '';
let menu, mode, category = '', cart = new Map(), quote, key = newOrderKey(), submitting = false, cartRevision = 0;
function element(tag, cls, value) { const node = document.createElement(tag); if (cls) node.className = cls; if (value != null) node.textContent = value; return node; }
async function api(path, options = {}) { const response = await fetch(path, { ...options, headers: { 'ngrok-skip-browser-warning': 'true', ...options.headers } }); const data = await response.json(); if (!response.ok) throw new Error(data.error ?? 'Please try again.'); return data; }
function request() { return { menuVersion: menu.version, mode, table, tableToken, items: [...cart].map(([id, quantity]) => ({ id, quantity })) }; }
function toast(message) { $('toast').textContent = message; $('toast').hidden = false; setTimeout(() => $('toast').hidden = true, 1700); }
function renderMenu() {
  $('brand').textContent = $('footer-brand').textContent = menu.name; document.title = `${menu.name} — Order online`;
  $('restaurant-address').textContent = menu.address || 'Browse the menu and order your favourites.';
  $('connection').textContent = menu.orderingAvailable ? '● Kitchen connected · Orders welcome' : 'Kitchen offline · Browse the menu for now';
  $('connection').classList.toggle('offline', !menu.orderingAvailable);
  $('mode-buttons').replaceChildren();
  for (const value of menu.modes) { const b = element('button', value === mode ? 'active' : '', value === 'dinein' ? `Table ${menu.dineInTable}` : value === 'takeaway' ? 'Pick up' : 'Delivery'); b.onclick = () => { mode = value; quote = null; renderMenu(); }; $('mode-buttons').append(b); }
  const categories = [...new Set(menu.items.filter(item => item.available !== false && item.prices[mode] != null).map(item => item.category || 'Other'))].sort();
  $('categories').replaceChildren();
  for (const value of ['', ...categories]) { const b = element('button', category === value ? 'active' : '', value || 'All dishes'); b.onclick = () => { category = value; renderMenu(); }; $('categories').append(b); }
  const search = $('search').value.trim().toLocaleLowerCase();
  const items = menu.items.filter(item => item.available !== false && item.prices[mode] != null && (!category || (item.category || 'Other') === category) && item.name.toLocaleLowerCase().includes(search));
  $('category-heading').textContent = category || 'Something for everyone'; $('item-count').textContent = `${items.length} dishes`; $('items').replaceChildren();
  for (const item of items) {
    const card = element('article', 'menu-item'); card.append(element('span', 'item-category', item.category || 'From the kitchen'), element('h3', '', item.name));
    const bottom = element('div', 'item-bottom'), add = element('button', 'add', '+'); add.setAttribute('aria-label', `Add ${item.name}`);
    add.onclick = () => { const quantity = cart.get(item.id) ?? 0; if (quantity >= 99) return; cart.set(item.id, quantity + 1); key = newOrderKey(); updateCount(); toast(`${item.name} added`); };
    bottom.append(element('span', 'price', money(item.prices[mode])), add); card.append(bottom); $('items').append(card);
  }
  if (!items.length) $('items').append(element('div', 'empty', 'No dishes found. Try another category or search.'));
}
function updateCount() { $('cart-count').textContent = [...cart.values()].reduce((a, b) => a + b, 0); }
async function renderCart() {
  const revision = ++cartRevision;
  $('cart-lines').replaceChildren(); $('checkout-error').hidden = true;
  for (const [id, quantity] of cart) {
    const item = menu.items.find(item => item.id === id); if (!item) { cart.delete(id); continue; }
    const row = element('div', 'cart-line'), desc = element('div'), controls = element('div', 'quantity'); desc.append(element('strong', '', item.name), element('br'), element('small', '', money(item.prices[mode])));
    for (const change of [-1, 1]) { const button = element('button', '', change === -1 ? '−' : '+'); button.type = 'button'; button.setAttribute('aria-label', `${change === -1 ? 'Remove' : 'Add'} one ${item.name}`); button.onclick = () => { const next = quantity + change; if (next > 99) return; next ? cart.set(id, next) : cart.delete(id); key = newOrderKey(); updateCount(); renderCart(); }; controls.append(button); if (change === -1) controls.append(element('span', '', quantity)); }
    row.append(desc, controls); $('cart-lines').append(row);
  }
  $('empty-cart').hidden = cart.size > 0; $('checkout-fields').hidden = cart.size === 0; $('address-label').hidden = mode !== 'delivery'; $('customer-address').required = mode === 'delivery'; $('customer-phone').required = mode !== 'dinein';
  $('table-note').textContent = mode === 'dinein' ? `Ordering for table ${menu.dineInTable}.` : mode === 'takeaway' ? 'Collect your order at the restaurant.' : 'The restaurant will confirm delivery details.';
  if (!cart.size) return;
  $('submit-order').disabled = true; $('totals').textContent = 'Checking your total…';
  try { const value = await api('/api/quote', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(request()) }); if (revision !== cartRevision) return; quote = value; renderTotals(); $('submit-order').disabled = submitting; }
  catch (error) { if (revision !== cartRevision) return; quote = null; $('totals').textContent = ''; $('checkout-error').textContent = error.message; $('checkout-error').hidden = false; }
}
function renderTotals() {
  $('totals').replaceChildren();
  const rows = [['Subtotal', quote.subtotalCents], [quote.taxType === 'Inclusive' ? 'SST (included)' : 'SST', quote.sstCents], [quote.taxType === 'Inclusive' ? 'Service charge (included)' : 'Service charge', quote.serviceCents]];
  if (quote.chargeCents) rows.push([mode === 'delivery' ? 'Delivery' : 'Parcel charge', quote.chargeCents]);
  if (quote.roundingCents) rows.push(['Rounding', quote.roundingCents]); rows.push(['Total', quote.grandTotalCents]);
  for (const [label, value] of rows) { const row = element('div', label === 'Total' ? 'total-row grand' : 'total-row'); row.append(element('span', '', label), element('span', '', money(value))); $('totals').append(row); }
}
$('search').oninput = () => menu && renderMenu();
$('cart-link').onclick = () => { if (!menu) return; $('checkout').showModal(); renderCart(); };
$('close-cart').onclick = () => $('checkout').close();
$('order-form').onsubmit = async event => {
  event.preventDefault(); if (submitting || !quote || !cart.size) return;
  submitting = true; $('submit-order').disabled = true; $('submit-order').textContent = 'Sending your order…'; $('checkout-error').hidden = true;
  try {
    const result = await api('/api/orders', { method: 'POST', headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key }, body: JSON.stringify({ ...request(), customer: { name: $('customer-name').value, phone: $('customer-phone').value, address: $('customer-address').value }, notes: $('notes').value }) });
    location.href = `/?order=${encodeURIComponent(result.tracking)}`;
  } catch (error) { $('checkout-error').textContent = error.message; $('checkout-error').hidden = false; submitting = false; $('submit-order').disabled = false; $('submit-order').textContent = 'Place order'; }
};
async function tracking(token) {
  $('menu-page').hidden = true; $('tracking-page').hidden = false; $('cart-link').hidden = true;
  try {
    const order = await api(`/api/orders/${encodeURIComponent(token)}`);
    $('order-reference').textContent = order.reference; $('order-status').textContent = order.status === 'Pending' ? 'Waiting for the restaurant' : order.status;
    $('order-status').classList.toggle('offline', order.status === 'Rejected');
    const messages = { Pending: 'Your order was sent. The restaurant will confirm it shortly.', Accepted: 'The restaurant accepted your order. Follow their payment and collection instructions.', Preparing: 'The kitchen is preparing your food.', Ready: 'Your order is ready.', Completed: 'Thank you for ordering. Enjoy your meal!', Rejected: order.reason || 'The restaurant could not accept this order. Please contact them for help.', Cancelled: order.reason || 'The order was cancelled. Contact the restaurant about payment arrangements.' };
    $('order-message').textContent = messages[order.status]; $('tracking-lines').replaceChildren();
    for (const line of order.quote.lines) { const row = element('div', 'total-row'); row.append(element('span', '', `${line.quantity} × ${line.name}`), element('span', '', money(line.totalCents))); $('tracking-lines').append(row); }
    $('tracking-total').textContent = `Total ${money(order.quote.grandTotalCents)}`;
    if (!['Rejected', 'Completed', 'Cancelled'].includes(order.status)) setTimeout(() => tracking(token), 10000);
  } catch (error) { $('order-message').textContent = error.message; setTimeout(() => tracking(token), 15000); }
}
if (params.has('order')) tracking(params.get('order'));
else {
  try { menu = await api(`/api/menu?table=${encodeURIComponent(table)}&token=${encodeURIComponent(tableToken)}`); mode = menu.modes.includes('dinein') ? 'dinein' : (menu.modes[0] ?? 'dinein'); renderMenu(); }
  catch (error) { $('connection').textContent = 'Online menu unavailable'; $('connection').classList.add('offline'); $('menu-error').hidden = false; $('menu-error').textContent = error.message; }
}
