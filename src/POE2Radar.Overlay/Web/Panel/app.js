import { h, icon, norm, toast } from './dom.js';
import { store, watch, isOn, refreshSettings, refreshState, loadStatic, whenSaved, get } from './store.js';
import { PAGES, ROWS, MASTER, GROUP_PAGE, rowOf } from './settings.js';
import { section, toggle, leavePage, live } from './controls.js';
import { sample } from './preview.js';
import { hpBars, prices } from './pages/parts.js';
import home from './pages/home.js';
import { rules, hidden } from './pages/rules.js';
import landmarks from './pages/landmarks.js';
import { atlasMaps, atlasGroups, atlasHideouts, rumours } from './pages/atlas.js';
import keys from './pages/keys.js';
import diagnostics from './pages/diagnostics.js';

const $ = id => document.getElementById(id);
const CUSTOM = { hpbars: hpBars, prices };
// Pages (or tabs) with their own code; the rest is built from settings.js alone.
const VIEWS = { inicio: home, 'regras/regras': rules, 'regras/escondidos': hidden, pontos: landmarks, 'atlas/mapas': atlasMaps,
  'atlas/cores': atlasGroups, 'atlas/hideouts': atlasHideouts, 'expedition/ilhas': rumours, teclas: keys, diagnostico: diagnostics };

let at = { page: '', tab: '' };
const lastTab = {};

/** Features registered in C# that settings.js doesn't list yet, so a new function is never without a switch. */
const newFeatures = page => [...store.features.values()]
  .filter(f => !rowOf(f.id) && (GROUP_PAGE[f.group] || 'mapa') === page)
  .map(f => ({ path: f.id, name: f.name, help: f.description || null, kind: f.action ? 'action' : f.hold ? 'hold' : f.writable ? undefined : 'locked', label: 'Fazer' }));

function open(pageId, tabId, path) {
  const page = PAGES.find(p => p.id === pageId) || PAGES[0];
  const tab = page.tabs ? (page.tabs.some(t => t[0] === tabId) ? tabId : lastTab[page.id] || page.tabs[0][0]) : '';
  leavePage();
  at = { page: page.id, tab }; lastTab[page.id] = tab;
  history.replaceState(null, '', '#' + page.id + (tab ? '/' + tab : ''));
  document.title = `${page.title} - POE2Radar`;
  $('title').textContent = page.title; $('lead').textContent = page.lead;
  document.querySelectorAll('#nav button').forEach(b => b.dataset.page === page.id ? b.setAttribute('aria-current', 'page') : b.removeAttribute('aria-current'));

  const tabs = $('tabs');
  tabs.hidden = !page.tabs;
  tabs.replaceChildren(...(page.tabs || []).map(([id, name]) => h('button', { type: 'button', role: 'tab', id: 'tab-' + id, 'aria-selected': String(id === tab), 'aria-controls': 'content',
    tabindex: id === tab ? '0' : '-1', onclick: () => open(page.id, id) }, name)));

  const box = $('content');
  const view = VIEWS[page.id] || VIEWS[`${page.id}/${tab}`];
  const plain = (page.sections || []).filter(s => !s.tab || s.tab === tab).map(s => section(s, ...(s.custom ? [CUSTOM[s.custom]()] : [])));
  const fresh = !page.tabs || tab === page.tabs[0][0] ? newFeatures(page.id) : [];
  if (fresh.length) plain.push(section({ title: 'Novidades', help: 'Funções novas do radar que ainda não têm lugar próprio aqui.', rows: fresh }));
  box.className = view && !plain.length ? 'wide' : page.preview ? 'with-sample' : '';
  box.replaceChildren(...(view && !plain.length ? [view()] : [h('div', { class: 'column' }, plain, view?.()), page.preview && sample({ bars: page.id === 'monstros' })].filter(Boolean)));
  box.scrollTop = 0;
  if (path) focusRow(path);
}

function focusRow(path) {
  const el = $('content').querySelector(`[data-path="${CSS.escape(path)}"]`);
  if (!el) return;
  el.closest('details')?.setAttribute('open', '');
  el.scrollIntoView({ block: 'center' });
  el.classList.add('found');
  setTimeout(() => el.classList.remove('found'), 2200);
  el.querySelector('input, select, button:not([hidden])')?.focus({ preventScroll: true });
}

function buildNav() {
  let group;
  $('nav').append(...PAGES.map(p => {
    const b = h('button', { type: 'button', 'data-page': p.id, class: group !== undefined && group !== p.group ? 'new-group' : '', onclick: () => open(p.id) }, icon(p.icon), p.title);
    group = p.group;
    return b;
  }));
  $('tabs').addEventListener('keydown', e => {
    const step = { ArrowRight: 1, ArrowLeft: -1 }[e.key]; if (!step) return;
    const all = [...$('tabs').children], i = all.findIndex(x => x.getAttribute('aria-selected') === 'true');
    all[(i + step + all.length) % all.length].click();
    $('tabs').querySelector('[aria-selected=true]').focus();
  });
}

function buildStatus() {
  const dot = h('p', { class: 'conn' }), where = h('p', { class: 'help' });
  // Lives outside the pages, so it watches the store directly instead of through live().
  const master = h('input', { type: 'checkbox', class: 'switch', role: 'switch', 'aria-label': MASTER.name, onchange: async () => (await import('./store.js')).setFeature(MASTER.path, master.checked) });
  $('status').append(h('label', { class: 'master' }, h('span', {}, MASTER.name), master), dot, where);
  const draw = () => {
    const s = store.state;
    dot.textContent = !store.online ? 'Radar fechado' : s?.inGame ? 'No jogo' : 'Fora de área';
    dot.dataset.on = !store.online ? 'off' : s?.inGame ? 'yes' : 'idle';
    where.textContent = store.online ? (s?.inGame ? s.areaName || s.areaCode : 'Entre em uma área para o radar ler o mapa.') : 'Abra o programa de novo para voltar a ajustar.';
    master.checked = isOn(MASTER.path); master.disabled = !store.online;
  };
  watch(draw); draw();
}

