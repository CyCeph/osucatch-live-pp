// The layout editor (/leaderboard?edit): the real overlay on a 1920x1080 screen, with a frame over each part
// to drag and resize. Every change goes to the app, which saves it and sends it on to OBS.
// Runs after leaderboard.html's own script and uses its variables.
(() => {
const W = 1920, H = 1080, SIDE = 290, SNAP = 10;
const parts = {
  player: { name: 'Player card', about: 'Picture, flag and ranks', el: () => $('player') },
  board: { name: 'Leaderboard', about: "The map's top 100", el: () => $('board'), choice: ['sort', { pp: 'Sorted by pp', score: 'Sorted by score' }] },
  card: { name: 'PP card', about: 'Click what you want on it:', el: () => card.contentDocument?.getElementById('card'),
    pieces: { title: 'Title', graph: 'Graph', pp: 'PP', fc: 'If FC', stars: 'Stars', acc: 'Accuracy', misses: 'Misses', combo: 'Combo' } },
  counter: { name: 'PP counter', about: 'Only the pp, in a small box', el: () => $('counter'), choice: ['counterStyle', { pp: 'Only pp', fc: 'pp / if FC' }] },
  score: { name: 'Score', about: "For when osu!'s is hidden", el: () => $('score') },
  combo: { name: 'Combo', about: "Now, map and your best", el: () => $('combo') },
  info: { name: 'Map info', about: 'Song, mapper, difficulty, mods', el: () => $('info') },
  time: { name: 'Time', about: 'How far into the map', el: () => $('time'), choice: ['timeStyle', { ring: 'Ring', bar: 'Bar' }] },
};

document.title = 'Edit layout: osu!catch Live PP';
document.documentElement.classList.add('editing');
const style = document.createElement('style');
style.textContent = `
  html.editing { width: 100vw; height: 100vh; background: #101218; }
  html.editing body { position: absolute; left: 0; top: 0; transform-origin: 0 0; background: #363b4a; }
  html.editing iframe { pointer-events: none; } /* or it takes the mouse when a drag leaves its frame */
  #bar { position: fixed; inset: 0 auto 0 0; width: ${SIDE}px; padding: 18px 16px 16px; display: flex; flex-direction: column; gap: 4px; overflow-y: auto;
    background: #1b1d25; color: #f4f5f7; font: 14px "Segoe UI", system-ui, sans-serif; z-index: 9; }
  #bar h1 { font-size: 16px; font-weight: 600; margin-bottom: 6px; }
  #bar .part { display: grid; grid-template-columns: 1fr auto; align-items: center; gap: 0 8px; padding: 7px 0; }
  #bar label { display: grid; grid-template-columns: 18px 1fr; column-gap: 10px; align-items: center; cursor: pointer; }
  #bar label small { grid-column: 2; font-size: 12.5px; color: #b4b9c4; }
  #bar input { width: 18px; height: 18px; accent-color: var(--accent); }
  #bar button, #bar select { font: inherit; color: inherit; background: #2b2e39; border: 1px solid #4a4e5c; border-radius: 6px; padding: 6px 10px; cursor: pointer; }
  #bar .part button { padding: 4px 10px; font-size: 13px; }
  #bar .part select { grid-column: 1 / -1; margin: 6px 0 0 28px; padding: 4px 6px; }
  #bar .pieces { grid-column: 1 / -1; display: flex; flex-wrap: wrap; gap: 6px; margin: 8px 0 0 28px; }
  #bar .pieces button { padding: 3px 10px; border-radius: 14px; background: none; color: #b4b9c4; }
  #bar .pieces [aria-pressed=true] { background: #383c49; border-color: var(--accent); color: #f4f5f7; }
  #bar .unticked button, #bar .unticked select, #bar .unticked .pieces { display: none; }
  #bar button:hover:not(:disabled) { background: #383c49; }
  #bar button:disabled { opacity: 0.45; cursor: default; }
  #bar .actions { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; margin-top: auto; padding-top: 14px; }
  #bar :focus-visible, .frame:focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
  #help { color: #b4b9c4; font-size: 13px; line-height: 1.45; margin-top: 12px; min-height: 5.8em; overflow-wrap: anywhere; }
  #help.bad { color: #ff8793; }
  .guide { position: absolute; border: 2px dashed rgba(255, 255, 255, 0.2); color: rgba(255, 255, 255, 0.6); font: 20px "Segoe UI", sans-serif; display: grid; place-items: center; }
  .frame { position: absolute; border: 2px solid transparent; border-radius: 12px; cursor: move; touch-action: none; z-index: 5; outline-offset: 2px; }
  .frame:hover, .frame:focus, .frame.held { border-color: var(--accent); }
  .frame span { position: absolute; left: 0; bottom: 100%; margin-bottom: 4px; padding: 3px 10px; border-radius: 6px; background: #1b1d25; color: #f4f5f7; font: 600 18px "Segoe UI", sans-serif; white-space: nowrap; opacity: 0; }
  .frame.low span { bottom: auto; top: 4px; left: 4px; }
  .frame:hover span, .frame:focus span, .frame.held span { opacity: 1; }
  .frame i { position: absolute; width: 22px; height: 22px; border-radius: 50%; background: var(--accent); border: 3px solid #14161d; opacity: 0; }
  .frame:hover i, .frame:focus i, .frame.held i { opacity: 1; }
  .frame i[data-x="-1"] { left: -11px; } .frame i[data-x="1"] { right: -11px; }
  .frame i[data-y="-1"] { top: -11px; } .frame i[data-y="1"] { bottom: -11px; }
  .frame.flat i[data-x="0"] { display: none; }
  .frame.round i[data-y="0"] { display: none; }
  .frame i[data-y="0"] { top: calc(50% - 22px); width: 14px; height: 44px; border-radius: 7px; cursor: ew-resize; }
  .frame i[data-y="0"][data-x="-1"] { left: -8px; } .frame i[data-y="0"][data-x="1"] { right: -8px; }
  .frame i[data-x="0"] { left: calc(50% - 22px); width: 44px; height: 14px; border-radius: 7px; cursor: ns-resize; }
  .frame i[data-x="0"][data-y="-1"] { top: -8px; } .frame i[data-x="0"][data-y="1"] { bottom: -8px; }
  .frame i[data-x="1"][data-y="1"], .frame i[data-x="-1"][data-y="-1"] { cursor: nwse-resize; }
  .frame i[data-x="-1"][data-y="1"], .frame i[data-x="1"][data-y="-1"] { cursor: nesw-resize; }
  #panel { position: fixed; width: 350px; padding: 14px 16px 16px; border-radius: 12px; background: #1b1d25; border: 1px solid #4a4e5c; color: #f4f5f7; font: 14px "Segoe UI", system-ui, sans-serif; z-index: 10; box-shadow: 0 10px 30px rgba(0, 0, 0, 0.5); }
  #panel[hidden] { display: none; }
  #panel header { display: flex; justify-content: space-between; align-items: center; font-weight: 600; font-size: 15px; margin-bottom: 4px; }
  #panel p { color: #b4b9c4; font-size: 13px; line-height: 1.4; margin-bottom: 10px; }
  #panel .set { display: grid; grid-template-columns: 1fr 120px 28px; align-items: center; gap: 8px; min-height: 34px; }
  #panel input, #panel select { width: 100%; accent-color: var(--accent); }
  #panel input[type=color] { height: 26px; padding: 0; border: 1px solid #4a4e5c; border-radius: 6px; background: none; cursor: pointer; }
  #panel select { font: inherit; color: inherit; background: #2b2e39; border: 1px solid #4a4e5c; border-radius: 6px; padding: 4px; }
  #panel button { font: inherit; color: inherit; background: #2b2e39; border: 1px solid #4a4e5c; border-radius: 6px; height: 28px; min-width: 28px; cursor: pointer; }
  #panel button:hover { background: #383c49; }
  #panel .aligns { grid-column: 2 / -1; display: flex; gap: 4px; }
  #panel .aligns button { flex: 1; padding: 0 4px; font-size: 13px; }
  #panel .aligns [aria-pressed=true] { background: #383c49; border-color: var(--accent); }
  #panel .all { width: 100%; margin-top: 10px; }
  #panel :focus-visible { outline: 3px solid var(--accent); outline-offset: 2px; }
  .snap { position: absolute; background: var(--accent); z-index: 4; opacity: 0.7; }
`;
document.head.append(style);

// What osu! itself draws, so nothing ends up over it by accident.
for (const [text, x, y, w, h] of [['', 384, 0, 1152, H], ['Score', 1560, 4, 352, 112], ['Health bar in some skins', 4, 4, 936, 44], ['Chat buttons', 1650, 1016, 266, 60], ['Keys', 1850, 460, 68, 266]]) {
  const g = document.createElement('div');
  g.className = 'guide';
  g.textContent = text;
  g.style.cssText = `left:${x}px;top:${y}px;width:${w}px;height:${h}px`;
  document.body.prepend(g);
}

const bar = document.createElement('div');
bar.id = 'bar';
bar.innerHTML = '<h1>On screen</h1>' + Object.entries(parts).map(([id, p]) => `<div class="part"><label><input type="checkbox" data-part="${id}"><span>${p.name}</span><small>${p.about}</small></label><button data-style="${id}" aria-label="${p.name}: colours, font and alignment">Style</button>`
  + (p.choice ? `<select data-choice="${p.choice[0]}" aria-label="${p.name}: how">${Object.entries(p.choice[1]).map(([v, name]) => `<option value="${v}">${name}</option>`).join('')}</select>` : '') + (p.pieces ? `<div class="pieces" role="group" aria-label="On the ${p.name}">${Object.entries(p.pieces).map(([piece, name]) => `<button data-piece="${piece}">${name}</button>`).join('')}</div>` : '') + '</div>').join('')
  + '<div class="actions"><button id="undo" disabled>Undo</button><button id="reset">Reset all</button><button id="backup">Save backup</button><button id="restore">Load backup</button></div><input type="file" id="file" accept=".json" hidden><p id="help" role="status"></p>';
document.documentElement.append(bar);
const HELP = 'Drag to move, a corner to scale, a side to stretch. Saved as you go.';

let zoom = 1, held = null;
let open = null, styling = null; // the part whose style panel is open; the layout from before a style change that's still going on
dragging = () => held !== null || styling !== null;
const history = [];
const clone = () => JSON.parse(JSON.stringify(current()));
// Every part's place, with the standard one filled in for parts that were never moved.
const current = () => Object.fromEntries(Object.keys(parts).map(id => [id, { ...(places?.[id] ?? standard[id]), show: shows(id) }]));
const shows = id => id in toggles ? toggles[id] : places?.[id]?.show !== false;
// Where the parts are without a saved layout. The pp card's size setting still counts there.
const standard = { player: { x: 12, y: 54, scale: 1, bottom: false }, board: { x: 12, y: 180, scale: 1, bottom: false },
  get card() { const scale = (settings?.scalePercent ?? 100) / 100; return { x: Math.round(W - 12 - 328 * scale), y: 72, scale, bottom: true }; },
  combo: { x: 12, y: 838, scale: 1, bottom: false }, time: { x: 12, y: 898, scale: 1, bottom: false }, counter: { x: 12, y: 1012, scale: 1, bottom: false },
  score: { x: 1580, y: 12, scale: 1, bottom: false }, info: { x: 1580, y: 132, scale: 1, bottom: false } };

const showing = () => ({ showPlayer: toggles.player, showCombo: toggles.combo, showTime: toggles.time, showCounter: toggles.counter, showScore: toggles.score, showInfo: toggles.info, timeStyle: toggles.timeStyle, counterStyle: toggles.counterStyle, sort: toggles.sort });
// The sides that stretch a part, besides the corners that scale it: only where there's something to fill the room with.
const stretches = { player: 'x', board: 'xy', card: 'xy', combo: 'x', counter: 'x', score: 'x', info: 'x', get time() { return toggles.timeStyle === 'bar' ? 'x' : ''; } };

function save(next, remember = true) {
  if (remember) history.push({ places: places && JSON.parse(JSON.stringify(places)), toggles });
  $('undo').disabled = history.length === 0;
  applyLayout(next);
  if (socket?.readyState !== 1) return;
  socket.send(JSON.stringify({ type: 'layout', layout: next, ...showing() }));
}

const frames = {};
for (const [id, p] of Object.entries(parts)) {
  const f = frames[id] = document.createElement('div');
  f.className = 'frame';
  f.tabIndex = 0;
  f.setAttribute('role', 'group');
  f.setAttribute('aria-label', `${p.name}: arrow keys move it, with Ctrl they stretch it, plus and minus scale it, Enter opens its style`);
  f.innerHTML = `<span>${p.name}</span>` + [-1, 0, 1].flatMap(y => [-1, 0, 1].map(x => x && y || x && (id === 'time' || stretches[id].includes('x')) || y && stretches[id].includes('y') ? `<i data-x="${x}" data-y="${y}"></i>` : '')).join('');
  document.body.append(f);
  f.onpointerdown = e => {
    if (e.button !== 0) return;
    f.setPointerCapture(e.pointerId);
    const box = size(id);
    held = { id, before: { places: places && clone(), toggles }, handle: e.target.tagName === 'I' ? [+e.target.dataset.x, +e.target.dataset.y] : null, width: width(id), height: height(id), x: e.clientX, y: e.clientY, box, scale: current()[id].scale, moved: false };
    f.classList.add('held');
  };
  // On the window: the mouse often leaves the frame while dragging, and can be let go outside the page.
  const move = e => {
    if (held?.id !== id) return;
    const dx = (e.clientX - held.x) / zoom, dy = (e.clientY - held.y) / zoom, b = held.box;
    if (!held.moved && Math.hypot(dx, dy) < 2) return;
    held.moved = true;
    if (held.handle) {
      // The opposite corner or side stays where it is.
      const [hx, hy] = held.handle, roomX = hx < 0 ? b.x + b.w : W - b.x, roomY = hy < 0 ? b.y + b.h : H - b.y;
      if (hx && hy) {
        const k = 1 + (hx * dx * b.w + hy * dy * b.h) / (b.w * b.w + b.h * b.h); // how far along the diagonal
        const most = Math.min(roomX / b.w, roomY / b.h, 3 / held.scale);
        put(id, b.x, b.y, { scale: held.scale * Math.max(0.4 / held.scale, Math.min(most, k)) }, held);
      } else if (hx) {
        const edge = (hx < 0 ? b.x : b.x + b.w) + dx, to = e.altKey ? edge : snap(id, edge, NaN, 0, 0)[0];
        put(id, b.x, b.y, { width: Math.min(roomX, hx < 0 ? b.x + b.w - to : to - b.x) / held.scale }, held);
      } else {
        const unit = id === 'board' ? 74 : 1;
        put(id, b.x, b.y, { height: held.height + Math.min(roomY - b.h, hy * dy) / held.scale / unit }, held);
      }
    } else {
      const [x, y] = e.altKey ? [b.x + dx, b.y + dy] : snap(id, b.x + dx, b.y + dy, b.w, b.h);
      put(id, x, y);
    }
  };
  const drop = e => {
    if (held?.id !== id) return;
    if (e.type === 'pointerup') move(e);
    if (held.moved) { history.push(held.before); save(current(), false); }
    else if (e.type === 'pointerup' && !held.handle) openPanel(id);
    held = null;
    f.classList.remove('held');
    lines([]);
  };
  addEventListener('pointermove', move);
  addEventListener('pointerup', drop);
  addEventListener('pointercancel', drop);
  f.onkeydown = e => {
    const step = e.shiftKey ? 10 : 1, box = size(id), scale = current()[id].scale;
    if (e.key === 'Enter') { e.preventDefault(); openPanel(id); panel.querySelector('input, [data-align]').focus(); return; }
    const by = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] }[e.key];
    if (!by && !'+-='.includes(e.key)) return;
    e.preventDefault();
    const before = { places: places && clone(), toggles };
    const from = { box, handle: [1, 1] };
    if (by && e.ctrlKey) {
      if (!stretches[id].includes(by[0] ? 'x' : 'y')) return;
      if (by[0]) put(id, box.x, box.y, { width: width(id) + by[0] }, from);
      else put(id, box.x, box.y, { height: height(id) + (id === 'board' ? Math.sign(by[1]) : by[1]) }, from);
    } else if (by) put(id, box.x + by[0], box.y + by[1]);
    else put(id, box.x, box.y, { scale: Math.max(0.4, Math.min(3, scale + (e.key === '-' ? -0.05 : 0.05))) }, from);
    history.push(before);
    save(current(), false);
  };
}

