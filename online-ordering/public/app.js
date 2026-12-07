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
const params = new URLSearchParams(location.search);
let qrTable = params.get('table') ?? '', qrToken = params.get('token') ?? '';
let waiterToken = sessionStorage.getItem('rpos_waiter_token') ?? '';
let waiterInfo = null;
let selectedTable = qrTable;
let guestEntered = sessionStorage.getItem('rpos_guest_entered') === '1';
let savedGuestName = sessionStorage.getItem('rpos_guest_name') ?? '';

let menu = null, mode = '', category = '', cart = new Map(), quote = null;
let key = newOrderKey(), submitting = false, cartRevision = 0;
let toastTimer = null, tablesTimer = null, menuTimer = null;
let tablesData = [], activeFloor = 'All';
let modalItem = null, modalQty = 1, modalMods = new Map();

function element(tag, cls, value) {
  const node = document.createElement(tag);
  if (cls) node.className = cls;
  if (value != null) node.textContent = value;
  return node;
}

async function api(path, options = {}) {
  const headers = { 'ngrok-skip-browser-warning': 'true', ...options.headers };
  if (waiterToken) headers['X-Waiter-Token'] = waiterToken;
  const response = await fetch(path, { ...options, headers });
  const contentType = response.headers.get('content-type') ?? '';
  let data = null;
  if (contentType.includes('application/json')) {
    try { data = await response.json(); } catch { data = null; }
  }
  if (!response.ok) {
    if (response.status === 401 && path.startsWith('/api/waiter/')) {
      clearWaiterSession();
    }
    const err = new Error(data?.error ?? `The ordering service returned an error (${response.status}). Please try again.`);
    err.status = response.status;
    throw err;
  }
  if (data === null) throw new Error('Unexpected response from the ordering service. Please refresh.');
  return data;
}

function clearWaiterSession() {
  waiterToken = '';
  waiterInfo = null;
  sessionStorage.removeItem('rpos_waiter_token');
}

function applyBrandLogo(logoHash) {
  const src = logoHash ? `/api/images/${logoHash}` : '/default-logo.svg';
  for (const id of ['topbar-logo', 'login-logo', 'tables-logo', 'hero-logo', 'receipt-logo']) {
    const el = $(id);
    if (el && el.getAttribute('src') !== src) el.src = src;
  }
}

function toast(message) {
  $('toast').textContent = message;
  $('toast').hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { $('toast').hidden = true; }, 1900);
}

function showView(viewId) {
  clearInterval(tablesTimer); tablesTimer = null;
  clearInterval(menuTimer); menuTimer = null;
  for (const id of ['login-page', 'tables-page', 'menu-page', 'tracking-page']) {
    $(id).hidden = id !== viewId;
  }
  const onMenu = viewId === 'menu-page';
  $('cart-link').hidden = !onMenu;
  $('role-badge').hidden = !waiterInfo;
  if (waiterInfo) $('role-badge').textContent = `${waiterInfo.name} (${waiterInfo.userType})`;
  $('switch-table-btn').hidden = !(waiterInfo && viewId !== 'tables-page');
  $('logout-btn').hidden = !waiterInfo;
  $('switch-login-btn').hidden = !(!waiterInfo && onMenu);
  updateCount();
}

function cartKey(dishId, modifiers, note) {
  const sortedMods = [...modifiers].sort((a, b) => a.id.localeCompare(b.id));
  return JSON.stringify([dishId, sortedMods, note.trim()]);
}

function cartPayloadItems() {
  return [...cart.values()].map(entry => ({
    id: entry.id,
    quantity: entry.quantity,
    modifiers: entry.modifiers.map(m => ({ id: m.id, quantity: m.quantity })),
    note: entry.note
  }));
}

function requestBody() {
  return {
    menuVersion: menu.version,
    mode,
    table: mode === 'dinein' ? (waiterInfo ? selectedTable : qrTable) : '',
    tableToken: mode === 'dinein' && !waiterInfo ? qrToken : '',
    items: cartPayloadItems()
  };
}

function itemUnitCents(item, modifiers) {
  const base = item?.prices?.[mode] ?? 0;
  const modMap = new Map((item?.modifiers ?? []).map(m => [m.id, m.rateCents]));
  let extra = 0;
  for (const m of modifiers) extra += (modMap.get(m.id) ?? 0) * m.quantity;
  return base + extra;
}

