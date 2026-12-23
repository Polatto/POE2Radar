import { h, icon, redraw, empty } from '../dom.js';
import { store, get, post } from '../store.js';
import { QUICK, rowOf } from '../settings.js';
import { toggle, live, onLeave } from '../controls.js';

// Same order as Skin.Routes in OverlayPen.cs: the swatch matches the line drawn in the game.
const ROUTE = ['#86bed8', '#e0b15a', '#83c995', '#e89ac0', '#f3ea7a', '#b3a1ee', '#6fd3c4', '#ee8476'];

export default function home() {
  const zone = h('div', {}), plan = h('div', {}), monos = h('div', {}), notes = h('div', {});
  live(() => {
    const s = store.state, z = store.zone;
    redraw(zone, JSON.stringify([s?.inGame, s?.areaCode, s?.areaLevel]), () => !s?.inGame
      ? empty('Você está fora de uma área. Entre em um mapa e o que o radar ler aparece aqui.')
      : [h('p', { class: 'zone' }, s.areaName || s.areaCode), h('p', { class: 'help' }, [s.areaAct ? `Ato ${s.areaAct}` : null, s.areaLevel ? `nível ${s.areaLevel}` : null].filter(Boolean).join(', '))]);
    redraw(notes, z?.notes || '', () => z?.notes?.trim() ? h('details', { class: 'notes', open: true }, h('summary', {}, h('h2', {}, 'Dicas desta área'), icon('chevron')), h('p', {}, z.notes.trim())) : null);

    const xp = s?.expeditionPlan;
    redraw(plan, JSON.stringify(xp || null), () => xp && h('section', { class: 'section' }, h('h2', {}, 'Grand Expedition'), h('p', { class: 'strong' }, xp.header || xp.phase),
      h('ul', { class: 'lines' }, (xp.remnants || []).map(r => h('li', { class: r.missed ? 'bad' : r.done ? 'done' : '' }, h('p', {}, r.tag), r.details?.length ? h('p', { class: 'help' }, r.details.join('. ')) : null)))));
    const ms = [...(s?.monoliths || [])].sort((a, b) => b.bestEx - a.bestEx);
    redraw(monos, JSON.stringify(ms), () => ms.length ? h('section', { class: 'section' }, h('h2', {}, 'Monólitos nesta área'),
      ms.map(m => h('div', { class: 'mono' + (m.collected ? ' done' : '') },
        h('p', {}, h('b', {}, m.bestEx > 0 ? `${Math.round(m.bestEx)} ex` : 'Sem preço'), ` ${m.anchor || 'Monólito'}, ${m.holes} buracos${m.collected ? ', já coletado' : ''}`),
        h('ul', {}, (m.rewards || []).filter(r => r.ex > 0 || r.pending).slice(0, 5).map(r => h('li', {}, h('span', {}, r.name + (r.count > 1 ? ` ×${r.count}` : '')), h('span', { class: 'num' }, r.ex > 0 ? `${Math.round(r.ex)} ex` : 'buscando'))))))) : null);
  });

  return h('div', { class: 'home' },
    h('div', { class: 'column' },
      h('section', { class: 'section' }, h('h2', {}, 'Onde você está'), zone), plan,
      h('section', { class: 'section' }, h('h2', {}, 'Ligar e desligar'),
        h('div', { class: 'quick' }, QUICK.map(id => { const r = rowOf(id); return h('label', { 'data-path': id }, h('span', {}, r.name), toggle(id, r.name)); }))), monos, notes),
    destinations());
}

/** Points of the current area: click one to draw a route to it in the game. */
function destinations() {
  const list = h('div', { class: 'scroll' });
  const clear = h('button', { type: 'button', class: 'btn small', onclick: () => send({ clear: true }) }, 'Limpar rotas');
  let picked = new Map(), places = [], failed = false;
  const draw = () => {
    clear.disabled = !picked.size;
    redraw(list, JSON.stringify([places, [...picked], failed]), () => {
      if (failed) return empty('Não consegui ler os pontos desta área.');
      if (!places.length) return empty('Nenhum ponto para traçar rota aqui.');
      return places.map(p => {
        const slot = picked.get(p.id), on = slot !== undefined;
        return h('button', { type: 'button', class: 'dest', 'aria-pressed': String(on), onclick: () => send({ toggle: p.id }) },
          h('span', { class: 'line', style: { '--line': on ? ROUTE[slot % ROUTE.length] : 'transparent' } }), h('span', { class: 'grow' }, p.name),
          h('span', { class: 'help' }, `${p.dist}`));
      });
    });
  };
  const send = async body => { try { const r = await post('/api/nav', body); picked = new Map(r.selected.map(x => [x.id, x.slot])); } catch { failed = true; } draw(); };
  const load = async () => {
    if (document.hidden || !store.online) return;
    try {
      const [nav, lms, ents] = await Promise.all([get('/api/nav'), get('/landmarks'), get('/entities?limit=1000')]);
      picked = new Map(nav.selected.map(x => [x.id, x.slot]));
      // Ids follow RadarApp.BuildNavTargets: "t:<tile path>@x,y" for places, "e:<id>" for entities.
      const seen = ents.filter(e => e.alive && !e.iconComplete && (e.poi || (e.category === 'Monster' && e.rarity === 'Unique')));
      places = [...lms.map(l => ({ id: `t:${l.path}@${Math.trunc(l.x)},${Math.trunc(l.y)}`, name: l.curatedName || l.name, dist: l.dist })),
        ...seen.map(e => ({ id: 'e:' + e.id, name: e.name, dist: e.dist }))]
        .sort((a, b) => picked.has(b.id) - picked.has(a.id) || a.dist - b.dist).slice(0, 60);
      failed = false;
    } catch { failed = true; }
    draw();
  };
  load();
  const t = setInterval(load, 2000);
  onLeave(() => clearInterval(t));
  return h('aside', { class: 'side-list' }, h('div', { class: 'list-head' }, h('h2', {}, 'Traçar rota até'), clear),
    h('p', { class: 'help' }, 'Clique para o radar desenhar o caminho no jogo. O número é a distância.'), list);
}