// Before scaling. Narrower than this, the numbers no longer fit.
const least = { player: 260, board: 328, card: 240, combo: 290, time: 200, counter: 130, score: 200, info: 220 };
const width = id => current()[id].width ?? (parts[id].el()?.offsetWidth || 328);
const height = id => current()[id].height ?? (id === 'board' ? 8 : 76);

// The part's box on the 1920x1080 screen. The pp card lives in its own page, which isn't zoomed.
function size(id) {
  const el = parts[id].el();
  if (!el) return { x: 0, y: 0, w: 0, h: 0 };
  const r = el.getBoundingClientRect();
  if (id === 'card') return { x: r.left, y: r.top, w: r.width, h: r.height };
  const o = document.body.getBoundingClientRect();
  return { x: (r.left - o.left) / zoom, y: (r.top - o.top) / zoom, w: r.width / zoom, h: r.height / zoom };
}

// Parts in the lower half hang from their bottom edge, so the pp card grows upwards when more of it is shown.
// The leaderboard always hangs from its top: it gets a little taller below the top 100. So does the time: its bar is flatter than its ring.
// With `from`, the part changes size and the corner or side opposite the dragged one stays put.
function put(id, x, y, change = {}, from = null) {
  const p = { ...current()[id], ...change, show: true };
  p.scale = Math.round(p.scale * 1000) / 1000;
  if (change.width != null) p.width = Math.round(Math.max(least[id], change.width));
  if (change.height != null) p.height = id === 'board' ? Math.max(3, Math.min(14, Math.round(change.height))) : change.height < 16 ? 0 : Math.round(change.height);
  if (from) applyLayout({ ...current(), [id]: p });
  const { w, h } = size(id);
  if (from?.handle[0] < 0) x = from.box.x + from.box.w - w;
  // A card hanging from its bottom edge stays on it when another width changes its height.
  if (from && (from.handle[1] < 0 || from.handle[1] === 0 && p.bottom)) y = from.box.y + from.box.h - h;
  x = Math.max(0, Math.min(W - w, x));
  y = Math.max(0, Math.min(H - h, y));
  const bottom = id !== 'board' && id !== 'time' && y + h / 2 > H / 2;
  applyLayout({ ...current(), [id]: { ...p, x: Math.round(x), y: Math.round(bottom ? H - y - h : y), bottom } });
}