function updateCount() {
  let count = 0, approxCents = 0;
  for (const entry of cart.values()) {
    count += entry.quantity;
    const item = menu?.items?.find(i => i.id === entry.id);
    if (item && item.prices[mode] != null) approxCents += itemUnitCents(item, entry.modifiers) * entry.quantity;
  }
  $('cart-count').textContent = count;
  const onMenu = !$('menu-page').hidden;
  $('floating-basket').hidden = !(onMenu && count > 0);
  $('floating-basket-count').textContent = `${count} ${count === 1 ? 'item' : 'items'}`;
  $('floating-basket-total').textContent = money(approxCents);
}

// ---------- 1. LOGIN SCREEN ----------
function setupLoginScreen() {
  applyBrandLogo(menu?.logoHash ?? '');
  $('login-brand').textContent = menu?.name ?? 'Our kitchen';
  $('login-address').textContent = menu?.address || 'Freshly prepared food ordered directly to your table or for pick up.';
  $('login-connection').textContent = menu?.orderingAvailable ? '● Kitchen connected · Orders welcome' : 'Kitchen offline · Browse only';
  $('login-connection').classList.toggle('offline', !menu?.orderingAvailable);
  $('brand').textContent = menu?.name ?? 'Our kitchen';
  document.title = `${menu?.name ?? 'Restaurant'} — Order Online`;
  $('guest-name').value = savedGuestName;
  if (qrTable && menu?.dineInTable) {
    $('customer-welcome-note').textContent = `You scanned Table ${menu.dineInTable}. Tap below to browse and order for your table.`;
    $('enter-customer').textContent = `Order for Table ${menu.dineInTable}`;
  } else {
    $('customer-welcome-note').textContent = 'Order directly from your phone — no account required.';
    $('enter-customer').textContent = 'Continue as Customer';
  }
  showView('login-page');
}

$('tab-customer').onclick = () => {
  $('tab-customer').classList.add('active'); $('tab-waiter').classList.remove('active');
  $('tab-customer').setAttribute('aria-selected', 'true'); $('tab-waiter').setAttribute('aria-selected', 'false');
  $('panel-customer').hidden = false; $('panel-waiter').hidden = true;
};
$('tab-waiter').onclick = () => {
  $('tab-waiter').classList.add('active'); $('tab-customer').classList.remove('active');
  $('tab-waiter').setAttribute('aria-selected', 'true'); $('tab-customer').setAttribute('aria-selected', 'false');
  $('panel-waiter').hidden = false; $('panel-customer').hidden = true;
  $('waiter-userid').focus();
};
$('enter-customer').onclick = async () => {
  savedGuestName = $('guest-name').value.trim();
  guestEntered = true;
  sessionStorage.setItem('rpos_guest_entered', '1');
  sessionStorage.setItem('rpos_guest_name', savedGuestName);
  await openMenuView();
};
$('panel-waiter').onsubmit = async event => {
  event.preventDefault();
  $('waiter-login-error').hidden = true;
  $('waiter-login-submit').disabled = true;
  $('waiter-login-submit').textContent = 'Signing in…';
  try {
    const res = await api('/api/waiter/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ userId: $('waiter-userid').value.trim(), password: $('waiter-password').value })
    });
    waiterToken = res.token;
    waiterInfo = res.waiter;
    sessionStorage.setItem('rpos_waiter_token', waiterToken);
    $('waiter-password').value = '';
    await openTablesView();
  } catch (error) {
    $('waiter-login-error').textContent = error.message;
    $('waiter-login-error').hidden = false;
  } finally {
    $('waiter-login-submit').disabled = false;
    $('waiter-login-submit').textContent = 'Sign In as Waiter';
  }
};
$('switch-login-btn').onclick = () => {
  $('tab-waiter').click();
  setupLoginScreen();
};
$('switch-table-btn').onclick = () => openTablesView();
$('logout-btn').onclick = () => {
  clearWaiterSession();
  selectedTable = qrTable;
  cart.clear();
  setupLoginScreen();
  toast('Signed out');
};

// ---------- 2. WAITER TABLE SELECTION ----------
async function loadTables() {
  try {
    $('tables-error').hidden = true;
    const data = await api('/api/waiter/tables');
    waiterInfo = data.waiter;
    tablesData = data.tables ?? [];
    renderTables();
  } catch (error) {
    if (error.status === 401) { setupLoginScreen(); return; }
    $('tables-error').textContent = error.message;
    $('tables-error').hidden = false;
  }
}

