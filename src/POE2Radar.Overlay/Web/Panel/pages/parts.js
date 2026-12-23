import { h } from '../dom.js';
import { store, get } from '../store.js';
import { HP_BARS } from '../settings.js';
import { toggle, number, color, live, onLeave } from '../controls.js';

/** One line per rarity: on/off, width, border. */
export function hpBars() {
  return h('div', { class: 'grid-table bars', role: 'table', 'aria-label': 'Barra de vida por raridade' },
    h('div', { role: 'row', class: 'head' }, ['Raridade', 'Mostrar', 'Largura', 'Borda', 'Cor'].map(t => h('span', { role: 'columnheader' }, t))),
    HP_BARS.map(b => h('div', { role: 'row', 'data-path': b.path },
      h('span', { role: 'cell', class: b.css }, b.rarity),
      h('span', { role: 'cell' }, toggle(b.path, b.name)),
      h('span', { role: 'cell' }, number(b.width, { min: 4, max: 400, unit: 'px', label: `Largura da barra: ${b.rarity}` })),
      h('span', { role: 'cell' }, number(b.border, { min: 0, max: 20, step: 0.5, unit: 'px', label: `Borda da barra: ${b.rarity}` })),
      h('span', { role: 'cell' }, color(b.color, `Cor da borda: ${b.rarity}`)))));
}

/** Where the prices come from and whether they have loaded. */
export function prices() {
  const chaos = d => d.exPerChaos > 0 && d.exPerChaos !== 1 ? ` ou ${(d.exPerDivine / d.exPerChaos).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} chaos` : '';   // 1 = no rate yet
  const p = h('p', { class: 'status-line', role: 'status' }, 'Lendo os preços');
  const load = async () => {
    if (document.hidden) return;
    try {
      const d = await get('/api/prices');
      store.league = d.league || '';
      p.dataset.on = d.loaded ? 'yes' : 'idle';
      p.textContent = d.loaded ? `${d.count.toLocaleString('pt-BR')} preços da liga ${d.league}${d.exPerDivine > 0 ? `. 1 divine vale ${Math.round(d.exPerDivine).toLocaleString('pt-BR')} ex${chaos(d)}` : ''}`
        : 'Os preços ainda não carregaram. Eles vêm do poe.ninja depois que você entra no jogo.';
    } catch { p.dataset.on = 'off'; p.textContent = 'Sem resposta do radar.'; }
  };
  load();
  const t = setInterval(load, 3000);
  onLeave(() => clearInterval(t));
  live(() => {});
  return p;
}