function snap(id, x, y, w, h) {
  const others = Object.keys(parts).filter(o => o !== id && shows(o)).map(size);
  const nearest = (start, length, stops) => {
    let best = null;
    for (const stop of stops) for (const edge of [0, length / 2, length]) {
      const d = stop - (start + edge);
      if (Math.abs(d) <= SNAP && (!best || Math.abs(d) < Math.abs(best.d))) best = { d, stop };
    }
    return best;
  };
  const sx = nearest(x, w, [12, W / 2, W - 12, ...others.flatMap(o => [o.x, o.x + o.w])]);
  const sy = nearest(y, h, [12, H / 2, H - 12, ...others.flatMap(o => [o.y, o.y + o.h])]);
  lines([sx && `left:${sx.stop}px;top:0;width:2px;height:${H}px`, sy && `left:0;top:${sy.stop}px;width:${W}px;height:2px`].filter(Boolean));
  return [x + (sx?.d ?? 0), y + (sy?.d ?? 0)];
}

function lines(list) {
  document.querySelectorAll('.snap').forEach(l => l.remove());
  for (const css of list) {
    const l = document.createElement('div');
    l.className = 'snap';
    l.style.cssText = css;
    document.body.append(l);
  }
}

bar.addEventListener('change', e => {
  const { part: id, choice } = e.target.dataset;
  if (choice) {
    history.push({ places: places && clone(), toggles });
    toggles = { ...toggles, [choice]: e.target.value };
    return save(places, false);
  }
  if (!id) return;
  const before = { places: places && clone(), toggles };
  const next = { ...current(), [id]: { ...current()[id], show: e.target.checked } };
  if (id in toggles) toggles = { ...toggles, [id]: e.target.checked };
  history.push(before);
  save(next, false);
});
$('reset').onclick = () => { const before = { places: places && clone(), toggles }; toggles = { ...toggles, player: true }; history.push(before); save(null, false); };
const undo = () => {
  const last = history.pop();
  if (!last) return;
  toggles = last.toggles;
  save(last.places, false);
};
$('undo').onclick = undo;
addEventListener('keydown', e => { if (e.ctrlKey && e.key.toLowerCase() === 'z') { e.preventDefault(); undo(); } });