function renderTables() {
  applyBrandLogo(menu?.logoHash ?? '');
  $('brand').textContent = menu?.name ?? 'Our kitchen';
  $('waiter-subtitle').textContent = `Signed in as ${waiterInfo.name}. Tap any table to place or add items.`;
  $('waiter-takeaway-btn').hidden = !menu?.modes?.includes('takeaway');
  const counts = { available: 0, occupied: 0, billing: 0, reserved: 0 };
  for (const t of tablesData) counts[t.status] = (counts[t.status] ?? 0) + 1;
  $('table-summary').replaceChildren(
    summaryChip('available', `Available: ${counts.available}`),
    summaryChip('occupied', `Occupied: ${counts.occupied}`),
    ...(counts.billing ? [summaryChip('billing', `Unpaid Bill: ${counts.billing}`)] : []),
    ...(counts.reserved ? [summaryChip('reserved', `Reserved: ${counts.reserved}`)] : [])
  );

  const floors = ['All', ...new Set(tablesData.map(t => t.floor || 'Main'))];
  if (!floors.includes(activeFloor)) activeFloor = 'All';
  $('floor-tabs').replaceChildren();
  for (const fl of floors) {
    const b = element('button', fl === activeFloor ? 'active' : '', fl === 'All' ? 'All Floors' : fl);
    b.type = 'button';
    b.onclick = () => { activeFloor = fl; renderTables(); };
    $('floor-tabs').append(b);
  }

  const filtered = activeFloor === 'All' ? tablesData : tablesData.filter(t => (t.floor || 'Main') === activeFloor);
  $('tables-grid').replaceChildren();
  for (const t of filtered) {
    const card = element('button', `table-card ${t.status}`);
    card.type = 'button';
    const top = element('div', 'table-card-top');
    const titleBox = element('div');
    titleBox.append(element('div', 'table-name', `Table ${t.tableNo}`), element('div', 'table-floor', t.floor || 'Main'));
    const statusLabel = t.status === 'available' ? 'Available' : t.status === 'occupied' ? 'Occupied' : t.status === 'billing' ? 'Unpaid Bill' : 'Reserved';
    top.append(titleBox, element('span', `table-badge ${t.status}`, statusLabel));
    card.append(top);

    const meta = element('div', 'table-meta');
    if (t.status === 'occupied' || t.openKots > 0) {
      meta.append(element('div', 'table-total', money(t.openTotalCents ?? 0)));
      const parts = [];
      if (t.openKots) parts.push(`${t.openKots} open KOT`);
      if (t.elapsedMinutes != null) parts.push(`${t.elapsedMinutes}m`);
      if (t.operator) parts.push(t.operator);
      meta.append(element('div', '', parts.join(' · ') || 'Active table'));
    } else if (t.status === 'billing') {
      meta.append(element('div', '', 'Awaiting payment at cashier'));
    } else {
      meta.append(element('div', '', 'Ready for guests'));
    }
    card.append(meta);
    card.onclick = async () => {
      selectedTable = t.tableNo;
      cart.clear();
      key = newOrderKey();
      await openMenuView('dinein');
    };
    $('tables-grid').append(card);
  }
  if (!filtered.length) $('tables-grid').append(element('div', 'empty', 'No active tables configured on this floor.'));
}

function summaryChip(cls, label) {
  const chip = element('span', 'summary-chip');
  chip.append(element('span', `dot ${cls}`), document.createTextNode(label));
  return chip;
}

async function openTablesView() {
  showView('tables-page');
  await loadTables();
  tablesTimer = setInterval(loadTables, 10000);
}

$('refresh-tables-btn').onclick = () => loadTables();
$('waiter-takeaway-btn').onclick = async () => {
  selectedTable = '';
  cart.clear();
  key = newOrderKey();
  await openMenuView('takeaway');
};

// ---------- 3. GRABFOOD-STYLE MENU & ITEM MODAL ----------
async function fetchMenu() {
  const queryTable = waiterInfo ? selectedTable : qrTable;
  const queryToken = waiterInfo ? '' : qrToken;
  menu = await api(`/api/menu?table=${encodeURIComponent(queryTable)}&token=${encodeURIComponent(queryToken)}`);
  if (menu.waiter) waiterInfo = menu.waiter;
}

