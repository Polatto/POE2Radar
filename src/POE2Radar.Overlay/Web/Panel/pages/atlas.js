import { h, icon, empty, redraw, toast, norm } from '../dom.js';
import { store, get, post, write, value, set, isOn } from '../store.js';
import { live, onLeave, row } from '../controls.js';

// The ring drawn in the game takes the colour of the row's type.
const COLOR = { Boss: '#e0533a', Mechanic: '#3ca0ff', Influence: '#a06cff', Hidden: '#ff5db1', Citadel: '#e0b341', Tower: '#2fb6a8', Temple: '#d98a2b', Vaal: '#c0395a', Unique: '#c678dd', Merchant: '#5aa9e6', Map: '#8a93a0', Type: '#d98a2b', Island: '#40ebe0' };
const TYPE = { Mechanic: 'Mecânica', Influence: 'Influência', Hidden: 'Oculto', Tower: 'Torre', Temple: 'Templo', Map: 'Mapa', Type: 'Tipo', Island: 'Ilha' };
const ofContent = t => /not shown|\[dnt\]/i.test(t) ? 'Hidden' : /boss/i.test(t) ? 'Boss' : /influence/i.test(t) ? 'Influence' : 'Mechanic';
const ofMap = t => /citadel/i.test(t) ? 'Citadel' : /tower/i.test(t) ? 'Tower' : /temple/i.test(t) ? 'Temple' : /vaal/i.test(t) ? 'Vaal' : 'Map';
/** A rule whose map isn't on the Atlas now keeps the colour it was saved with. */
const colorOf = r => r.color || COLOR[r.cat] || '#3ca0ff';
const ACTIONS = [['track', 'Destacar', 'ring', 'Circula no Atlas'], ['nav', 'Rota', 'route', 'Traça a rota até ele'], ['arrow', 'Seta', 'arrow', 'Aponta quando está fora da tela']];
const PRESETS = [
  ['Citadels', r => r.cat === 'Citadel' || /citadel/i.test(r.tag), ['track', 'nav', 'arrow']], ['Deadly Boss', r => /deadly/i.test(r.tag), ['track', 'nav']],
  ['Bosses', r => /boss/i.test(r.tag), ['track']], ['Torres', r => r.cat === 'Tower' || /tower/i.test(r.tag), ['track', 'nav']], ['Uniques', r => r.cat === 'Unique' || /unique/i.test(r.tag), ['track', 'nav']],
];