bar.addEventListener('click', e => {
  const piece = e.target.dataset.piece;
  if (piece) {
    const was = card.contentWindow.hiddenPieces(places?.card), hide = was.includes(piece) ? was.filter(p => p !== piece) : [...was, piece];
    if (hide.length === Object.keys(parts.card.pieces).length) return tell('Untick PP card to hide all of it.');
    history.push({ places: places && clone(), toggles });
    return save({ ...current(), card: { ...current().card, hide } }, false);
  }
  const id = e.target.dataset.style;
  if (!id) return;
  if (open === id) return closePanel();
  openPanel(id);
  panel.querySelector('input, [data-align]').focus();
});

// The style panel: a part's own colours, opacity and font. Whatever isn't set follows the app's settings.
const panel = document.createElement('div');
panel.id = 'panel';
panel.hidden = true;
panel.setAttribute('role', 'dialog');
document.documentElement.append(panel);
let fonts = [];
fetch('/fonts.json').then(r => r.json()).then(list => { fonts = list; });
const look = id => places?.[id]?.look ?? {};
const aligns = ['player', 'counter', 'score', 'combo', 'info']; // the parts with loose text in a box
const sets = [
  ['align', 'Align text', 'align', () => 'left'],
  ['accent', 'Accent colour', 'color', () => settings.accent],
  ['number', 'PP number', 'color', id => look(id).text ?? themeLook(settings).text],
  ['text', 'Text', 'color', () => themeLook(settings).text],
  ['background', 'Background', 'color', () => themeLook(settings).background],
  ['backgroundOpacity', 'Background opacity', 'range', () => settings.backgroundOpacity, { min: 0, max: 100, step: 5, unit: '%' }],
  ['opacity', 'Opacity of everything', 'range', () => 100, { min: 10, max: 100, step: 5, unit: '%' }],
  ['outline', 'Text outline', 'range', () => 0, { min: 0, max: 5, step: 1, unit: 'px' }],
  ['outlineColor', 'Outline colour', 'color', () => '#000000'],
  ['font', 'Font', 'font', () => ''],
];

