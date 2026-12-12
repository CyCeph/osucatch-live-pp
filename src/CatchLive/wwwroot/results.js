// The results screen. While a play goes on this remembers how its pp grew and where the misses were;
// when osu! shows its results, it plays that back and ends on the grade.
// Runs before leaderboard.html's own script has finished, so it only touches that script's variables from functions.
const results = (() => {
  const box = document.createElement('div');
  box.id = 'results';
  box.innerHTML = `<div class="bg"></div><div class="shade"></div>
    <svg viewBox="0 0 1920 300"><defs><clipPath id="swept"><rect x="0" y="-400" width="0" height="800"/></clipPath></defs>
      <path class="rest"/><path class="area" clip-path="url(#swept)"/><g class="missed"></g><path class="climb" clip-path="url(#swept)"/><circle class="now" r="9"/></svg>
    <div class="head"><div class="song"><h1></h1><div class="sub2"></div><div class="chips"><div class="mods"></div><span class="stars"></span><span class="mode"></span></div></div>
      <div class="who"><div><b></b><div class="ranks"></div></div><div class="pic"></div></div></div>
    <div class="total"><b></b><small>pp</small><div class="letter"></div></div><div class="notes"></div><div class="plays"></div><div class="numbers"></div>`;
  document.body.append(box);
  const q = s => box.querySelector(s);
  const WIDTH = 1920, HEIGHT = 300, SWEEP = 3200, WAIT = 500;
  let enabled = false, points = [], shown = null, started = 0, curve = null, stops = [];

  // Every play's points: song time, pp and misses so far.
  function record(l) {
    if (l.status !== 'Playing' || l.ended || !l.connected) { if (l.status !== 'Playing') points = []; return; }
    const last = points.at(-1);
    if (last && l.time < last.time - 1000) points = []; // a retry
    if (!last || l.misses !== last.misses || l.time - last.time >= 250) points.push({ time: l.time, pp: l.pp, misses: l.misses });
  }

  const place = time => Math.max(0, Math.min(1, (time - map.firstObjectTime) / Math.max(1, map.lastObjectTime - map.firstObjectTime)));
  const thousands = n => Math.round(n).toLocaleString('en-US');
  const pp = n => Math.round(n) >= 100000 ? Math.round(n) : thousands(n);

  function update(l) {
    if (!enabled || !map || !l.connected || !l.ended) {
      box.classList.remove('on');
      shown = null;
      return;
    }
    const first = !shown;
    shown = l;
    fill(l);
    if (!first) return;
    draw(l);
    started = performance.now();
    box.classList.remove('done');
    box.classList.add('on');
    requestAnimationFrame(step);
  }

  function fill(l) {
    setText(q('h1'), map.title);
    setText(q('.sub2'), `${map.artist}  [${map.version}]${map.creator ? `  mapped by ${map.creator}` : ''}`);
    const mods = map.mods === 'NM' ? [] : map.mods.match(/../g);
    showMods(chips, mods);
    q('.mods').style.display = mods.length ? '' : 'none';
    setText(q('.stars'), `★ ${map.stars.toFixed(2)}`);
    setText(q('.mode'), map.rework && !map.reworkFailed ? `pp: ${map.rework}` : '');

    const info = l.playerInfo, name = info?.username || l.player || '', avatar = info?.avatarUrl || l.avatar;
    setText(q('.who b'), name);
    q('.who .pic').style.backgroundImage = avatar ? `url("${avatar}")` : '';
    setText(q('.who .pic'), avatar ? '' : name[0]?.toUpperCase() ?? '');
    const rankKey = JSON.stringify(info);
    if (q('.ranks').dataset.key !== rankKey) {
      q('.ranks').dataset.key = rankKey;
      const flag = info?.country && Object.assign(new Image(), { src: flagUrl(info.country), onerror() { this.remove(); } });
      q('.ranks').replaceChildren(...[info?.rank != null && `#${thousands(info.rank)}`, flag, info?.countryRank != null && `#${thousands(info.countryRank)}`].filter(Boolean));
    }

    const grade = liveGrade(l);
    q('.letter').className = `letter ${grade}`;
    setText(q('.letter'), gradeText[grade] ?? grade);
    // Long numbers and wide fonts shrink to stay clear of the top plays. step() puts the running number back.
    setText(q('.total b'), String(pp(l.pp)));
    q('.total').style.transform = `scale(${Math.min(1, 1000 / q('.total').offsetWidth)})`;

    // Compared with the map's scores as they were before this play.
    const scores = board.beatmapId === map.beatmapId ? board.scores : [], old = scores.find(s => same(s.username, name));
    const replay = old && old.score === l.score;
    const notes = [];
    if (l.noPp) notes.push(['', 'if this map were ranked']);
    if (l.misses > 0 && l.fcPp) notes.push([`${pp(l.fcPp)}pp`, 'with a full combo']);
    else if (map.ssPp - l.pp >= 0.5) notes.push([`${pp(map.ssPp)}pp`, 'for an SS']);
    // The board's pp is osu!'s own, so it's only compared with that.
    if (old?.pp != null && !replay && !l.noPp && l.rankPp - old.pp >= 0.5) notes.push([`+${pp(l.rankPp - old.pp)}pp`, `over ${same(name, l.localPlayer) ? 'your' : 'their'} best on this map`, 'best']);
    setNodes(q('.notes'), notes, ([value, text, kind]) => `<span class="${kind ?? ''}"><b></b> <span></span></span>`, (el, [value, text]) => { setText(el.firstChild, value); setText(el.lastChild, text); });

    const top = l.topPlays, mine = same(name, l.localPlayer);
    q('.plays').style.display = top ? '' : 'none';
    const playsKey = JSON.stringify(top);
    if (top && q('.plays').dataset.key !== playsKey) {
      q('.plays').dataset.key = playsKey;
      const title = document.createElement('h2');
      title.innerHTML = '<span></span><b></b>';
      setText(title.firstChild, mine ? 'Your top plays' : 'Their top plays');
      setText(title.lastChild, top.gain >= 0.05 ? `+${top.gain.toFixed(1)}pp to ${mine ? 'your' : 'their'} total` : '');
      q('.plays').replaceChildren(title, ...top.rows.map(r => {
        // The play that just ended is on this map; osu!'s list may not have it yet.
        const el = document.createElement('div'), p = !r.current ? r.play : { title: map.title, version: map.version, mods: map.mods };
        el.className = `play${r.current ? ' mine' : ''}`;
        el.innerHTML = '<span class="at"></span><div class="cover"></div><div class="name2"><span></span> <i></i></div><div class="mods"></div><b></b>';
        setText(el.querySelector('.at'), `#${r.position}`);
        el.querySelector('.cover').style.backgroundImage = !r.current ? `url("https://assets.ppy.sh/beatmaps/${p.setId}/covers/list.jpg")` : q('.bg').style.backgroundImage || `url("/background?${map.beatmapId}")`;
        setText(el.querySelector('.name2 span'), p.title);
        setText(el.querySelector('.name2 i'), `[${p.version}]`);
        showMods({ mods: el.querySelector('.mods') }, p.mods === 'NM' ? [] : p.mods.match(/../g) ?? []);
        setText(el.lastChild, thousands(r.pp));
        return el;
      }));
    }

    const numbers = [[`${(Math.floor(l.accuracy * 100 + 1e-6) / 100).toFixed(2)}`, 'Accuracy', '', '%'], [thousands(l.maxCombo), 'Max combo', '', ` / ${thousands(map.maxCombo)}`],
      [String(l.misses), l.misses === 1 ? 'Miss' : 'Misses', l.misses ? 'bad' : 'none', ''], [thousands(l.score), 'Score', '', '']];
    if (l.tinyMisses != null) numbers.splice(3, 0, [thousands(l.tinyMisses), l.tinyMisses === 1 ? 'Droplet missed' : 'Droplets missed', '', '']);
    if (scores.length && (!old || old.score <= l.score)) {
      const rank = 1 + scores.filter(s => s !== old && s.score > l.score).length;
      if (rank <= 100) numbers.push([`#${rank}`, "On the map's leaderboard", 'spot', '']);
    }
    setNodes(q('.numbers'), numbers, ([, , kind]) => `<div class="${kind}"><b><u></u><i></i></b><span></span></div>`, (el, [value, label, , unit]) => {
      setText(el.querySelector('u'), value); setText(el.querySelector('i'), unit); setText(el.querySelector('span'), label);
    });
    [...q('.numbers').children].forEach((el, i) => { el.style.transitionDelay = `${150 + i * 90}ms`; });
  }

  // Rebuilds a list only when its shape changes, so osu!'s final numbers don't restart anything.
  function setNodes(el, list, html, write) {
    const shape = list.map(html).join('');
    if (el.dataset.shape !== shape) { el.dataset.shape = shape; el.innerHTML = shape; }
    list.forEach((item, i) => write(el.children[i], item));
  }

  function draw(l) {
    q('.bg').style.backgroundImage = `url("/background?${map.beatmapId}-${Date.now()}")`;
    // The strain graph along the bottom, like the pp card's.
    const s = map.strains.map((_, i) => { const near = map.strains.slice(Math.max(0, i - 2), i + 3); return near.reduce((a, b) => a + b, 0) / near.length; });
    const top = Math.max(...s) || 1, x = i => (i / Math.max(1, s.length - 1) * WIDTH).toFixed(1);
    const d = s.length ? `M0 ${HEIGHT} ${s.map((v, i) => `L${x(i)} ${(HEIGHT - v / top * 190).toFixed(1)}`).join(' ')} L${WIDTH} ${HEIGHT} Z` : '';
    q('.rest').setAttribute('d', d);
    q('.area').setAttribute('d', d);

    // How the pp grew, if the page was open for nearly all of it. Otherwise it just counts up.
    const known = points.filter(p => p.time >= map.firstObjectTime - 1000);
    curve = known.length > 10 && place(known[0].time) < 0.08 && place(known.at(-1).time) > 0.9 ? known.map(p => ({ x: place(p.time), pp: p.pp, misses: p.misses })) : null;
    stops = [];
    q('.climb').setAttribute('d', '');
    q('.missed').replaceChildren();
    if (!curve) return;
    const most = Math.max(...curve.map(p => p.pp), l.pp, 1), y = v => HEIGHT - 30 - v / most * 250;
    curve.push({ x: 1, pp: l.pp, misses: l.misses });
    q('.climb').setAttribute('d', curve.map((p, i) => `${i ? 'L' : 'M'}${(p.x * WIDTH).toFixed(1)} ${y(p.pp).toFixed(1)}`).join(' '));
    curve.forEach((p, i) => {
      if (!i || p.misses <= curve[i - 1].misses) return;
      const at = p.x * WIDTH;
      if (stops.length && at - stops.at(-1).x * WIDTH < 4) return; // one mark for misses right after each other
      const g = document.createElementNS('http://www.w3.org/2000/svg', 'g');
      g.innerHTML = `<line x1="${at}" x2="${at}" y1="${y(p.pp)}" y2="${HEIGHT}"/><circle cx="${at}" cy="${y(p.pp)}" r="10"/>`;
      q('.missed').append(g);
      stops.push({ x: p.x, g });
    });
    q('.missed').classList.toggle('many', stops.length > 25);
    curve.y = y;
  }

  function step(now) {
    if (!shown) return;
    const t = Math.max(0, Math.min(1, (now - started - WAIT) / SWEEP)), x = t < 0.5 ? 2 * t * t : 1 - 2 * (1 - t) * (1 - t);
    let value = shown.pp * x;
    if (curve && t < 1) {
      let i = curve.findIndex(p => p.x >= x);
      if (i < 0) i = curve.length - 1;
      const b = curve[i], a = curve[Math.max(0, i - 1)], k = b.x > a.x ? Math.max(0, (x - a.x) / (b.x - a.x)) : 1;
      value = a.pp + (b.pp - a.pp) * k;
    }
    if (t === 1) value = shown.pp;
    setText(q('.total b'), String(pp(value)));
    box.querySelector('#swept rect').setAttribute('width', t === 1 ? WIDTH + 20 : x * WIDTH);
    const dot = q('.now');
    dot.style.display = curve ? '' : 'none';
    if (curve) { dot.setAttribute('cx', x * WIDTH); dot.setAttribute('cy', curve.y(value)); }
    for (const s of stops) s.g.classList.toggle('on', x >= s.x);
    if (t === 1) box.classList.add('done');
    requestAnimationFrame(step); // also after the sweep: osu!'s own final numbers can come a moment later
  }

  const chips = { mods: q('.mods') };
  return {
    live(l) { record(l); update(l); },
    settings(st) { enabled = st.showResults || preview; box.style.setProperty('--results-base', themeLook(st).background); if (live) update(live); },
    // The Preview button: a pretend play on the selected map. Click to see it again.
    pretend() {
      points = [];
      const span = map.lastObjectTime - map.firstObjectTime, at = f => f ** 1.6 * (f > 0.62 ? 0.9 : f > 0.35 ? 0.94 : 1) * map.ssPp * 0.97;
      for (let i = 0; i <= 300; i++) points.push({ time: map.firstObjectTime + span * i / 300, pp: at(i / 300), misses: i / 300 > 0.62 ? 2 : i / 300 > 0.35 ? 1 : 0 });
      setLive({ connected: true, status: 'Playing', ended: true, time: map.lastObjectTime, player: 'You', localPlayer: 'You', avatar: null, silver: false, pp: at(1), rankPp: at(1), fcPp: map.ssPp * 0.98,
        topPlays: { gain: 14.2, rows: [1, 2, 3, 4, 23].map((position, i) => ({ position, pp: at(1) * (1.3 - i * 0.07), current: false, play: { setId: 0, title: 'Some other song', version: 'Difficulty', mods: i % 2 ? 'HR' : 'NM' } })).map((r, i) => i === 4 ? { position: 23, pp: at(1), current: true, play: null } : r) },
        playerInfo: { username: 'You', avatarUrl: '', country: 'NO', rank: 1234, countryRank: 12 }, score: board.scores.map(s => s.score).sort((a, b) => b - a)[13] + 1000 || 12345678, accuracy: 99.37, misses: 2, tinyMisses: 9, maxCombo: Math.round(map.maxCombo * 0.38) });
    },
    again() { const l = live; update({ ...l, ended: false }); setTimeout(() => update(l), 450); },
  };
})();
