// The billing program's own pages. Plain JavaScript, no build step and nothing loaded from elsewhere.
const $ = id => document.getElementById(id);
const money = v => 'Rs ' + Number(v).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const when = v => v ? new Date(v).toLocaleString('en-GB', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Kathmandu' }) : '';
let me = null, about = null;

/** Makes an element. Text always goes in as text, so nothing typed by a customer or another program can run here. */
function h(tag, props = {}, ...kids) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(props ?? {})) {
    if (v === undefined || v === null || v === false) continue;
    if (k.startsWith('on')) e.addEventListener(k.slice(2), v); else if (k in e && k !== 'list') e[k] = v; else e.setAttribute(k, v);
  }
  e.append(...kids.flat().filter(k => k !== null && k !== undefined && k !== false));
  return e;
}
const field = (label, input) => h('label', {}, label, input);
const cell = (v, cls) => h('td', { className: cls }, v ?? '');
const table = (heads, rows) => h('div', { className: 'scroll', tabIndex: 0 }, h('table', {}, h('thead', {}, h('tr', {}, heads.map(t => h('th', { className: t.startsWith('#') ? 'num' : '', scope: 'col' }, t.replace('#', ''))))), h('tbody', {}, rows)));

let timer;
function toast(text) { $('toast').textContent = text; clearTimeout(timer); timer = setTimeout(() => $('toast').textContent = '', 5000); }

async function call(url, method = 'GET', body) {
  let res;
  try { res = await fetch(url, { method, headers: body ? { 'Content-Type': 'application/json' } : {}, body: body && JSON.stringify(body) }); }
  catch { throw new Error('The billing server can\'t be reached. Check the internet connection.'); }
  if (res.status === 401 && me) { me = null; go(); throw new Error('You were signed out. Sign in again.'); }
  const data = res.headers.get('content-type')?.includes('json') ? await res.json() : null;
  if (!res.ok) throw new Error(data?.detail ?? data?.title ?? `The server answered ${res.status}.`);
  return data;
}
/** Runs a button's work once at a time and shows what went wrong. */
const run = work => async ev => {
  ev.preventDefault();
  const b = ev.submitter ?? ev.currentTarget;
  b.disabled = true;
  try { await work(ev); } catch (e) { toast(e.message); } finally { b.disabled = false; }
};
const form = (work, ...kids) => h('form', { onsubmit: run(async ev => work(Object.fromEntries(new FormData(ev.target)), ev)) }, kids);

const ALL = ['Admin', 'Biller', 'Accountant', 'Auditor'];
const PAGES = {
  bills: ['Bills', ALL, bills], new: ['New bill', ['Admin', 'Biller'], newBill], purchases: ['Purchases', ['Admin', 'Accountant', 'Auditor'], purchases], books: ['Tax books', ['Admin', 'Accountant', 'Auditor'], books],
  settings: ['Settings', ['Admin'], settings], log: ['Log', ['Admin', 'Auditor'], log], help: ['Help', ALL, help], password: ['Password', ALL, password],
};
const today = () => new Date().toLocaleDateString('en-CA', { timeZone: 'Asia/Kathmandu' });

let turn = 0;
async function go() {
  const page = $('page'), mine = ++turn; // a slow page that was left for another must not come up over it
  $('top').hidden = !me;
  if (!me) return page.replaceChildren(signIn());
  if (me.mustChange) { $('nav').replaceChildren(); return page.replaceChildren(await password()); }
  const [name, arg] = location.hash.slice(1).split('/');
  try {
    about = await call('/api/v1/about');
    if (mine !== turn) return;
    $('company').textContent = about.name;
    $('nav').replaceChildren(...Object.entries(PAGES).filter(([, p]) => p[1].includes(me.role)).map(([k, p]) => h('a', { href: '#' + k, 'aria-current': (name === k || k === 'bills' && (!PAGES[name] || name === 'bill')) ? 'page' : null }, p[0])));
    const here = $('nav').querySelector('[aria-current]'); if (here) $('nav').scrollLeft = here.offsetLeft - $('nav').offsetLeft - 40;
    const shown = await (name === 'bill' ? bill(arg) : PAGES[name]?.[1].includes(me.role) ? PAGES[name][2]() : bills());
    if (mine === turn) page.replaceChildren(shown);
  } catch (e) { if (me && mine === turn) page.replaceChildren(h('p', { className: 'err' }, e.message)); }
}