function openPanel(id) {
  open = id;
  panel.setAttribute('aria-label', `${parts[id].name} style`);
  panel.innerHTML = `<header>${parts[id].name}<button data-close aria-label="Close">&#10005;</button></header><p>What you don't change here follows the app's Settings tab.</p>`
    + sets.filter(([key]) => key === 'align' ? aligns.includes(id) : id === 'board' || id === 'card' || key !== 'accent' && (key !== 'number' || id === 'counter')).map(([key, name, type, , range]) => type === 'align' ? `<div class="set"><span>${name}</span><div class="aligns" role="group" aria-label="${name}">${['Left', 'Center', 'Right'].map(a => `<button data-align="${a.toLowerCase()}">${a}</button>`).join('')}</div></div>` : `<div class="set"><label for="s-${key}">${name}</label>`
      + (type === 'font' ? `<select id="s-${key}" data-key="${key}"></select>` : `<input id="s-${key}" data-key="${key}" type="${type}"${type === 'range' ? ` min="${range.min}" max="${range.max}" step="${range.step}"` : ''}>`)
      + `<button data-clear="${key}" title="Back to the app's setting" aria-label="${name}: back to the app's setting">&#8634;</button></div>`).join('')
    + '<button class="all" data-clear="">Clear this style</button>';
  const select = panel.querySelector('select');
  select.append(new Option('Same as Settings', ''), ...[...new Set([...fonts, look(id).font].filter(Boolean))].map(f => new Option(f, f)));
  panel.hidden = false;
  showStyle();
}

