import { h, toast, icon } from '../dom.js';
import { store, get, post } from '../store.js';
import { live, onLeave } from '../controls.js';

const mb = n => n < 1048576 ? `${Math.round(n / 1024)} KB` : `${(n / 1048576).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} MB`;

export default function diagnostics() {
  const file = h('p', { class: 'help path' }), about = h('p', { class: 'help' });
  const show = st => { file.textContent = st?.logPath ? `${st.logPath} (${mb(st.logBytes)} de ${mb(st.logCapBytes)})` : 'O registro em arquivo não está disponível.'; };
  const load = () => document.hidden || get('/api/diag/status').then(show, () => {});
  load(); const t = setInterval(load, 5000); onLeave(() => clearInterval(t));
  live(() => {
    const s = store.state;
    about.textContent = [store.version && `Versão ${store.version.current}`, s?.fps > 0 && `${Math.round(s.fps)} quadros por segundo`, s?.renderMs > 0 && `${s.renderMs.toFixed(1)} ms por quadro`].filter(Boolean).join(', ') || 'Sem dados ainda.';
  });
  const act = async (b, job, done) => { b.disabled = true; try { const r = await job(); show(r.status); toast(done); } catch (e) { toast(`Não deu certo: ${e.message}`); } finally { b.disabled = false; } };
  const note = h('textarea', { id: 'note', rows: '3', maxlength: '2000', placeholder: 'O ícone do boss sumiu depois que troquei de área' });
  const add = h('button', { type: 'button', class: 'btn', onclick: () => { const text = note.value.trim(); if (!text) { note.focus(); return; } act(add, async () => { const r = await post('/api/diag/note', { text }); note.value = ''; return r; }, 'Anotado no registro.'); } }, 'Anotar');
  const snap = h('button', { type: 'button', class: 'btn', onclick: () => act(snap, () => post('/api/diag/snapshot', {}), 'Foto do estado salva.') }, icon('camera'), 'Tirar foto do estado');
  const quit = h('button', { type: 'button', class: 'btn danger', onclick: () => window.chrome?.webview ? window.chrome.webview.postMessage('quit') : toast('No navegador, feche pelo F9 dentro do jogo.') }, icon('power'), 'Fechar o radar');
  return h('div', { class: 'column' },
    h('section', { class: 'section' }, h('h2', {}, 'Relatar um problema'),
      h('ol', { class: 'steps' },
        h('li', {}, h('label', { for: 'note' }, 'Escreva o que você está vendo'), note, add),
        h('li', {}, h('p', {}, 'No momento do problema, guarde como o radar está'), snap),
        h('li', {}, h('p', {}, 'Baixe o arquivo e mande para o Marcos'), h('a', { class: 'btn primary', href: '/api/diag/export', download: '' }, icon('download'), 'Baixar relatório'),
          h('p', { class: 'help' }, 'Seu usuário do Windows, o nome do PC, o do personagem e e-mails saem apagados do arquivo.')))),
    h('section', { class: 'section' }, h('h2', {}, 'Registro desta sessão'), file, about),
    h('section', { class: 'section' }, h('h2', {}, 'Programa'), h('div', { class: 'toolbar' }, quit, h('a', { class: 'btn', href: '/classic' }, 'Abrir o painel antigo'))));
}