function signIn() {
  return h('section', { className: 'narrow' }, h('h1', {}, 'Nepal Billing'), form(async d => { me = await call('/api/session', 'POST', d); await go(); },
    field('Company code', h('input', { name: 'company', required: true, autocomplete: 'organization', autocapitalize: 'none' })),
    field('User name', h('input', { name: 'username', required: true, autocomplete: 'username', autocapitalize: 'none' })),
    field('Password', h('input', { name: 'password', type: 'password', required: true, autocomplete: 'current-password' })),
    h('div', { className: 'actions' }, h('button', {}, 'Sign in'))));
}

async function password() {
  return h('section', { className: 'narrow' }, h('h1', {}, 'Change password'), me.mustChange && h('p', {}, 'Someone else set your password. Choose your own to go on.'), form(async (d, ev) => {
    if (d.new !== d.again) throw new Error('The two new passwords are different.');
    await call('/api/session/password', 'PUT', { current: d.current, new: d.new }); me.mustChange = false; ev.target.reset(); toast('Password changed'); await go();
  }, field('Current password', h('input', { name: 'current', type: 'password', required: true, autocomplete: 'current-password' })),
    field('New password, at least 10 characters', h('input', { name: 'new', type: 'password', required: true, minLength: 10, autocomplete: 'new-password' })),
    field('New password again', h('input', { name: 'again', type: 'password', required: true, autocomplete: 'new-password' })), h('div', { className: 'actions' }, h('button', {}, 'Change password'))));
}

async function bills() {
  const box = h('div');
  const show = async (search = '') => {
    const list = await call('/api/v1/bills?search=' + encodeURIComponent(search));
    box.replaceChildren(list.length === 0 ? h('p', { className: 'soft' }, search ? 'No bill matches.' : 'No bills yet.') : table(['Bill', 'Date', 'Buyer', '#VAT', '#Total'], list.map(b => h('tr', {},
      cell([h('a', { href: '#bill/' + b.id }, b.number), b.status === 'Cancelled' ? h('span', { className: 'err' }, ' Cancelled') : b.credited > 0 ? h('span', { className: 'soft' }, ` ${money(b.credited)} given back`) : null]),
      cell(when(b.issuedAt)), cell(b.buyerName ?? 'Walk-in'), cell(money(b.vat), 'num'), cell(money(b.total), 'num')))));
  };
  await show();
  return h('div', {}, h('h1', {}, 'Bills'), h('section', {}, form(d => show(d.q), h('div', { className: 'row' }, field('Bill number, buyer, PAN or sale number', h('input', { name: 'q', type: 'search' })), h('div', {}, h('button', { className: 'plain' }, 'Find')))), box));
}

async function bill(id) {
  const b = await call('/api/v1/bills/' + Number(id));
  const admin = me.role === 'Admin', live = b.status === 'Issued';
  const print = again => run(async () => { if (again) { const n = await call(`/api/v1/bills/${b.id}/print`, 'POST', {}); document.querySelector('pre').textContent = n.text; } window.print(); });
  const fresh = sessionStorage.getItem('fresh') === String(b.id);
  return h('div', {}, h('h1', {}, 'Bill ' + b.number), h('section', { className: 'bill' }, h('div', {}, h('pre', {}, b.text), h('img', { className: 'qr', src: `/api/v1/bills/${b.id}/qr.svg`, alt: 'QR code with the bill\'s details' })),
    h('div', { className: 'no-print' }, ['Admin', 'Biller'].includes(me.role) && h('button', { onclick: ev => { sessionStorage.removeItem('fresh'); print(!fresh)(ev).then(() => fresh && go()); } }, fresh ? 'Print' : 'Print a copy'),
      h('p', { className: 'soft' }, `Printed ${b.printCount} time${b.printCount > 1 ? 's' : ''}. `, b.taxOffice && `Tax department: ${b.taxOffice.toLowerCase()}.`),
      b.creditNotes.length > 0 && h('div', {}, h('h2', {}, 'Credit notes'), b.creditNotes.map(c => h('p', {}, `${c.number}: ${money(c.total)}, VAT ${money(c.vat)}. ${c.reason} `, h('button', { className: 'plain', onclick: () => {
        const paper = document.querySelector('.bill > div:first-child'), before = [...paper.childNodes];
        paper.replaceChildren(h('pre', {}, c.text)); window.print(); paper.replaceChildren(...before);
      } }, 'Print')))),
      admin && live && h('div', {}, h('h2', {}, 'Give money back'), form(async d => { await call(`/api/v1/bills/${b.id}/credit-notes`, 'POST', { refundRef: 'desk-' + crypto.randomUUID(), amount: Number(d.amount), reason: d.reason }); toast('Credit note made'); await go(); },
        h('div', { className: 'row' }, field('Amount, VAT included', h('input', { name: 'amount', type: 'number', min: '0.01', step: '0.01', max: b.total, required: true })), field('Reason', h('input', { name: 'reason', required: true, maxLength: 200 }))), h('button', { className: 'plain' }, 'Make a credit note')),
        h('h2', { style: 'margin-top:20px' }, 'Cancel this bill'), form(async d => { await call(`/api/v1/bills/${b.id}/cancel`, 'POST', d); toast('Bill cancelled'); await go(); },
          h('p', { className: 'soft' }, 'It stays in the books as cancelled, and its number is never used again. This can\'t be undone.'), field('Reason', h('input', { name: 'reason', required: true, maxLength: 200 })), h('div', { className: 'actions' }, h('button', { className: 'bad' }, 'Cancel this bill')))))));
}