async function openMenuView(preferredMode = null) {
  showView('menu-page');
  try {
    await fetchMenu();
    if (preferredMode && menu.modes.includes(preferredMode)) mode = preferredMode;
    else if (!mode || !menu.modes.includes(mode)) mode = menu.modes.includes('dinein') ? 'dinein' : (menu.modes[0] ?? '');
    renderMenu();
    menuTimer = setInterval(async () => {
      try {
        const previousVersion = menu?.version;
        await fetchMenu();
        if (previousVersion && menu.version !== previousVersion) renderMenu();
        else renderMenuStatusOnly();
      } catch { /* silent background refresh */ }
    }, 20000);
  } catch (error) {
    $('connection').textContent = 'Online menu unavailable';
    $('connection').classList.add('offline');
    $('menu-error').hidden = false;
    $('menu-error').textContent = error.message;
  }
}

function renderMenuStatusOnly() {
  if (!menu) return;
  $('connection').textContent = menu.orderingAvailable ? '● Kitchen connected · Orders welcome' : 'Kitchen offline · Browse only';
  $('connection').classList.toggle('offline', !menu.orderingAvailable);
}

function renderMenu() {
  applyBrandLogo(menu.logoHash ?? '');
  $('brand').textContent = $('footer-brand').textContent = menu.name;
  document.title = `${menu.name} — Order Online`;
  $('restaurant-address').textContent = menu.address || 'Browse the menu and customize your dishes.';
  renderMenuStatusOnly();

  const ctx = $('active-context');
  if (mode === 'dinein' && menu.dineInTable) {
    ctx.hidden = false;
    ctx.textContent = waiterInfo ? `Waiter: ${waiterInfo.name} · Table ${menu.dineInTable}` : `Dine In · Table ${menu.dineInTable}`;
  } else if (waiterInfo) {
    ctx.hidden = false;
    ctx.textContent = `Waiter: ${waiterInfo.name} · Pick Up`;
  } else {
    ctx.hidden = true;
  }

  $('mode-buttons').replaceChildren();
  for (const value of menu.modes) {
    const label = value === 'dinein' ? `Table ${menu.dineInTable}` : value === 'takeaway' ? 'Pick Up' : 'Delivery';
    const b = element('button', value === mode ? 'active' : '', label);
    b.type = 'button';
    b.onclick = () => {
      mode = value;
      // Drop cart lines that have no price in the newly selected mode
      for (const [k, entry] of cart) {
        const found = menu.items.find(i => i.id === entry.id);
        if (!found || found.prices[mode] == null) cart.delete(k);
      }
      quote = null;
      key = newOrderKey();
      renderMenu();
      updateCount();
    };
    $('mode-buttons').append(b);
  }

  if (!mode) {
    $('menu-error').hidden = false;
    $('menu-error').textContent = 'Please scan a table QR code or sign in as a waiter to place a dine-in order.';
  } else {
    $('menu-error').hidden = true;
  }

  const displayMode = mode || 'dinein';
  const availableItems = menu.items.filter(item => item.available !== false && item.prices[displayMode] != null);
  const categories = [...new Set(availableItems.map(item => item.category || 'Other'))].sort();
  $('categories').replaceChildren();
  for (const value of ['', ...categories]) {
    const b = element('button', category === value ? 'active' : '', value || 'All Dishes');
    b.type = 'button';
    b.onclick = () => { category = value; renderMenu(); };
    $('categories').append(b);
  }

  const search = $('search').value.trim().toLocaleLowerCase();
  const items = availableItems.filter(item =>
    (!category || (item.category || 'Other') === category) &&
    (item.name.toLocaleLowerCase().includes(search) || (item.category || '').toLocaleLowerCase().includes(search))
  );
  $('category-heading').textContent = category || 'All Dishes';
  $('item-count').textContent = `${items.length} ${items.length === 1 ? 'dish' : 'dishes'}`;
  $('items').replaceChildren();

  for (const item of items) {
    const card = element('article', 'menu-item');
    card.onclick = () => openItemModal(item);

    const info = element('div', 'menu-item-info');
    info.append(element('span', 'item-category', item.category || 'Kitchen'), element('h3', '', item.name));
    if (item.modifiers?.length) {
      info.append(element('span', 'item-tag', `${item.modifiers.length} add-on${item.modifiers.length > 1 ? 's' : ''}`));
    }
    info.append(element('span', 'price', money(item.prices[displayMode])));

    const thumb = element('div', 'menu-item-thumb');
    if (item.imageHash) {
      const img = document.createElement('img');
      img.src = `/api/images/${item.imageHash}`;
      img.alt = item.name;
      img.loading = 'lazy';
      thumb.append(img);
    } else {
      thumb.append(element('span', 'thumb-placeholder', (item.name[0] || 'H').toUpperCase()));
    }

    const add = element('button', 'add-fab', '+');
    add.type = 'button';
    add.setAttribute('aria-label', `Customize and add ${item.name}`);
    add.onclick = e => { e.stopPropagation(); openItemModal(item); };
    thumb.append(add);

    card.append(info, thumb);
    $('items').append(card);
  }
  if (!items.length) $('items').append(element('div', 'empty', 'No dishes found. Try another category or search.'));
  updateCount();
}

