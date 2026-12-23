import { h, icon, shape, gameIcon, empty, toast, norm } from '../dom.js';
import { store, get, post, write, saveRules, ruleIcon, isOn } from '../store.js';
import { live } from '../controls.js';

const TYPES = { Monster: 'Monstro', Chest: 'Baú', Npc: 'NPC', Object: 'Objeto', Other: 'Outro', Transition: 'Saída', Player: 'Jogador', Tile: 'Ponto do mapa' };
const CONDITIONS = [
  ['rarity', 'Raridade', { Normal: 'Normal', Magic: 'Magic', Rare: 'Rare', Unique: 'Unique' }],
  ['reaction', 'Lado', { Hostile: 'Inimigo', Friendly: 'Aliado' }],
  ['life', 'Vida', { Alive: 'Vivo', Dead: 'Morto' }],
  ['chest', 'Baú', { Opened: 'Aberto', Unopened: 'Fechado' }],
  ['poi', 'Ícone do jogo', { Yes: 'Tem', No: 'Não tem' }],
  ['encounter', 'Evento', { Active: 'Em andamento', Complete: 'Concluído' }],
];
const summary = r => [r.categories?.length ? r.categories.map(c => TYPES[c] || c).join(' ou ') : 'Qualquer coisa',
  ...CONDITIONS.map(([k, , names]) => r[k] && names[r[k]]), r.match?.length && `com “${r.match.join('”, “')}”`, r.mods?.length && `mod ${r.mods.join(', ')}`].filter(Boolean).join(', ');
const terms = s => s.split(',').map(x => x.trim()).filter(Boolean);

let current = null;   // the rule being edited (object identity survives reordering)