export function atlasMaps() {
  const on = { track: new Set(), nav: new Set(), arrow: new Set() };
  let rows = [], colors = {}, words = '', active = false, busy = false;
  const list = h('div', { class: 'scroll' }), status = h('p', { class: 'help' });
  const has = r => ACTIONS.some(([k]) => on[k].has(norm(r.tag)));

  async function load() {
    if (busy) return; busy = true; refresh.disabled = true;
    status.textContent = 'Lendo o Atlas';
    try {
      const d = await get('/api/atlas');
      const take = (l, group, cat) => (l || []).map(t => ({ tag: t.tag, name: t.label || t.tag, count: t.count, help: t.desc, cat: cat(t), group }));
      rows = [...take(d.allKinds, 'kind', t => t.tag), ...take(d.allDataTags, 'type', () => 'Type'), ...take(d.allTags, 'content', t => ofContent(t.tag)), ...take(d.allMaps, 'map', t => t.island ? 'Island' : ofMap(t.tag))];
      for (const [k, src] of [['track', d.highlightTags], ['nav', d.navTags], ['arrow', d.arrowTags]]) on[k] = new Set((src || []).map(norm));
      // Rules saved for maps that aren't on the atlas right now stay listed: saving would drop them otherwise.
      const known = new Set(rows.map(r => norm(r.tag))), saved = new Map(Object.entries(d.colors || {}).map(([t, c]) => [norm(t), c]));
      for (const tag of new Set([...(d.highlightTags || []), ...(d.navTags || []), ...(d.arrowTags || [])])) if (!known.has(norm(tag))) { known.add(norm(tag)); rows.push({ tag, name: tag.replace(/^Island:(.*)$/i, '$1 (ilha)'), count: 0, cat: /^Island:/i.test(tag) ? 'Island' : ofMap(tag), color: saved.get(norm(tag)), group: 'map' }); }
      status.textContent = d.nodes?.total ? `${d.nodes.total.toLocaleString('pt-BR')} mapas lidos, ${d.nodes.hasContent.toLocaleString('pt-BR')} com conteúdo.` : 'O Atlas está fechado. Abra no jogo e clique em Ler de novo.';
    } catch { status.textContent = 'Não consegui ler o Atlas.'; }
    busy = false; refresh.disabled = false; draw();
  }
  const save = () => { draw(); return write(() => post('/api/atlas-highlight', { rules: rows.filter(has).map(r => { const k = norm(r.tag); return { tag: r.tag, color: colorOf(r), track: on.track.has(k), nav: on.nav.has(k), arrow: on.arrow.has(k) }; }) })); };
  function draw() {
    const top = list.scrollTop;
    const shown = rows.filter(r => (!active || has(r)) && norm(`${r.name} ${r.cat} ${TYPE[r.cat] || ''}`).includes(words)).sort((a, b) => has(b) - has(a) || b.count - a.count || a.name.localeCompare(b.name));
    list.replaceChildren(...(shown.length ? shown.map(r => {
      const k = norm(r.tag);
      return h('div', { class: 'grid-row atlas-row' + (has(r) ? ' on' : '') }, h('span', { class: 'dot', style: { background: colorOf(r) } }), h('span', { class: 'name', title: r.help || '' }, r.name), h('span', { class: 'help' }, TYPE[r.cat] || r.cat), h('span', { class: 'help num' }, r.count || 'nenhum'),
        ACTIONS.map(([a, t, ic]) => h('button', { type: 'button', class: 'mini', 'aria-pressed': String(on[a].has(k)), 'aria-label': `${t}: ${r.name}`, onclick: () => { on[a].has(k) ? on[a].delete(k) : on[a].add(k); save(); } }, icon(ic))));
    }) : [empty(!rows.length ? 'Abra o Atlas no jogo para listar os mapas.' : active ? 'Nada marcado ainda. Marque um mapa ou use um atalho acima.' : 'Nada com esse nome no Atlas.')]));
    list.scrollTop = top;
    clear.disabled = !rows.some(has);
  }
  const refresh = h('button', { type: 'button', class: 'btn small', onclick: load }, icon('refresh'), 'Ler de novo');
  const restore = old => { Object.assign(on, old); save(); };
  const snapshot = () => ({ track: new Set(on.track), nav: new Set(on.nav), arrow: new Set(on.arrow) });
  const clear = h('button', { type: 'button', class: 'btn small ghost', onclick: () => { const old = snapshot(); ACTIONS.forEach(([a]) => on[a].clear()); save(); toast('Marcações do Atlas apagadas.', () => restore(old)); } }, 'Limpar tudo');
  const only = h('button', { type: 'button', class: 'chip', 'aria-pressed': 'false', onclick: () => { active = !active; only.setAttribute('aria-pressed', String(active)); draw(); } }, 'Só os marcados');
  load(); live(() => {});
  return h('div', { class: 'stack' },
    h('div', { class: 'toolbar' }, h('span', {}, 'Marcar de uma vez'), PRESETS.map(([t, match, acts]) => h('button', { type: 'button', class: 'btn small', onclick: () => {
      const hit = rows.filter(match); if (!hit.length) { toast(`Nenhum mapa de ${t} no Atlas agora.`); return; }
      const old = snapshot(); hit.forEach(r => acts.forEach(a => on[a].add(norm(r.tag)))); save(); toast(`${t} marcados.`, () => restore(old));
    } }, t)), h('span', { class: 'push' }), status, refresh),
    h('div', { class: 'toolbar' }, h('input', { type: 'search', placeholder: 'Filtrar mapas e conteúdos', 'aria-label': 'Filtrar mapas e conteúdos', oninput: e => { words = norm(e.target.value); draw(); } }), only, clear),
    h('div', { class: 'table' }, h('div', { class: 'grid-row atlas-row head' }, h('span', {}), h('span', {}, 'Nome'), h('span', {}, 'Tipo'), h('span', { class: 'num' }, 'No Atlas'), ACTIONS.map(([, t, , help]) => h('span', { title: help }, t))), list));
}

export function atlasGroups() {
  const box = h('div', {});
  const groups = () => value('atlasGroups') || [];
  const save = g => { set('atlasGroups', g); draw(); };
  function draw() {
    box.replaceChildren(...(groups().length ? groups().map((g, i) => {
      const edit = (k, v) => set('atlasGroups', groups().map((x, j) => j === i ? { ...x, [k]: v } : x));
      return h('div', { class: 'group' }, h('input', { type: 'color', 'aria-label': `Cor de ${g.name}`, value: (g.color || '#e0b341').toLowerCase(), onchange: e => edit('color', e.target.value) }),
        h('input', { type: 'text', 'aria-label': 'Nome do grupo', value: g.name, onchange: e => edit('name', e.target.value.trim()) }),
        h('textarea', { rows: String(Math.min(6, Math.max(2, (g.maps || []).length))), 'aria-label': `Mapas de ${g.name}, um por linha`, placeholder: 'Um mapa por linha', spellcheck: 'false', onchange: e => edit('maps', e.target.value.split('\n').map(x => x.trim()).filter(Boolean)) }, (g.maps || []).join('\n')),
        h('button', { type: 'button', class: 'icon-btn', 'aria-label': `Apagar o grupo ${g.name}`, title: 'Apagar grupo', onclick: () => { const old = groups(); save(old.filter((_, j) => j !== i)); toast(`Grupo “${g.name}” apagado.`, () => save(old)); } }, icon('trash')));
    }) : [empty('Nenhum grupo. Crie um para pintar vários mapas com a mesma cor.')]));
  }
  draw(); live(() => {});
  return h('div', { class: 'column' }, h('section', { class: 'section' }, h('h2', {}, 'Grupos de cor'),
    h('p', { class: 'section-help' }, 'Todos os mapas do grupo usam a mesma cor no Atlas. Para uma ilha de Expedition, escreva Island: antes do nome (Island:Sprawling Jungle).'), box,
    h('button', { type: 'button', class: 'btn', onclick: () => save([...groups(), { name: 'Grupo novo', color: '#e0b341', maps: [] }]) }, icon('plus'), 'Novo grupo')));
}