function openItemModal(item) {
  if (!mode) { toast('Scan a table QR code or sign in as a waiter first'); return; }
  modalItem = item;
  modalQty = 1;
  modalMods = new Map();

  if (item.imageHash) {
    $('item-modal-media').hidden = false;
    $('item-modal-img').src = `/api/images/${item.imageHash}`;
    $('item-modal-img').alt = item.name;
  } else {
    $('item-modal-media').hidden = true;
  }
  $('item-modal-category').textContent = item.category || 'Kitchen';
  $('item-modal-name').textContent = item.name;
  $('item-modal-price').textContent = money(item.prices[mode]);
  $('item-custom-note').value = '';

  // Modifiers
  const mods = item.modifiers ?? [];
  $('item-modal-modifiers-wrap').hidden = mods.length === 0;
  $('item-modal-modifiers').replaceChildren();
  for (const mod of mods) {
    const row = element('div', 'modifier-row');
    const left = element('label', 'modifier-left');
    const check = document.createElement('input');
    check.type = 'checkbox';
    const nameSpan = element('span', '', mod.name);
    left.append(check, nameSpan);

    const right = element('div', 'mod-qty');
    const priceSpan = element('span', 'modifier-price', mod.rateCents ? `+${money(mod.rateCents)}` : 'Free');
    const minus = element('button', '', '−'); minus.type = 'button'; minus.hidden = true;
    const qtyLabel = element('span', '', '1'); qtyLabel.hidden = true;
    const plus = element('button', '', '+'); plus.type = 'button'; plus.hidden = true;

    const syncRow = () => {
      const q = modalMods.get(mod.id) ?? 0;
      check.checked = q > 0;
      row.classList.toggle('selected', q > 0);
      minus.hidden = plus.hidden = qtyLabel.hidden = q === 0;
      qtyLabel.textContent = q;
      updateModalTotal();
    };
    check.onchange = () => {
      if (check.checked) modalMods.set(mod.id, 1);
      else modalMods.delete(mod.id);
      syncRow();
    };
    minus.onclick = () => {
      const q = (modalMods.get(mod.id) ?? 0) - 1;
      if (q <= 0) modalMods.delete(mod.id); else modalMods.set(mod.id, q);
      syncRow();
    };
    plus.onclick = () => {
      const q = (modalMods.get(mod.id) ?? 0) + 1;
      if (q <= 20) modalMods.set(mod.id, q);
      syncRow();
    };

    right.append(priceSpan, minus, qtyLabel, plus);
    row.append(left, right);
    $('item-modal-modifiers').append(row);
  }

  // Quick note chips from POS NotesMaster
  const quick = menu.quickNotes ?? [];
  $('item-quick-notes').hidden = quick.length === 0;
  $('item-quick-notes').replaceChildren();
  for (const textNote of quick) {
    const chip = element('button', 'note-chip', textNote);
    chip.type = 'button';
    chip.onclick = () => {
      const current = $('item-custom-note').value.trim();
      const parts = current ? current.split(',').map(s => s.trim()).filter(Boolean) : [];
      const idx = parts.findIndex(p => p.toLowerCase() === textNote.toLowerCase());
      if (idx >= 0) { parts.splice(idx, 1); chip.classList.remove('active'); }
      else { parts.push(textNote); chip.classList.add('active'); }
      $('item-custom-note').value = parts.join(', ').slice(0, 200);
    };
    $('item-quick-notes').append(chip);
  }

  updateModalTotal();
  $('item-modal').showModal();
}

function updateModalTotal() {
  if (!modalItem) return;
  $('item-qty-value').textContent = modalQty;
  const selectedMods = [...modalMods.entries()].map(([id, quantity]) => ({ id, quantity }));
  const unit = itemUnitCents(modalItem, selectedMods);
  $('item-add-btn').textContent = `Add to Basket · ${money(unit * modalQty)}`;
}