function closePanel() {
  if (!open) return;
  if (styling) finishStyle();
  if (panel.contains(document.activeElement)) frames[open].focus();
  open = null;
  panel.hidden = true;
}

// The panel follows the layout, also after Undo. It sits beside its part, on the side with more room.
function showStyle() {
  if (!settings) return;
  for (const b of panel.querySelectorAll('[data-align]')) b.setAttribute('aria-pressed', b.dataset.align === (look(open).align ?? 'left'));
  for (const [key, name, , fallback, range] of sets) {
    const input = panel.querySelector(`[data-key=${key}]`);
    if (!input) continue;
    const own = look(open)[key], value = String(own ?? fallback(open));
    if (input.value !== value) input.value = value;
    if (input.type === 'range') setText(panel.querySelector(`[for=s-${key}]`), `${name} ${value}${range.unit}`);
    panel.querySelector(`[data-clear=${key}]`).style.visibility = own == null ? 'hidden' : '';
  }
  panel.querySelector('.all').style.visibility = Object.values(look(open)).some(v => v != null) ? '' : 'hidden';
  const r = frames[open].getBoundingClientRect(), w = panel.offsetWidth, h = panel.offsetHeight;
  const left = innerWidth - r.right > r.left - SIDE ? r.right + 20 : r.left - 20 - w;
  panel.style.left = `${Math.max(SIDE + 8, Math.min(innerWidth - w - 8, left))}px`;
  panel.style.top = `${Math.max(8, Math.min(innerHeight - h - 8, r.top))}px`;
}