function buildSearch() {
  const items = [
    ...PAGES.map(p => ({ name: p.title, where: 'Página', page: p.id, text: norm(`${p.title} ${p.lead} ${p.keywords || ''}`), weight: 1 })),
    ...ROWS.map(r => { const p = PAGES.find(x => x.id === r.page); return { name: r.name, where: [p.title, r.section].filter(Boolean).join(', '), page: r.page, tab: r.tab, path: r.path, text: norm(`${r.name} ${r.help || ''} ${r.path} ${p.title} ${r.section || ''}`), weight: 0 }; }),
  ];
  let hits = [], sel = 0;
  const list = h('ul', { id: 'hits', role: 'listbox', 'aria-label': 'Ajustes encontrados', hidden: true });
  const input = h('input', { type: 'search', placeholder: 'Buscar ajuste', 'aria-label': 'Buscar ajuste (Ctrl+F)', role: 'combobox', 'aria-controls': 'hits', 'aria-expanded': 'false', autocomplete: 'off', spellcheck: 'false' });
  const go = it => { input.value = ''; draw(); input.blur(); open(it.page, it.tab, it.path); };
  const draw = () => {
    const words = norm(input.value).split(/\s+/).filter(Boolean);
    hits = words.length ? items.filter(i => words.every(w => i.text.includes(w)))
      .map(i => ({ ...i, score: (words.every(w => norm(i.name).includes(w)) ? 0 : 2) + i.weight })).sort((a, b) => a.score - b.score).slice(0, 9) : [];
    sel = Math.min(sel, Math.max(0, hits.length - 1));
    list.hidden = !words.length; input.setAttribute('aria-expanded', String(!list.hidden));
    list.replaceChildren(...(hits.length ? hits.map((x, i) => h('li', { role: 'option', id: 'hit-' + i, 'aria-selected': String(i === sel), onpointerdown: e => { e.preventDefault(); go(x); } }, h('span', {}, x.name), h('small', {}, x.where)))
      : [h('li', { class: 'none' }, 'Nenhum ajuste com esse nome.')]));
    input.setAttribute('aria-activedescendant', hits.length ? 'hit-' + sel : '');
  };
  input.addEventListener('input', () => { sel = 0; draw(); });
  input.addEventListener('blur', () => { list.hidden = true; input.setAttribute('aria-expanded', 'false'); });
  input.addEventListener('focus', () => input.value && draw());
  input.addEventListener('keydown', e => {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); if (hits.length) { sel = (sel + (e.key === 'ArrowDown' ? 1 : -1) + hits.length) % hits.length; draw(); } }
    else if (e.key === 'Enter' && hits[sel]) go(hits[sel]);
    else if (e.key === 'Escape') { e.stopPropagation(); input.value = ''; draw(); input.blur(); }
  });
  $('search').append(icon('search'), input, list);
  return input;
}

async function notice() {
  const v = await get('/api/version').catch(() => null);
  store.version = v; 
  if (v?.updateAvailable) $('notice').replaceChildren(h('p', { class: 'banner' }, `Saiu a versão ${v.latest}. A sua é a ${v.current}.`, h('a', { href: v.url, target: '_blank', rel: 'noopener' }, 'Baixar', icon('external'))));
}

async function start() {
  buildNav();
  const search = buildSearch();
  buildStatus();
  document.addEventListener('keydown', e => {
    if ((e.ctrlKey && (e.code === 'KeyF' || e.code === 'KeyK')) || e.key === 'F3') { e.preventDefault(); search.focus(); search.select(); }
    else if (e.key === 'F12') { e.preventDefault(); window.chrome?.webview?.postMessage('hide'); }
    else if (e.ctrlKey && e.code === 'KeyR') location.reload();
  });
  let t;
  whenSaved(err => {
    clearTimeout(t);
    const s = $('saved');
    s.className = err ? 'bad' : 'ok';
    s.replaceChildren(icon(err ? 'alert' : 'check'), err ? `Não salvou: ${err.message}` : 'Salvo');
    t = setTimeout(() => { s.className = ''; s.replaceChildren(); }, err ? 8000 : 1500);
    if (err) refreshSettings().catch(() => {});   // show what is really in the radar
  });

  await refreshState();
  try { await Promise.all([refreshSettings(), loadStatic()]); }
  catch { $('content').replaceChildren(h('div', { class: 'empty' }, h('p', {}, 'Não consegui ler os ajustes do radar.'), h('button', { class: 'btn', onclick: () => location.reload() }, 'Tentar de novo'))); return; }
  const go = () => { const [p, tb] = location.hash.slice(1).split('/'); open(p || 'inicio', tb); };
  addEventListener('hashchange', go);
  go();

  // A hidden panel asks for nothing. Settings are re-read because in-game hotkeys change them too.
  let n = 0;
  const tick = () => { if (document.hidden) return; refreshState(); if (++n % 2 === 0 && store.online) refreshSettings().catch(() => {}); };
  setInterval(tick, 1000);
  document.addEventListener('visibilitychange', tick);
  notice();
  setTimeout(notice, 15000);   // the version check on the C# side is still running at startup
}
start().catch(e => toast(`O painel falhou ao abrir: ${e.message}`));