$('close-item-modal').onclick = () => $('item-modal').close();
$('item-qty-minus').onclick = () => { if (modalQty > 1) { modalQty--; updateModalTotal(); } };
$('item-qty-plus').onclick = () => { if (modalQty < 99) { modalQty++; updateModalTotal(); } };
$('item-modal-form').onsubmit = event => {
  event.preventDefault();
  if (!modalItem) return;
  const mods = [...modalMods.entries()]
    .map(([id, quantity]) => {
      const def = (modalItem.modifiers ?? []).find(m => m.id === id);
      return { id, name: def?.name ?? '', rateCents: def?.rateCents ?? 0, quantity };
    })
    .sort((a, b) => a.id.localeCompare(b.id));
  const note = $('item-custom-note').value.trim();
  const cKey = cartKey(modalItem.id, mods.map(m => ({ id: m.id, quantity: m.quantity })), note);
  const existing = cart.get(cKey);
  const nextQty = Math.min(99, (existing?.quantity ?? 0) + modalQty);
  cart.set(cKey, { id: modalItem.id, quantity: nextQty, modifiers: mods, note });
  key = newOrderKey();
  updateCount();
  $('item-modal').close();
  toast(`${modalItem.name} added to basket`);
};

// ---------- BASKET & CHECKOUT ----------
async function renderCart() {
  const revision = ++cartRevision;
  $('cart-lines').replaceChildren();
  $('checkout-error').hidden = true;
  $('refresh-menu-btn').hidden = true;
  for (const [cKey, entry] of cart) {
    const item = menu.items.find(i => i.id === entry.id);
    if (!item || item.prices[mode] == null) { cart.delete(cKey); continue; }
    const row = element('div', 'cart-line');
    const desc = element('div');
    const unit = itemUnitCents(item, entry.modifiers);
    desc.append(element('strong', '', `${item.name} · ${money(unit)}`));
    if (entry.modifiers.length) {
      const modText = entry.modifiers.map(m => `+ ${m.name}${m.quantity > 1 ? ` ×${m.quantity}` : ''}${m.rateCents ? ` (${money(m.rateCents * m.quantity)})` : ''}`).join(', ');
      desc.append(element('div', 'cart-line-sub', modText));
    }
    if (entry.note) {
      desc.append(element('div', 'cart-line-note', `Note: ${entry.note}`));
    }

    const controls = element('div', 'quantity');
    const minus = element('button', '', '−'); minus.type = 'button';
    minus.setAttribute('aria-label', `Remove one ${item.name}`);
    minus.onclick = () => {
      if (entry.quantity <= 1) cart.delete(cKey); else entry.quantity--;
      key = newOrderKey(); updateCount(); renderCart();
    };
    const plus = element('button', '', '+'); plus.type = 'button';
    plus.setAttribute('aria-label', `Add one ${item.name}`);
    plus.onclick = () => {
      if (entry.quantity < 99) { entry.quantity++; key = newOrderKey(); updateCount(); renderCart(); }
    };
    controls.append(minus, element('span', '', entry.quantity), plus);
    row.append(desc, controls);
    $('cart-lines').append(row);
  }

  $('empty-cart').hidden = cart.size > 0;
  $('checkout-fields').hidden = cart.size === 0;
  $('address-label').hidden = mode !== 'delivery';
  $('customer-address').required = mode === 'delivery';
  $('customer-name').required = !waiterInfo;
  $('customer-phone').required = !waiterInfo && mode !== 'dinein';
  $('phone-label').hidden = !!waiterInfo && mode === 'dinein';
  if (!$('customer-name').value) {
    $('customer-name').value = waiterInfo
      ? (mode === 'dinein' ? `Table ${menu.dineInTable}` : `Walk-in (${waiterInfo.name})`)
      : savedGuestName;
  }
  $('table-note').textContent = mode === 'dinein'
    ? (waiterInfo ? `Waiter ${waiterInfo.name} ordering for Table ${menu.dineInTable}.` : `Ordering for Table ${menu.dineInTable}.`)
    : mode === 'takeaway'
      ? 'Collect your order at the restaurant counter.'
      : 'The restaurant will confirm delivery details.';

  if (!cart.size) return;
  $('submit-order').disabled = true;
  $('totals').textContent = 'Calculating total…';
  try {
    const value = await api('/api/quote', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(requestBody())
    });
    if (revision !== cartRevision) return;
    quote = value;
    renderTotals();
    $('submit-order').disabled = submitting;
  } catch (error) {
    if (revision !== cartRevision) return;
    quote = null;
    $('totals').textContent = '';
    $('checkout-error').textContent = error.message;
    $('checkout-error').hidden = false;
    $('refresh-menu-btn').hidden = error.status !== 409;
  }
}