export function rules() {
  if (!store.rules.includes(current)) current = store.rules.find(r => !r.hide) || store.rules[0] || null;
  let words = '';
  const list = h('div', { class: 'scroll rule-list', role: 'listbox', 'aria-label': 'Regras, da que vale primeiro para a última' });
  const editor = h('div', { class: 'scroll editor' });
  const save = () => saveRules([...store.rules]);
  const pick = r => { current = r; drawList(); drawEditor(); };

  const mark = r => r.hide ? icon('eyeOff') : gameIcon(ruleIcon(r)) || shape(r.shape, r.color);
  function drawList() {
    const top = list.scrollTop, shown = store.rules.filter(r => norm(`${r.name} ${summary(r)}`).includes(words));
    list.replaceChildren(...(shown.length ? shown.map(r => {
      const on = h('input', { type: 'checkbox', class: 'switch small', role: 'switch', checked: r.enabled, 'aria-label': `Ligar a regra ${r.name}`, onclick: e => e.stopPropagation(), onchange: e => { r.enabled = e.target.checked; item.classList.toggle('off', !r.enabled); save(); } });
      const item = h('div', { class: 'rule' + (r.enabled ? '' : ' off') + (r === current ? ' on' : '') },
        h('button', { type: 'button', class: 'pick', role: 'option', 'aria-selected': String(r === current), onclick: () => pick(r) }, h('span', { class: 'mark' }, mark(r)),
          h('span', { class: 'grow' }, h('span', { class: 'name' }, r.name || 'Sem nome'), h('span', { class: 'help' }, summary(r)))), on);
      return item;
    }) : [empty('Nenhuma regra com esse nome.')]));
    list.scrollTop = top;
    all.textContent = store.rules.every(r => r.enabled) ? 'Desligar todas' : 'Ligar todas';
  }

  function drawEditor() {
    const r = current;
    if (!r) { editor.replaceChildren(empty('Escolha uma regra ao lado ou crie uma nova.')); return; }
    const edit = (k, v) => { r[k] = v; save(); drawList(); };
    const field = (label, control, help) => h('label', { class: 'block' }, h('span', {}, label), control, help && h('span', { class: 'help' }, help));
    const big = h('span', { class: 'big' }, mark(r));
    const redrawMark = () => big.replaceChildren(mark(r));
    const move = step => { const i = store.rules.indexOf(r), j = i + step; if (j < 0 || j >= store.rules.length) return; const a = [...store.rules]; a.splice(i, 1); a.splice(j, 0, r); saveRules(a); drawList(); drawEditor(); list.querySelector('.rule.on')?.scrollIntoView({ block: 'nearest' }); };
    const remove = () => { const a = [...store.rules], i = a.indexOf(r); a.splice(i, 1); saveRules(a); pick(a[i] || a[i - 1] || null); toast(`Regra “${r.name}” apagada.`, () => { const b = [...store.rules]; b.splice(i, 0, r); saveRules(b); pick(r); }); };
    const i = store.rules.indexOf(r);

    // Where the picture comes from: the game's own icon (automatic or picked) or a drawn shape.
    const SOURCES = [[null, 'O mesmo do jogo'], ['pick', 'Outro ícone do jogo'], ['none', 'Forma desenhada']];
    const source = h('div', { class: 'chips', role: 'group', 'aria-label': 'Desenho' }), note = h('p', { class: 'help' });
    const query = h('input', { type: 'search', placeholder: 'Buscar pelo nome em inglês: boss, chest, breach', 'aria-label': 'Buscar ícone do jogo', oninput: () => drawPicker() });
    const grid = h('div', { class: 'game-icons', role: 'group', 'aria-label': 'Ícones do jogo' }), found = h('p', { class: 'help' });
    const picker = h('div', { class: 'picker' }, query, grid, found);
    let picking = !!r.icon && r.icon !== 'none';
    const SHOW = 60;
    const drawPicker = () => {
      const words = norm(query.value), all = store.gameIcons.names.filter(n => norm(n).includes(words) && !/(Inactive|Deactivated|Deactive|Dead)$/i.test(n));
      const first = r.icon && !words ? [r.icon, ...all.filter(n => n !== r.icon)] : all;
      grid.replaceChildren(...first.slice(0, SHOW).map(n => h('button', { type: 'button', title: n, 'aria-label': n, 'aria-pressed': String(n === r.icon), onclick: () => { edit('icon', n); drawLook(); } }, gameIcon(n))));
      found.textContent = !all.length ? 'Nenhum ícone com esse nome.' : all.length > SHOW ? `Mostrando ${SHOW} de ${all.length}. Busque para achar os outros.` : '';
    };
    const drawLook = () => {
      const now = picking ? 'pick' : r.icon === 'none' ? 'none' : null, art = ruleIcon(r);
      source.replaceChildren(...SOURCES.map(([k, name]) => h('button', { type: 'button', class: 'chip', 'aria-pressed': String(k === now), onclick: () => { picking = k === 'pick'; if (!picking) edit('icon', k); drawLook(); } }, icon('check'), name)));
      picker.hidden = !picking; if (picking) drawPicker();
      shapes.hidden = picking ? !!r.icon : !!art;
      note.textContent = !isOn('gameIcons') ? 'Os ícones do jogo estão desligados em Mapa: no momento vale a forma desenhada.'
        : now === null && !art ? 'O jogo não tem um ícone para esta regra, então vale a forma abaixo.' : '';
      if (!isOn('gameIcons')) shapes.hidden = false;
      redrawMark();
    };
    const look = h('fieldset', { class: 'look', disabled: r.hide }, h('legend', {}, 'Aparência'), source, note, picker,
      h('div', { class: 'shapes', role: 'group', 'aria-label': 'Forma' }, [...store.icons.values()].map(d => {
        const b = h('button', { type: 'button', title: d.name, 'aria-label': d.name, 'aria-pressed': String(d.name.toLowerCase() === (r.shape || '').toLowerCase()), onclick: () => { b.parentNode.querySelectorAll('[aria-pressed=true]').forEach(x => x.setAttribute('aria-pressed', 'false')); b.setAttribute('aria-pressed', 'true'); edit('shape', d.name); redrawMark(); } }, shape(d.name));
        return b;
      })),
      h('div', { class: 'fields' },
        field('Cor da forma e da barra de vida', h('input', { type: 'color', value: (r.color || '#ffffff').toLowerCase(), oninput: e => { r.color = e.target.value; redrawMark(); }, onchange: e => edit('color', e.target.value) })),
        field('Tamanho', h('input', { type: 'number', min: '0.5', max: '40', step: '0.5', value: String(r.size), onchange: e => { const v = e.target.valueAsNumber; if (v >= 0.5) edit('size', Math.min(40, v)); else e.target.value = r.size; } })),
        field('Opacidade', h('span', { class: 'slider' }, h('input', { type: 'range', min: '0', max: '100', 'aria-label': 'Opacidade', value: String(Math.round((r.opacity ?? 1) * 100)), oninput: e => { e.target.nextSibling.value = e.target.value + '%'; }, onchange: e => edit('opacity', e.target.value / 100) }), h('output', {}, `${Math.round((r.opacity ?? 1) * 100)}%`))),
        field('Texto ao lado do ícone', h('input', { type: 'text', value: r.label || '', placeholder: 'Nenhum', onchange: e => edit('label', e.target.value.trim() || null) }))));

    const shapes = look.querySelector('.shapes');
    drawLook();

    const vocab = h('datalist', { id: 'mods' });
    get('/api/mods').then(d => vocab.replaceChildren(...d.mods.map(m => h('option', { value: m }))), () => {});
    editor.replaceChildren(
      h('div', { class: 'editor-head' }, big, h('input', { type: 'text', class: 'title-input', 'aria-label': 'Nome da regra', value: r.name, onchange: e => edit('name', e.target.value.trim()) }),
        h('button', { type: 'button', class: 'icon-btn', title: 'Vale antes (subir)', 'aria-label': 'Subir a regra', disabled: i === 0, onclick: () => move(-1) }, icon('up')),
        h('button', { type: 'button', class: 'icon-btn', title: 'Vale depois (descer)', 'aria-label': 'Descer a regra', disabled: i === store.rules.length - 1, onclick: () => move(1) }, icon('down')),
        h('button', { type: 'button', class: 'icon-btn', title: 'Apagar regra', 'aria-label': 'Apagar regra', onclick: remove }, icon('trash'))),
      h('fieldset', {}, h('legend', {}, 'O que fazer'),
        h('label', { class: 'check' }, h('input', { type: 'checkbox', checked: r.hide, onchange: e => { edit('hide', e.target.checked); look.disabled = r.hide; redrawMark(); } }), 'Esconder do mapa'),
        h('label', { class: 'check' }, h('input', { type: 'checkbox', checked: r.navigable, onchange: e => edit('navigable', e.target.checked) }), 'Traçar rota sozinho até ele')),
      look,
      h('fieldset', {}, h('legend', {}, 'Quando vale'),
        h('p', { class: 'help' }, 'Tudo o que estiver marcado precisa bater. Em branco, vale para qualquer um.'),
        h('div', { class: 'chips', role: 'group', 'aria-label': 'Tipo' }, Object.entries(TYPES).map(([k, t]) => {
          const b = h('button', { type: 'button', class: 'chip', 'aria-pressed': String(!!r.categories?.includes(k)), onclick: () => { const has = r.categories?.includes(k); edit('categories', has ? r.categories.filter(x => x !== k) : [...(r.categories || []), k]); b.setAttribute('aria-pressed', String(!has)); } }, icon('check'), t);
          return b;
        })),
        h('div', { class: 'fields' }, CONDITIONS.map(([k, label, names]) => field(label, h('select', { onchange: e => edit(k, e.target.value || null) }, h('option', { value: '' }, 'Tanto faz'), Object.entries(names).map(([v, t]) => h('option', { value: v, selected: r[k] === v }, t)))))),
        field('Nome interno do jogo contém', h('input', { type: 'text', spellcheck: 'false', value: (r.match || []).join(', '), placeholder: 'StrongBoxes, Shrine', onchange: e => edit('match', terms(e.target.value)) }), 'Separe por vírgula. Basta um deles. Aceita * e ?.'),
        field('Mod do monstro contém', h('input', { type: 'text', spellcheck: 'false', list: 'mods', value: (r.mods || []).join(', '), placeholder: 'Aura', onchange: e => edit('mods', terms(e.target.value)) }), 'Só monstros com um destes mods.'), vocab));
  }

  const all = h('button', { type: 'button', class: 'btn small ghost', onclick: () => {
    const before = store.rules.map(r => r.enabled), on = !before.every(Boolean);
    store.rules.forEach(r => { r.enabled = on; }); save(); drawList();
    toast(on ? 'Todas as regras ligadas.' : 'Todas as regras desligadas.', () => { store.rules.forEach((r, i) => { r.enabled = before[i] ?? r.enabled; }); save(); drawList(); });
  } });
  const add = r => { saveRules([r, ...store.rules]); words = ''; filter.value = ''; pick(r); list.scrollTop = 0; };
  const filter = h('input', { type: 'search', placeholder: 'Filtrar regras', 'aria-label': 'Filtrar regras', oninput: e => { words = norm(e.target.value); drawList(); } });
  drawList(); drawEditor();
  return h('div', { class: 'split' },
    h('div', { class: 'pane' }, h('div', { class: 'toolbar' }, filter, all), list,
      h('div', { class: 'toolbar foot' }, h('button', { type: 'button', class: 'btn primary', onclick: () => fromGame(add) }, icon('plus'), 'Nova regra do jogo'),
        h('button', { type: 'button', class: 'btn', onclick: () => add({ enabled: true, name: 'Regra nova', categories: [], match: [], mods: [], shape: 'Circle', color: '#ffd926', opacity: 1, size: 4 }) }, 'Em branco'))),
    editor);
}