/** Player hideouts and island rumours come from the same light endpoint, polled while on screen. */
function polled(draw) {
  let data = null;
  const load = async () => { if (document.hidden) return; try { data = await get('/api/atlas-hideouts'); } catch { data = { failed: true }; } draw(data); };
  load(); const t = setInterval(load, 3000); onLeave(() => clearInterval(t));
  live(() => data && draw(data));
}
const closed = d => d.failed ? empty('Não consegui ler o Atlas.') : !d.open ? empty('Abra o Atlas no jogo para ver a lista.') : null;
const flip = (path, key) => { const cur = value(path) || []; const at = cur.findIndex(x => norm(x) === norm(key)); set(path, at < 0 ? [...cur, key] : cur.filter((_, i) => i !== at)); };
const includes = (path, key) => (value(path) || []).some(x => norm(x) === norm(key));

export function atlasHideouts() {
  const list = h('div', { class: 'scroll' });
  polled(d => {
    const words = norm(value('atlasHideoutRewardFilter')).split(',').map(x => x.trim()).filter(Boolean);
    const rows = (d.list || []).filter(x => !words.length || words.some(w => norm(`${x.reward}|${x.rewardId}|${x.owner}`).includes(w)));
    redraw(list, JSON.stringify([d, words, value('atlasHideoutUnselected'), isOn('atlasShowPlayerHideouts')]), () => !isOn('atlasShowPlayerHideouts') ? empty('Ligue acima para marcar os hideouts no Atlas.') : closed(d) || (rows.length ? rows.map(x => {
      const key = x.key || x.owner || '@' + (x.grid || []).join(',');
      return h('label', { class: 'grid-row hide-row' }, h('input', { type: 'checkbox', checked: !includes('atlasHideoutUnselected', key), onchange: () => flip('atlasHideoutUnselected', key) }), h('span', { class: 'name' }, x.reward || 'Sem recompensa lida'), h('span', {}, x.owner || 'Dono desconhecido'), h('span', { class: 'help' }, x.map || ''), h('span', { class: 'help' }, x.fogged ? 'Na névoa' : ''));
    }) : empty(d.list?.length ? 'Nenhum hideout com essa recompensa.' : 'Nenhum hideout de jogador no Atlas agora.')));
  });
  return h('div', { class: 'column' }, h('section', { class: 'section' }, h('h2', {}, 'Hideouts de jogadores'),
    row({ path: 'atlasShowPlayerHideouts', name: 'Marcar hideouts de jogadores', help: 'Mostra o dono e a recompensa, mesmo na névoa.' }),
    row({ path: 'atlasHideoutRewardFilter', kind: 'text', name: 'Só com estas recompensas', help: 'Separe por vírgula, por exemplo divine, exalted. Em branco, todas.' }), h('div', { class: 'table' }, list)));
}

export function rumours() {
  const list = h('div', { class: 'scroll' });
  polled(d => redraw(list, JSON.stringify([d.open, d.failed, d.rumours, value('atlasRumourHidden'), value('atlasRumourArrows')]), () => closed(d) || (d.rumours?.length ? d.rumours.map(r => {
    const off = includes('atlasRumourHidden', r.text);
    return h('div', { class: 'grid-row rumour-row' + (off ? ' off' : '') }, h('label', { class: 'check' }, h('input', { type: 'checkbox', checked: !off, onchange: () => flip('atlasRumourHidden', r.text) }), r.text), h('span', { class: 'help num' }, r.count ? `${r.count} no Atlas` : 'nenhuma agora'),
      h('button', { type: 'button', class: 'mini', disabled: off, 'aria-pressed': String(!off && includes('atlasRumourArrows', r.text)), 'aria-label': `Seta até as ilhas com ${r.text}`, title: 'Circular e apontar com seta', onclick: () => flip('atlasRumourArrows', r.text) }, icon('arrow')));
  }) : empty('Nenhum rumour no Atlas agora.'))));
  return h('section', { class: 'section' }, h('h2', {}, 'Rumours'), h('p', { class: 'section-help' }, 'Desmarque os que não interessam. A seta aponta para todas as ilhas com aquele rumour.'), h('div', { class: 'table' }, list));
}