function renderTotals() {
  $('totals').replaceChildren();
  const rows = [
    ['Subtotal', quote.subtotalCents],
    [quote.taxType === 'Inclusive' ? 'SST (included)' : 'SST', quote.sstCents],
    [quote.taxType === 'Inclusive' ? 'Service charge (included)' : 'Service charge', quote.serviceCents]
  ];
  if (quote.chargeCents) rows.push([mode === 'delivery' ? 'Delivery' : 'Parcel charge', quote.chargeCents]);
  if (quote.roundingCents) rows.push(['Rounding', quote.roundingCents]);
  rows.push(['Total', quote.grandTotalCents]);
  for (const [label, value] of rows) {
    const row = element('div', label === 'Total' ? 'total-row grand' : 'total-row');
    row.append(element('span', '', label), element('span', '', money(value)));
    $('totals').append(row);
  }
}

$('search').oninput = () => menu && renderMenu();
const openCheckout = () => { if (!menu) return; $('toast').hidden = true; $('checkout').showModal(); renderCart(); };
$('cart-link').onclick = openCheckout;
$('floating-basket-btn').onclick = openCheckout;
$('close-cart').onclick = () => $('checkout').close();

$('order-form').onsubmit = async event => {
  event.preventDefault();
  if (submitting || !quote || !cart.size) return;
  submitting = true;
  $('submit-order').disabled = true;
  $('submit-order').textContent = 'Sending your order…';
  $('checkout-error').hidden = true;
  try {
    const result = await api('/api/orders', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Idempotency-Key': key },
      body: JSON.stringify({
        ...requestBody(),
        customer: {
          name: $('customer-name').value.trim(),
          phone: $('customer-phone').value.trim(),
          address: $('customer-address').value.trim()
        },
        notes: $('notes').value.trim()
      })
    });
    const nextParams = new URLSearchParams({ order: result.tracking });
    if (qrTable && qrToken) { nextParams.set('table', qrTable); nextParams.set('token', qrToken); }
    location.href = `/?${nextParams.toString()}`;
  } catch (error) {
    $('checkout-error').textContent = error.message;
    $('checkout-error').hidden = false;
    $('refresh-menu-btn').hidden = error.status !== 409;
    submitting = false;
    $('submit-order').disabled = false;
    $('submit-order').textContent = 'Place Order';
  }
};

$('refresh-menu-btn').onclick = async () => {
  $('refresh-menu-btn').disabled = true;
  try {
    await fetchMenu();
    renderMenu();
    key = newOrderKey();
    await renderCart();
    toast('Menu refreshed');
  } catch (error) {
    $('checkout-error').textContent = error.message;
    $('checkout-error').hidden = false;
  } finally {
    $('refresh-menu-btn').disabled = false;
  }
};