async function newBill() {
  const open = about.branches.filter(b => b.active);
  if (open.length === 0) return h('p', {}, 'Add a branch under Settings first.');
  const saleRef = 'desk-' + crypto.randomUUID(); // kept for this form, so pressing the button twice can't bill twice
  const lines = h('div'), sum = h('p', { className: 'num' });
  const read = () => [...lines.children].map(l => { const [n, hs, q, p] = l.querySelectorAll('input'); return { name: n.value, hsCode: hs.value || null, quantity: Number(q.value), unitPrice: Number(p.value) }; });
  const discount = h('input', { name: 'discount', type: 'number', min: 0, step: '0.01', value: '0' });
  const count = () => { sum.replaceChildren(h('b', {}, 'Total ' + money(Math.max(0, read().reduce((t, l) => t + l.quantity * l.unitPrice, 0) - Number(discount.value || 0))))); };
  const add = () => { const l = h('div', { className: 'line' }, field('Item', h('input', { required: true, maxLength: 200 })), field('HS code', h('input', { maxLength: 20 })), field('Quantity', h('input', { type: 'number', min: '0.001', step: '0.001', value: '1', required: true })),
    field('Price with VAT', h('input', { type: 'number', min: 0, step: '0.01', required: true })), h('button', { type: 'button', className: 'plain', title: 'Remove this item', 'aria-label': 'Remove this item', onclick: () => { if (lines.children.length > 1) l.remove(); count(); } }, '×')); lines.append(l); };
  add(); count();
  return h('div', {}, h('h1', {}, 'New bill'), h('section', {}, h('form', { oninput: count, onsubmit: run(async ev => {
    const d = Object.fromEntries(new FormData(ev.target));
    const b = await call('/api/v1/bills', 'POST', { branch: d.branch, saleRef, lines: read(), discount: Number(d.discount || 0), buyer: { name: d.name, address: d.address, pan: d.pan || null }, full: !!d.name, buyerHasNoPan: !!d.noPan, paymentMethod: d.pay, transactionId: d.tx || null, slip: d.slip || null });
    sessionStorage.setItem('fresh', b.id); location.hash = 'bill/' + b.id;
  }) }, h('div', { className: 'row' }, field('Branch', h('select', { name: 'branch' }, open.map(b => h('option', { value: b.code }, `${b.code}, ${b.name}`)))), field('Paid by', h('select', { name: 'pay' }, ['Cash', 'eSewa', 'Khalti', 'Fonepay', 'Card', 'Bank transfer', 'Credit'].map(x => h('option', {}, x)))), field('Transaction number', h('input', { name: 'tx', maxLength: 80 })), field('Order slip number', h('input', { name: 'slip', maxLength: 100 }))),
    h('h2', {}, 'Items'), lines, h('button', { type: 'button', className: 'plain', onclick: add }, 'Add an item'), h('div', { className: 'row', style: 'margin-top:12px' }, field('Discount, VAT included', discount), sum),
    h('h2', {}, 'Buyer'), h('p', { className: 'soft' }, 'Leave empty for a walk-in customer below Rs 10,000. From Rs 10,000 the buyer\'s name, address and PAN are needed.'),
    h('div', { className: 'row' }, field('Name', h('input', { name: 'name', maxLength: 120 })), field('Address', h('input', { name: 'address', maxLength: 200 })), field('PAN', h('input', { name: 'pan', inputMode: 'numeric', pattern: '[0-9]{9}', title: '9 digits' }))),
    h('p', {}, h('label', {}, h('input', { type: 'checkbox', name: 'noPan' }), 'The buyer has no PAN, for example a visitor from abroad')),
    h('button', {}, 'Make the bill'))));
}

