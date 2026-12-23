import { h, icon, empty, toast, norm } from '../dom.js';
import { store, get, post, write } from '../store.js';
import { live } from '../controls.js';

const SOURCE = { user: 'Seu', baked: 'De fábrica' };

export default function landmarks() {
  let entries = null, words = '', here = true, shownFor;
  const list = h('div', { class: 'scroll' });
  const area = () => store.state?.areaCode || '';
  const send = async body => { const r = await write(() => post('/api/landmarks', body)); if (r) entries = r.entries; draw(); return r; };
  function draw() {
    if (!entries) return;
    const top = list.scrollTop; shownFor = area();
    const rows = entries.filter(e => (!here || e.area === '*' || e.area === area()) && norm(`${e.area} ${e.pattern} ${e.label}`).includes(words));
    list.replaceChildren(...(rows.length ? rows.slice(0, 300).map(line) : [empty(here ? (area() ? 'Nenhum nome para esta área ainda.' : 'Você está fora de uma área.') : 'Nada com esse texto.', here && h('button', { type: 'button', class: 'btn', onclick: () => only.click() }, 'Ver todas as áreas'))]),
      ...(rows.length > 300 ? [h('p', { class: 'help pad' }, `Mostrando 300 de ${rows.length}. Filtre para achar o resto.`)] : []));
    list.scrollTop = top;
  }
  const line = e => {
    const key = { area: e.area, pattern: e.pattern };
    const act = e.suppressed ? ['Mostrar', () => send({ remove: key })]
      : e.source === 'user' ? ['Apagar', () => send({ remove: key }).then(ok => ok && toast(`“${e.label}” apagado.`, () => send({ set: { ...key, label: e.label } })))]
        : ['Esconder', () => send({ set: { ...key, label: null } })];
    return h('div', { class: 'lm' + (e.suppressed ? ' off' : '') },
      h('input', { type: 'text', 'aria-label': `Nome de ${e.pattern}`, value: e.label || '', placeholder: e.suppressed ? 'Escondido' : 'Sem nome', onchange: ev => send({ set: { ...key, label: ev.target.value.trim() } }) }),
      h('div', { class: 'grow' }, h('p', { class: 'help path', title: e.pattern }, e.pattern), h('p', { class: 'help' }, `${e.area === '*' ? 'Todas as áreas' : e.area}, ${(e.suppressed ? 'escondido' : SOURCE[e.source] || e.source).toLowerCase()}`)),
      h('button', { type: 'button', class: 'btn small', onclick: act[1] }, act[0]));
  };
  get('/api/landmarks').then(d => { entries = d.entries; draw(); }, () => list.replaceChildren(empty('Não consegui ler os nomes.')));
  live(() => { if (here && entries && area() !== shownFor) draw(); });

  const only = h('button', { type: 'button', class: 'chip', 'aria-pressed': 'true', onclick: () => { here = !here; only.setAttribute('aria-pressed', String(here)); draw(); } }, icon('check'), 'Só esta área');
  const file = h('input', { type: 'file', accept: '.json,application/json', hidden: true, onchange: async () => {
    try { const data = JSON.parse(await file.files[0].text()); if (await send({ import: data })) toast('Lista importada.'); } catch { toast('Esse arquivo não é uma lista de nomes do radar.'); }
    file.value = '';
  } });
  const fArea = h('input', { type: 'text', name: 'area', required: true, value: area(), placeholder: 'G1_4 ou *' }), fPat = h('input', { type: 'text', name: 'pattern', required: true, spellcheck: 'false' }), fLabel = h('input', { type: 'text', name: 'label', required: true });
  return h('div', { class: 'stack' },
    h('div', { class: 'toolbar' }, h('input', { type: 'search', placeholder: 'Filtrar por nome, área ou código', 'aria-label': 'Filtrar nomes', oninput: e => { words = norm(e.target.value); draw(); } }), only,
      h('span', { class: 'push' }), h('button', { type: 'button', class: 'btn', onclick: () => file.click() }, icon('upload'), 'Importar'), h('a', { class: 'btn', href: '/api/landmarks?export=1', download: 'CustomLandmarks.json' }, icon('download'), 'Exportar'), file),
    list,
    h('form', { class: 'toolbar foot add', onsubmit: async e => { e.preventDefault(); if (await send({ set: { area: fArea.value.trim(), pattern: fPat.value.trim(), label: fLabel.value.trim() } })) { fPat.value = ''; fLabel.value = ''; } } },
      h('label', { class: 'block' }, 'Área', fArea), h('label', { class: 'block grow' }, 'Código do ponto', fPat), h('label', { class: 'block grow' }, 'Nome', fLabel), h('button', { class: 'btn' }, icon('plus'), 'Adicionar')));
}