function setStyle(change) {
  if (change?.outlineColor && !look(open).outline) change = { ...change, outline: 2 }; // a colour alone wouldn't show
  styling ??= { places: places && clone(), toggles };
  const next = change && Object.fromEntries(Object.entries({ ...look(open), ...change }).filter(([, v]) => v != null && v !== ''));
  applyLayout({ ...current(), [open]: { ...current()[open], look: next && Object.keys(next).length ? next : null } });
}
function finishStyle() {
  history.push(styling);
  styling = null;
  save(current(), false);
}
panel.oninput = e => setStyle({ [e.target.dataset.key]: e.target.type === 'range' ? +e.target.value : e.target.value });
panel.onchange = () => { if (styling) finishStyle(); };
panel.onclick = e => {
  const b = e.target.closest('button');
  if (!b) return;
  if (b.dataset.close != null) return closePanel();
  if (b.dataset.align) setStyle({ align: b.dataset.align === 'left' ? null : b.dataset.align });
  else setStyle(b.dataset.clear ? { [b.dataset.clear]: null } : null);
  finishStyle();
};
document.body.addEventListener('pointerdown', e => { if (!e.target.closest('.frame')) closePanel(); });
addEventListener('keydown', e => { if (e.key === 'Escape') closePanel(); });

// A backup is a small file with the whole layout: to go back to later, or to share.
let notice = null;
const tell = (text, bad = false) => { notice = { text, bad }; setTimeout(() => { if (notice?.text === text) notice = null; }, 6000); };
$('backup').onclick = () => {
  const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob([JSON.stringify({ app: 'osucatch-live-pp', layout: current(), ...showing() }, null, 2)], { type: 'application/json' }));
  a.download = `live-pp-layout-${new Date().toLocaleDateString('sv')}.json`;
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 1000);
  tell(`Saved as ${a.download} in your downloads.`);
};
$('restore').onclick = () => $('file').click();
$('file').onchange = async () => {
  const file = $('file').files[0];
  if (!file) return;
  try {
    const { layout, shown } = readBackup(await file.text());
    const before = { places: places && clone(), toggles };
    closePanel();
    toggles = shown;
    history.push(before);
    save(layout, false);
    tell(`Loaded ${file.name}. Undo brings back what you had.`);
  } catch {
    tell(`${file.name} isn't a layout backup, so nothing changed.`, true);
  }
  $('file').value = '';
};