async function purchases() {
  const may = me.role !== 'Auditor', box = h('div');
  const amounts = (p = {}) => [['exempt', 'Without VAT (exempt)'], ['taxable', 'Taxable, bought in Nepal'], ['taxableImport', 'Taxable, imported'], ['capital', 'Taxable, machines and furniture'], ['vat', 'VAT']]
    .map(([k, t]) => field(t, h('input', { name: k, type: 'number', min: 0, step: '0.01', value: p[k] ?? 0 })));
  const numbers = d => ({ ...d, ...Object.fromEntries(['exempt', 'taxable', 'taxableImport', 'capital', 'vat'].map(k => [k, Number(d[k] || 0)])) });
  const back = p => h('section', {}, h('h2', {}, `Give back: ${p.number}, ${p.supplierName}`), h('p', { className: 'soft' }, 'For goods sent back, or to take back a wrong entry. Change the amounts if only a part goes back.'),
    form(async d => { await call(`/api/v1/purchases/${p.id}/returns`, 'POST', numbers(d)); toast('Entered in the purchase return book'); await go(); },
      h('div', { className: 'row' }, field('Date', h('input', { name: 'date', type: 'date', required: true, max: today(), value: today() })), field('Debit note number', h('input', { name: 'number', required: true, maxLength: 60 })), field('Reason', h('input', { name: 'reason', required: true, maxLength: 200 }))),
      h('div', { className: 'row' }, amounts(p)), h('button', {}, 'Enter the return')));
  const show = async (search = '') => {
    const list = await call('/api/v1/purchases?search=' + encodeURIComponent(search));
    box.replaceChildren(list.length === 0 ? h('p', { className: 'soft' }, search ? 'No purchase matches.' : 'No purchases yet.') : table(['Miti', 'Bill', 'Supplier', '#VAT', '#Total', ''], list.map(p => h('tr', {}, cell(p.miti), cell(p.number), cell(p.supplierName), cell(money(p.vat), 'num'), cell(money(p.total), 'num'),
      cell(p.left <= 0 ? 'Given back' : [p.left < p.total && h('span', { className: 'soft' }, `${money(p.left)} left `), may && h('button', { className: 'plain', onclick: () => { box.replaceChildren(back(p)); } }, 'Give back')])))));
  };
  await show();
  return h('div', {}, h('h1', {}, 'Purchases'),
    may && h('section', {}, h('h2', {}, 'Enter a supplier\'s bill'), form(async (d, ev) => { await call('/api/v1/purchases', 'POST', { ...numbers(d), supplierPan: d.supplierPan || null, branch: d.branch || null }); ev.target.reset(); toast('Entered in the purchase book'); await show(); },
      h('div', { className: 'row' }, field('Date on the bill', h('input', { name: 'date', type: 'date', required: true, max: today(), value: today() })), field('Bill number', h('input', { name: 'number', required: true, maxLength: 60 })), field('Supplier', h('input', { name: 'supplierName', required: true, maxLength: 120 })),
        field('Supplier\'s PAN', h('input', { name: 'supplierPan', inputMode: 'numeric', pattern: '[0-9]{9}', title: '9 digits' })), field('Branch', h('select', { name: 'branch' }, h('option', { value: '' }, 'Whole company'), about.branches.map(b => h('option', {}, b.code))))),
      h('div', { className: 'row' }, amounts()), h('p', { className: 'soft' }, 'Copy the amounts from the bill, before VAT. An entry can\'t be changed later. A wrong one is given back in full and entered again.'), h('button', {}, 'Enter the bill'))),
    h('section', {}, form(d => show(d.q), h('div', { className: 'row' }, field('Bill number, supplier or PAN', h('input', { name: 'q', type: 'search' })), h('div', {}, h('button', { className: 'plain' }, 'Find')))), box));
}