// ---------- 4. E-RECEIPT & LIVE TRACKING ----------
async function tracking(token) {
  showView('tracking-page');
  try {
    const order = await api(`/api/orders/${encodeURIComponent(token)}`);
    const restaurantName = order.restaurant?.name || 'Our kitchen';
    applyBrandLogo(order.restaurant?.logoHash ?? '');
    $('brand').textContent = $('receipt-restaurant').textContent = restaurantName;
    document.title = `E-Receipt ${order.reference} — ${restaurantName}`;
    $('receipt-address').textContent = order.restaurant?.address || '';
    $('order-reference').textContent = order.reference;
    const statusLabel = order.status === 'Pending' ? 'Waiting for Kitchen' : order.status === 'Accepted' ? 'Sent to Kitchen' : order.status;
    $('order-status').textContent = statusLabel;
    $('order-status').classList.toggle('offline', order.status === 'Rejected' || order.status === 'Cancelled');

    const messages = {
      Pending: 'Your order was received and is being sent to the kitchen.',
      Accepted: 'Your order has been accepted and sent to the kitchen.',
      Preparing: 'The kitchen is preparing your food now.',
      Ready: 'Your order is ready!',
      Completed: 'Thank you for dining with us. Enjoy your meal!',
      Rejected: order.reason || 'The restaurant could not accept this order. Please speak with staff.',
      Cancelled: order.reason || 'This order was cancelled. Please contact the restaurant.'
    };
    $('order-message').textContent = messages[order.status] ?? '';

    // Progress steps
    const stageOrder = ['Pending', 'Accepted', 'Preparing', 'Ready', 'Completed'];
    const currentIdx = stageOrder.indexOf(order.status);
    $('progress-steps').hidden = currentIdx < 0;
    for (const el of $('progress-steps').children) {
      el.classList.toggle('done', stageOrder.indexOf(el.dataset.step) <= currentIdx);
    }

    // Metadata
    const createdDate = new Date(order.created);
    const meta = [
      ['Date & Time', isNaN(createdDate) ? order.created : createdDate.toLocaleString()],
      ['Order Type', order.mode === 'dinein' ? `Dine In · Table ${order.table}` : order.mode === 'takeaway' ? 'Pick Up' : 'Delivery'],
      ...(order.waiterName ? [['Served By', order.waiterName]] : []),
      ['Payment', 'Pay at Restaurant']
    ];
    $('receipt-meta').replaceChildren();
    for (const [k, v] of meta) {
      const box = element('div');
      box.append(element('span', '', k), element('strong', '', v));
      $('receipt-meta').append(box);
    }

    // Itemized lines with modifiers & notes
    $('tracking-lines').replaceChildren();
    for (const line of order.quote.lines) {
      const wrap = element('div', 'receipt-line-item');
      const main = element('div', 'receipt-line-main');
      main.append(element('span', '', `${line.quantity} × ${line.name}`), element('span', '', money(line.amountCents ?? line.totalCents)));
      wrap.append(main);
      if (line.modifiers?.length) {
        for (const m of line.modifiers) {
          wrap.append(element('div', 'receipt-line-sub', `+ ${m.name}${m.quantity > 1 ? ` ×${m.quantity}` : ''}${m.rateCents ? ` (+${money(m.rateCents * m.quantity)})` : ''}`));
        }
      }
      if (line.note) {
        wrap.append(element('div', 'receipt-line-note', `Note: ${line.note}`));
      }
      $('tracking-lines').append(wrap);
    }

    // Tax / Service / Rounding Summary
    $('tracking-summary').replaceChildren();
    const summaryRows = [
      ['Subtotal', order.quote.subtotalCents],
      [order.quote.taxType === 'Inclusive' ? 'SST (included)' : 'SST', order.quote.sstCents],
      [order.quote.taxType === 'Inclusive' ? 'Service charge (included)' : 'Service charge', order.quote.serviceCents]
    ];
    if (order.quote.chargeCents) summaryRows.push([order.mode === 'delivery' ? 'Delivery' : 'Parcel charge', order.quote.chargeCents]);
    if (order.quote.roundingCents) summaryRows.push(['Rounding', order.quote.roundingCents]);
    for (const [label, cents] of summaryRows) {
      const row = element('div', 'total-row');
      row.append(element('span', '', label), element('span', '', money(cents)));
      $('tracking-summary').append(row);
    }

    $('tracking-total').replaceChildren(element('span', '', 'Grand Total'), element('span', '', money(order.quote.grandTotalCents)));

    if (order.notes) {
      $('receipt-notes').hidden = false;
      $('receipt-notes').textContent = `Kitchen note: ${order.notes}`;
    } else {
      $('receipt-notes').hidden = true;
    }

    if (!['Rejected', 'Completed', 'Cancelled'].includes(order.status)) {
      setTimeout(() => tracking(token), 6000);
    }
  } catch (error) {
    $('order-message').textContent = error.message;
    if (error.status !== 404) setTimeout(() => tracking(token), 12000);
  }
}

$('print-receipt-btn').onclick = () => window.print();
$('order-more-btn').onclick = () => {
  if (waiterToken) {
    location.href = '/';
  } else if (qrTable && qrToken) {
    location.href = `/?table=${encodeURIComponent(qrTable)}&token=${encodeURIComponent(qrToken)}`;
  } else {
    location.href = '/';
  }
};

// ---------- BOOTSTRAP ----------
async function init() {
  if (params.has('order')) {
    if (waiterToken) {
      try { const me = await api('/api/waiter/me'); waiterInfo = me.waiter; } catch { clearWaiterSession(); }
    }
    await tracking(params.get('order'));
    return;
  }

  try {
    await fetchMenu();
  } catch (error) {
    menu = null;
    $('login-connection').textContent = 'Online menu unavailable';
    $('login-connection').classList.add('offline');
    $('customer-welcome-note').textContent = error.message;
    showView('login-page');
    return;
  }

  // If already signed in as waiter, go straight to table selection
  if (waiterToken && menu.waiter) {
    waiterInfo = menu.waiter;
    await openTablesView();
    return;
  }
  clearWaiterSession();

  // If customer already passed login screen in this session (e.g., clicked Order More), open menu directly
  if (guestEntered) {
    await openMenuView();
    return;
  }

  setupLoginScreen();
}

init();
