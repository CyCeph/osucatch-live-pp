// What the layout editor changes about a part: used by both overlay pages.
// OBS 30 and older have a browser from 2022 (Chromium 103), so the overlay pages do without color-mix(), :has() and unprefixed masks.

// Puts a part where the layout editor left it; without a place it stays where the stylesheet has it.
function place(el, p) {
  Object.assign(el.style, p
    ? { width: p.width ? `${p.width}px` : '', left: `${p.x}px`, right: 'auto', top: p.bottom ? 'auto' : `${p.y}px`, bottom: p.bottom ? `${p.y}px` : 'auto', transform: `scale(${p.scale})`, transformOrigin: p.bottom ? '0 100%' : '0 0' }
    : { width: '', left: '', right: '', top: '', bottom: '', transform: '', transformOrigin: '' });
}

const rgba = (hex, percent) => `rgba(${[1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16)).join(', ')}, ${percent / 100})`;
const fontStack = font => font ? `${JSON.stringify(font)}, "Segoe UI", sans-serif` : '';
const themeLook = st => st.theme === 'track' ? { text: '#ffffff', background: '#1a1a1d' } : { text: '#f4f5f7', background: '#0e0f14' };

// A part's own colours, opacity and font. Whatever it doesn't have comes from the app's settings.
function dress(el, look, st) {
  look ??= {};
  const set = (name, value) => value ? el.style.setProperty(name, value) : el.style.removeProperty(name);
  set('--accent', look.accent);
  set('--accent-dim', look.accent && rgba(look.accent, 22));
  set('--accent-row', look.accent && rgba(look.accent, 28));
  set('--text', look.text);
  set('--muted', look.text && rgba(look.text, 65));
  set('--future', look.text && rgba(look.text, 16));
  set('--number', look.number);
  set('--own-row', look.background && rgba(look.background, 94));
  set('--panel', (look.background || look.backgroundOpacity != null) && rgba(look.background ?? themeLook(st).background, look.backgroundOpacity ?? st.backgroundOpacity));
  // Red and green that still read on a light background.
  const [r, g, b] = [1, 3, 5].map(i => parseInt((look.background ?? '#000000').slice(i, i + 2), 16));
  const light = 0.3 * r + 0.59 * g + 0.11 * b > 140;
  set('--miss', light && '#c8182c');
  set('--my-miss', light && '#c8182c');
  set('--good', light && '#14783a');
  set('--opacity', look.opacity != null && String(look.opacity / 100));
  el.style.color = look.text ?? '';
  el.dataset.align = look.align ?? 'left';
  el.style.fontFamily = fontStack(look.font);
  // Around the text, for parts without a background. The time's ring and bar aren't text, so they get it as a filter.
  const wide = look.outline ?? 0, colour = look.outlineColor ?? '#000000';
  const around = [...Array(16)].map((_, i) => [Math.cos(i * Math.PI / 8) * wide, Math.sin(i * Math.PI / 8) * wide].map(n => `${n.toFixed(2)}px`).join(' '));
  el.style.textShadow = wide ? around.map(at => `${at} 0 ${colour}`).join(', ') : '';
  set('--outline', wide && ['1px 0', '-1px 0', '0 1px', '0 -1px'].map(at => `drop-shadow(${at.replace('1', wide * 0.8)} 0 ${colour})`).join(' '));
}