async function books() {
  const TABS = { sales: 'Sales', returns: 'Sales returns', cancelled: 'Cancelled', purchases: 'Purchases', 'purchase-returns': 'Purchase returns' };
  const box = h('div'), state = { book: 'sales', from: '', to: '', branch: '' };
  const show = async () => {
    const q = new URLSearchParams(Object.entries({ from: state.from, to: state.to, branch: state.branch }).filter(([, v]) => v));
    const b = await call(`/api/v1/books/${state.book}?${q}`);
    [state.from, state.to] = [b.from, b.to];
    const range = new URLSearchParams({ from: b.from, to: b.to, ...(state.branch ? { branch: state.branch } : {}) });
    const file = (n, f, t) => h('a', { className: 'button plain', href: `/api/v1/books/${n}/${f}?${range}`, download: '' }, t);
    box.replaceChildren(h('p', {}, h('b', {}, `${b.fromMiti ?? b.from} to ${b.toMiti ?? b.to}`), ` (${b.from} to ${b.to}). ${b.company}, PAN ${b.pan}`), h('p', {}, `${b.rows.length} ${b.rows.length === 1 ? 'row' : 'rows'}. Total ${money(b.total)}, VAT ${money(b.vat)}.`),
      state.book.startsWith('purchase') ? table(['Miti', 'Number', 'Supplier', '#Exempt', '#Taxable', '#Import', '#Capital goods', '#VAT', '#Total'], b.rows.map(r => h('tr', {}, cell(r.miti), cell([r.number, r.againstNumber && ` for ${r.againstNumber}`]), cell([r.party, r.partyPan && h('span', { className: 'soft' }, ` PAN ${r.partyPan}`)]),
        [r.exempt, r.taxable, r.taxableImport, r.capital, r.vat, r.total].map(v => cell(money(v), 'num'))))) :
      table(['Miti', 'Number', 'Buyer', '#Taxable', '#VAT', '#Total', 'Tax department'], b.rows.map(r => h('tr', {}, cell(r.miti), cell([r.number, r.againstNumber && ` for ${r.againstNumber}`, r.cancelled && state.book === 'sales' && h('span', { className: 'err' }, ' Cancelled later')]), cell(r.party ?? 'Walk-in'),
        cell(money(r.taxable), 'num'), cell(money(r.vat), 'num'), cell(money(r.total), 'num'), cell(r.taxOffice)))),
      h('div', { className: 'actions no-print' }, file(state.book, 'xlsx', 'Excel'), file(state.book, 'csv', 'CSV'), file(state.book, 'xml', 'XML'), file('all-bills', 'xlsx', 'All bills, tax department columns'), h('button', { className: 'plain', onclick: () => window.print() }, 'Print or save as PDF')));
  };
  await show();
  return h('div', {}, h('h1', {}, 'Tax books'), h('section', {}, h('div', { className: 'no-print' }, form(async d => { Object.assign(state, d); await show(); }, h('div', { className: 'row' },
    field('Book', h('select', { name: 'book' }, Object.entries(TABS).map(([k, t]) => h('option', { value: k }, t)))), field('From', h('input', { name: 'from', type: 'date', value: state.from })), field('To', h('input', { name: 'to', type: 'date', value: state.to })),
    field('Branch', h('select', { name: 'branch' }, h('option', { value: '' }, 'All'), about.branches.map(b => h('option', { value: b.code }, b.code)))), h('div', {}, h('button', {}, 'Show'))))), box));
}

