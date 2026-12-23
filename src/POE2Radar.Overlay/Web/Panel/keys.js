// Browser key event -> Windows virtual-key code, and the names shown for bindings.
const CODE = { Space: 0x20, Enter: 0x0D, NumpadEnter: 0x0D, Tab: 0x09, Backspace: 0x08, Insert: 0x2D, Delete: 0x2E, Home: 0x24, End: 0x23,
  PageUp: 0x21, PageDown: 0x22, ArrowLeft: 0x25, ArrowUp: 0x26, ArrowRight: 0x27, ArrowDown: 0x28, Backquote: 0xC0, Minus: 0xBD, Equal: 0xBB,
  BracketLeft: 0xDB, BracketRight: 0xDD, Backslash: 0xDC, Semicolon: 0xBA, Quote: 0xDE, Comma: 0xBC, Period: 0xBE, Slash: 0xBF,
  NumpadMultiply: 0x6A, NumpadAdd: 0x6B, NumpadSubtract: 0x6D, NumpadDecimal: 0x6E, NumpadDivide: 0x6F, Pause: 0x13, ScrollLock: 0x91 };
const NAME = { 0x08: 'Backspace', 0x09: 'Tab', 0x0D: 'Enter', 0x13: 'Pause', 0x20: 'Espaço', 0x21: 'PageUp', 0x22: 'PageDown', 0x23: 'End',
  0x24: 'Home', 0x25: 'Esquerda', 0x26: 'Cima', 0x27: 'Direita', 0x28: 'Baixo', 0x2D: 'Insert', 0x2E: 'Delete', 0x91: 'ScrollLock', 0xC0: '`',
  0xBD: '-', 0xBB: '=', 0xDB: '[', 0xDD: ']', 0xDC: '\\', 0xBA: ';', 0xDE: "'", 0xBC: ',', 0xBE: '.', 0xBF: '/',
  0x6A: 'Num *', 0x6B: 'Num +', 0x6D: 'Num -', 0x6E: 'Num .', 0x6F: 'Num /' };

export const isModifier = e => /^(Shift|Control|Alt|Meta|OS)(Left|Right)$/.test(e.code);
export function toVk(e) {
  const c = e.code || '';
  let m;
  if ((m = /^Key([A-Z])$/.exec(c))) return m[1].charCodeAt(0);
  if ((m = /^Digit(\d)$/.exec(c))) return 0x30 + +m[1];
  if ((m = /^Numpad(\d)$/.exec(c))) return 0x60 + +m[1];
  if ((m = /^F(\d{1,2})$/.exec(c)) && +m[1] <= 24) return 0x6F + +m[1];
  return CODE[c] || e.keyCode || 0;
}
export function vkName(vk) {
  if (vk >= 0x70 && vk <= 0x87) return 'F' + (vk - 0x6F);
  if ((vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)) return String.fromCharCode(vk);
  if (vk >= 0x60 && vk <= 0x69) return 'Num ' + (vk - 0x60);
  return NAME[vk] || 'Tecla ' + vk;
}
export const comboName = b => (b.ctrl ? 'Ctrl+' : '') + (b.alt ? 'Alt+' : '') + (b.shift ? 'Shift+' : '') + vkName(b.vk);
export const sameCombo = (a, b) => a.vk === b.vk && !!a.ctrl === !!b.ctrl && !!a.alt === !!b.alt && !!a.shift === !!b.shift;

/** What the overlay's fixed keys do (codes come from /api/features). */
export const BUILTIN = { 0x75: 'Rota até o ponto mais perto', 0x76: 'Limpar as rotas', 0x77: 'Ligar e desligar o auto-flask', 0x78: 'Fechar o radar',
  0x79: 'Marcar início e fim de rota no Atlas', 0x7B: 'Abrir este painel' };
export const builtinName = b => BUILTIN[b.vk] || (/price unit/.test(b.label) ? 'Trocar a moeda dos preços' : b.label);