// Only what the app accepts too (Server.readLayout), since the file can come from anyone.
function readBackup(text) {
  const b = JSON.parse(text), layout = {};
  const number = (v, min, max, fallback) => { if (v == null && fallback !== undefined) return fallback; if (typeof v !== 'number' || !(v >= min && v <= max)) throw 0; return v; };
  if (b.app !== 'osucatch-live-pp') throw 0;
  for (const id in parts) {
    if (!b.layout[id] && ['combo', 'time', 'counter', 'score', 'info'].includes(id)) continue; // a backup from before these existed
    const p = b.layout[id], l = p.look ?? {}, own = {};
    for (const key of ['accent', 'text', 'number', 'background', 'outlineColor']) if (l[key] != null) { if (!/^#[0-9a-f]{6}$/i.test(l[key])) throw 0; own[key] = l[key]; }
    for (const key of ['backgroundOpacity', 'opacity']) if (l[key] != null) own[key] = Math.round(number(l[key], 0, 100));
    if (l.outline != null) own.outline = Math.round(number(l.outline, 0, 5));
    if (['center', 'right'].includes(l.align)) own.align = l.align;
    if (l.font != null) { if (typeof l.font !== 'string' || l.font.length > 64) throw 0; own.font = l.font; }
    layout[id] = { x: number(p.x, 0, W), y: number(p.y, 0, H), scale: number(p.scale, 0.1, 5), bottom: p.bottom === true, show: p.show !== false,
      width: number(p.width, 100, 5000, null), height: number(p.height, 0, 3000, null), look: Object.keys(own).length ? own : null };
    if (id === 'card' && p.hide != null) {
      const all = Object.keys(parts.card.pieces);
      if (!Array.isArray(p.hide) || p.hide.some(h => !all.includes(h))) throw 0;
      layout[id].hide = [...new Set(p.hide)];
    }
  }
  if (layout.board.height != null) layout.board.height = Math.max(3, Math.min(14, Math.round(layout.board.height)));
  return { layout, shown: { player: b.showPlayer !== false, combo: b.showCombo === true, time: b.showTime === true, counter: b.showCounter === true, score: b.showScore === true, info: b.showInfo === true,
    timeStyle: b.timeStyle === 'bar' ? 'bar' : 'ring', counterStyle: b.counterStyle === 'fc' ? 'fc' : 'pp', sort: ['pp', 'score'].includes(b.sort) ? b.sort : toggles.sort } };
}

(function frame() {
  zoom = Math.min((innerWidth - SIDE) / W, innerHeight / H);
  document.body.style.transform = `translate(${SIDE + (innerWidth - SIDE - W * zoom) / 2}px, ${(innerHeight - H * zoom) / 2}px) scale(${zoom})`;
  for (const id in parts) {
    const b = size(id), f = frames[id], on = shows(id) && b.w > 0;
    f.style.display = on ? '' : 'none';
    f.style.left = `${b.x}px`; f.style.top = `${b.y}px`; f.style.width = `${b.w}px`; f.style.height = `${b.h}px`;
    f.classList.toggle('low', b.y < 40);
    f.classList.toggle('flat', id === 'card' && !!card.contentDocument?.getElementById('graph')?.classList.contains('off')); // no graph to stretch
    f.classList.toggle('round', id === 'time' && !stretches.time); // a ring only scales
    const tick = bar.querySelector(`[data-part=${id}]`);
    tick.checked = shows(id);
    tick.closest('.part').classList.toggle('unticked', !shows(id));
    const choice = parts[id].choice?.[0], select = choice && bar.querySelector(`[data-choice=${choice}]`);
    if (select && select.value !== toggles[choice]) select.value = toggles[choice];
  }
  if (settings) {
    const hide = card.contentWindow?.hiddenPieces?.(places?.card) ?? [];
    for (const b of bar.querySelectorAll('[data-piece]')) b.setAttribute('aria-pressed', !hide.includes(b.dataset.piece));
  }
  $('undo').disabled = history.length === 0;
  if (open && !shows(open)) closePanel();
  if (open) showStyle();
  const lost = socket?.readyState !== 1;
  setText($('help'), lost ? "The app isn't running, so changes aren't saved." : notice?.text ?? HELP);
  $('help').classList.toggle('bad', lost || !!notice?.bad);
  requestAnimationFrame(frame);
})();
})();