async function settings() {
  const [people, keys] = await Promise.all([call('/api/admin/users'), call('/api/admin/keys')]);
  const c = about.cbms, done = async t => { toast(t); await go(); };
  const roles = v => h('select', { name: 'role' }, [['Biller', 'Makes bills'], ['Accountant', 'Books and purchases'], ['Auditor', 'Looks only (tax officer)'], ['Admin', 'Everything']].map(([k, t]) => h('option', { value: k, selected: v === k }, t)));
  const shown = h('div');
  return h('div', {}, h('h1', {}, 'Settings'),
    h('section', {}, h('h2', {}, 'Company'), form(async d => { await call('/api/admin/company', 'PUT', d); await done('Saved'); }, h('div', { className: 'row' }, field('Legal name', h('input', { name: 'legalName', value: about.name, required: true, maxLength: 120 })), field('Address', h('input', { name: 'address', value: about.address ?? '', maxLength: 200 })), field('PAN', h('input', { value: about.pan, disabled: true })), h('div', {}, h('button', {}, 'Save'))))),
    h('section', {}, h('h2', {}, 'Branches'), about.branches.map(b => form(async d => { await call('/api/admin/branches/' + b.id, 'PUT', { code: b.code, name: d.name, address: d.address, active: !!d.active }); await done('Saved'); }, h('div', { className: 'row' }, field('Code', h('input', { value: b.code, disabled: true })), field('Name', h('input', { name: 'name', value: b.name, required: true })), field('Address', h('input', { name: 'address', value: b.address ?? '' })), h('label', {}, h('input', { type: 'checkbox', name: 'active', checked: b.active }), 'Open'), h('div', {}, h('button', { className: 'plain' }, 'Save'))))),
      form(async d => { await call('/api/admin/branches', 'POST', d); await done('Branch added'); }, h('div', { className: 'row' }, field('New code, like KTM', h('input', { name: 'code', required: true, maxLength: 6 })), field('Name', h('input', { name: 'name', required: true })), field('Address on the bill', h('input', { name: 'address' })), h('div', {}, h('button', {}, 'Add a branch'))), h('p', { className: 'soft' }, 'The code starts the branch\'s bill numbers and can\'t be changed later.'))),
    h('section', {}, h('h2', {}, 'Connect other software'), h('p', { className: 'soft' }, 'A till, a restaurant app or a shop\'s website makes bills here with a key. Give each program its own.'), shown,
      keys.length > 0 && table(['Program', 'Branch', 'Last used', ''], keys.map(k => h('tr', {}, cell(k.name), cell(k.branch ?? 'All'), cell(when(k.lastUsedAt) || 'Never'), cell(k.revokedAt ? 'Switched off' : h('button', { className: 'bad', onclick: run(async () => { await call('/api/admin/keys/' + k.id, 'DELETE'); await done('Key switched off'); }) }, 'Switch off'))))),
      form(async d => { const r = await call('/api/admin/keys', 'POST', { name: d.name, branch: d.branch || null }); shown.replaceChildren(h('p', {}, h('b', {}, 'Copy this key now. It isn\'t shown again.')), h('p', { className: 'key' }, r.key)); }, h('div', { className: 'row' }, field('Program', h('input', { name: 'name', required: true, maxLength: 80 })), field('May bill for', h('select', { name: 'branch' }, h('option', { value: '' }, 'All branches'), about.branches.map(b => h('option', {}, b.code)))), h('div', {}, h('button', {}, 'Make a key'))))),
    h('section', {}, h('h2', {}, 'Tax department (CBMS)'), h('p', { className: 'soft' }, c.on ? `On. ${c.sent} sent, ${c.waiting} waiting, ${c.failing} not accepted. ${c.lastError ?? ''}` : 'Off. Switch it on when the Inland Revenue Department has given the company its CBMS user name.'), form(async d => { await call('/api/admin/cbms', 'PUT', { on: true, user: d.user, password: d.password || null }); await done('Bills will be sent'); },
      h('div', { className: 'row' }, field('CBMS user name', h('input', { name: 'user', value: c.user ?? '', required: true, autocomplete: 'off' })), field('CBMS password', h('input', { name: 'password', type: 'password', autocomplete: 'new-password', placeholder: c.user ? 'Empty keeps the saved one' : '' })), h('div', {}, h('button', {}, 'Save and send bills')))),
      c.on && h('button', { className: 'plain', onclick: run(async () => { await call('/api/admin/cbms', 'PUT', { on: false }); await done('Sending is off'); }) }, 'Stop sending')),
    h('section', {}, h('h2', {}, 'People'), people.map(u => form(async d => { await call('/api/admin/users/' + u.id, 'PUT', { name: d.name, role: d.role, active: !!d.active, password: d.password || null }); await done('Saved'); }, h('div', { className: 'row' }, field(u.username, h('input', { name: 'name', value: u.name, required: true })), field('May', roles(u.role)), field('New password', h('input', { name: 'password', type: 'password', autocomplete: 'new-password' })), h('label', {}, h('input', { type: 'checkbox', name: 'active', checked: u.active }), 'Can sign in'), h('div', {}, h('button', { className: 'plain' }, 'Save'))))),
      form(async d => { await call('/api/admin/users', 'POST', d); await done('Person added'); }, h('div', { className: 'row' }, field('User name', h('input', { name: 'username', required: true, autocomplete: 'off' })), field('Name', h('input', { name: 'name', required: true })), field('May', roles('Biller')), field('First password', h('input', { name: 'password', type: 'password', required: true, minLength: 10, autocomplete: 'new-password' })), h('div', {}, h('button', {}, 'Add a person'))))),
    h('section', {}, h('h2', {}, 'A copy of everything'), h('p', { className: 'soft' }, 'Every bill, credit note and log line, to keep or to move to other software.'), h('a', { className: 'button plain', href: '/api/admin/everything', download: '' }, 'Download')));
}