/** Pick something that exists right now in the area and turn it into a rule. */
async function fromGame(add) {
  const last = s => (s || '').split('/').pop().replace(/@\d+$/, '').replace(/\.tdt$/i, '');
  const list = h('div', { class: 'scroll' }, empty('Lendo a área'));
  let items = [], words = '', kind = '';
  const draw = () => {
    const shown = items.filter(i => (!kind || i.kind === kind) && i.text.includes(words)).slice(0, 400);
    list.replaceChildren(...(shown.length ? shown.map(i => h('button', { type: 'button', class: 'dest', onclick: () => { box.close(); add(i.rule()); } }, h('span', { class: 'tag' }, i.type), h('span', { class: 'grow' }, h('span', { class: 'name' }, i.name), h('span', { class: 'help path' }, i.sub))))
      : [empty(items.length ? 'Nada com esse nome nesta área.' : 'Nada para mostrar. Entre em uma área no jogo e abra de novo.')]));
  };
  const chips = [['', 'Tudo'], ['entity', 'Criaturas e objetos'], ['tile', 'Pontos do mapa'], ['mod', 'Mods de monstro']].map(([k, t]) => {
    const b = h('button', { type: 'button', class: 'chip', 'aria-pressed': String(!k), onclick: () => { kind = k; chips.forEach(c => c.setAttribute('aria-pressed', String(c === b))); draw(); } }, t); return b;
  });
  const box = h('dialog', { class: 'dialog', 'aria-label': 'Nova regra do jogo', onclose: () => box.remove(), onclick: e => { if (e.target === box) box.close(); } },
    h('div', { class: 'dialog-in' }, h('div', { class: 'list-head' }, h('h2', {}, 'Nova regra do jogo'), h('button', { type: 'button', class: 'icon-btn', 'aria-label': 'Fechar', onclick: () => box.close() }, icon('x'))),
      h('p', { class: 'help' }, 'O que existe agora na sua área. Escolha um e a regra já vem preenchida.'),
      h('input', { type: 'search', placeholder: 'Filtrar por nome', 'aria-label': 'Filtrar por nome', oninput: e => { words = norm(e.target.value); draw(); } }), h('div', { class: 'chips' }, chips), list));
  document.body.append(box); box.showModal();
  const [ents, tiles] = await Promise.all([get('/entities?limit=1000').catch(() => []), get('/api/tiles').catch(() => ({ tiles: [] }))]);
  const base = { enabled: true, categories: [], match: [], mods: [], opacity: 1, size: 6 }, seen = new Set(), mods = new Map();
  for (const e of ents) {
    for (const m of e.mods || []) { const v = mods.get(m) || new Set(); v.add(e.name); mods.set(m, v); }
    const k = e.category + e.metadata; if (seen.has(k)) continue; seen.add(k);
    items.push({ kind: 'entity', type: TYPES[e.category] || e.category, name: e.name || last(e.metadata), sub: e.metadata, rule: () => ({ ...base, name: e.name || last(e.metadata), categories: [e.category], match: [last(e.metadata)], shape: 'Star', color: '#ffd926' }) });
  }
  for (const p of tiles.tiles) items.push({ kind: 'tile', type: TYPES.Tile, name: last(p), sub: p, rule: () => ({ ...base, name: last(p), categories: ['Tile'], match: [last(p)], shape: 'Diamond', color: '#f259f2', size: 5, navigable: true }) });
  for (const [m, who] of mods) items.push({ kind: 'mod', type: 'Mod', name: m, sub: [...who].slice(0, 4).join(', '), rule: () => ({ ...base, name: m, categories: ['Monster'], mods: [m], shape: 'Star', color: '#26d9c0' }) });
  items.forEach(i => { i.text = norm(`${i.name} ${i.sub} ${i.type}`); });
  draw();
}