async function log() {
  const box = h('div'), state = { search: '', from: '', to: '' };
  const row = l => h('tr', {}, cell(when(l.at)), cell(l.who), cell(l.what), cell(l.address));
  const show = async () => {
    const q = new URLSearchParams(Object.entries(state).filter(([, v]) => v));
    let list = await call('/api/admin/log?' + q);
    const all = table(['When', 'Who', 'What', 'From'], list.map(row)), more = h('button', { className: 'plain', hidden: list.length < 200, onclick: run(async () => {
      list = await call('/api/admin/log?' + new URLSearchParams({ ...Object.fromEntries(q), before: list.at(-1).id }));
      all.querySelector('tbody').append(...list.map(row)); more.hidden = list.length < 200;
    }) }, 'Show older');
    box.replaceChildren(list.length ? all : h('p', { className: 'soft' }, 'Nothing matches.'), h('div', { className: 'actions no-print' }, more, h('a', { className: 'button plain', href: '/api/admin/log.xlsx?' + q, download: '' }, 'Excel'), h('button', { className: 'plain', onclick: () => window.print() }, 'Print or save as PDF')));
  };
  await show();
  return h('div', {}, h('h1', {}, 'Log'), h('section', {}, h('p', { className: 'soft' }, 'Everything anyone changed or tried to change. Nobody can edit it.'), h('div', { className: 'no-print' }, form(async d => { Object.assign(state, d); await show(); }, h('div', { className: 'row' },
    field('Person, program or action', h('input', { name: 'search', type: 'search' })), field('From', h('input', { name: 'from', type: 'date' })), field('To', h('input', { name: 'to', type: 'date' })), h('div', {}, h('button', {}, 'Show'))))), box));
}

async function help() {
  const p = (t, ...x) => h('section', {}, h('h2', {}, t), x.map(y => h('p', {}, y)));
  return h('div', {}, h('h1', {}, 'Help'),
    p('Make a bill', 'Open New bill, choose the branch, type each item with its price including VAT, then press Make the bill. The program works out the 13% VAT and gives the next number.', 'From Rs 10,000 the law asks for the buyer\'s name, address and PAN. A company that wants a full tax invoice for less gives them too.'),
    p('Print', 'The first print is the original. Every later print says COPY OF ORIGINAL and is counted.'),
    p('A mistake on a bill', 'A bill can\'t be changed or deleted. An admin opens it and cancels it with a reason, then a new bill is made. For part of the money, make a credit note instead.'),
    p('Bills from other software', 'A connected till or app makes its bills here by itself. They look like any other bill. If the internet is down there, its sales wait until it can reach this server.'),
    p('File VAT', 'Open Tax books. It starts at the current Nepali month. Take Sales returns and Cancelled off Sales, and Purchase returns off Purchases. Download a book for Excel, as XML, or print it as PDF.'),
    p('Enter purchases', 'Open Purchases and copy each supplier\'s bill. The program checks the VAT and refuses the same bill twice. For goods sent back, or a wrong entry, press Give back.'),
    p('A tax officer\'s visit', 'Under Settings, People, add a person who "Looks only". They see every bill, book and log line and can\'t change anything. Switch the sign-in off after the visit.'),
    p('Passwords', 'Change yours under Password. After 10 wrong tries a sign-in rests for 15 minutes. An admin can set a new one under Settings, People.'),
    p('This program', `Nepal Billing, version ${about.version}.`));
}

$('out').addEventListener('click', run(async () => { await call('/api/session', 'DELETE'); me = null; location.hash = ''; await go(); }));
window.addEventListener('hashchange', go);
try { me = await call('/api/session'); } catch { me = null; }
await go();