/** Hard cull: gone from the map, the lists and the routes, before any rule runs. */
export function hidden() {
  const list = h('div', { class: 'chips' });
  let patterns = null;
  const draw = () => list.replaceChildren(...(!patterns ? [] : patterns.length ? patterns.map(p => h('button', { type: 'button', class: 'chip', 'aria-label': `Voltar a mostrar ${p}`, onclick: () => send({ remove: p }) }, p, icon('x'))) : [empty('Nada escondido.')]));
  const load = () => get('/api/hidden').then(d => { patterns = d.patterns || []; draw(); }, () => list.replaceChildren(empty('Não consegui ler a lista.')));
  const send = async body => { await write(() => post('/api/hidden', body)); await load(); };
  const input = h('input', { type: 'text', id: 'pattern', spellcheck: 'false', placeholder: 'AbyssCrack ou *Daemon*' });
  load(); live(() => {});
  return h('div', { class: 'column' }, h('section', { class: 'section' }, h('h2', {}, 'Esconder de vez'),
    h('p', { class: 'section-help' }, 'Some do mapa, das listas e das rotas, antes de qualquer regra. Para tirar só o ícone, use uma regra com “Esconder do mapa”.'),
    h('form', { class: 'toolbar', onsubmit: e => { e.preventDefault(); const p = input.value.trim(); if (p) { input.value = ''; send({ add: p }); } } },
      h('label', { class: 'block grow', for: 'pattern' }, 'Nome interno do jogo', input), h('button', { class: 'btn' }, 'Esconder')), list));
}
