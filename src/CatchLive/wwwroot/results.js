// The results screen: when osu! shows its own, the pp counts up and ends on the grade.
// Runs before leaderboard.html's own script has finished, so it only touches that script's variables from functions.
const results = (() => {
  const box = document.createElement('div');
  box.id = 'results';
  box.innerHTML = `<div class="bg"></div><div class="shade"></div>
    <div class="head"><div class="song"><div class="titleLine"><h1></h1><div class="mods"></div><span class="stars"></span></div><div class="sub2"></div></div>
      <div class="who"><div><b></b><div class="ranks"></div></div><div class="pic"></div></div></div>
    <div class="standing"><h2><span></span></h2><div></div></div>
    <div class="middle"><div class="letter"></div><div class="total"><b></b><small>pp</small></div><div class="notes"></div><div class="numbers"></div><div class="numbers"></div></div>
    <div class="plays"></div>`;
  document.body.append(box);
  const q = s => box.querySelector(s);
  const COUNT = 1300, WAIT = 500, ROWS = 10;
  let enabled = false, shown = null, started = 0;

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
    showBackground();
    started = performance.now();
    box.classList.remove('done');
    box.classList.add('on');
    requestAnimationFrame(step);
  }

  function fill(l) {
    setText(q('h1'), map.title);
    setText(q('.sub2'), `${map.artist}  [${map.version}]${map.creator ? `  mapped by ${map.creator}` : ''}`);
    const mods = map.modList ?? [];
    showMods(chips, mods);
    q('.mods').style.display = mods.length ? '' : 'none';
    setText(q('.stars'), `★ ${map.stars.toFixed(2)}`);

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
    setText(q('.total b'), String(pp(l.pp))); // step() puts the running number back

    // Compared with the map's scores as they were before this play.
    const scores = board.beatmapId === map.beatmapId ? board.scores : [], old = scores.find(s => same(s.username, name));
    const replay = old && old.score === l.score;
    const notes = [];
    if (map.rework && !map.reworkFailed) notes.push(['', `${map.reworkKind ?? 'proposed'}: ${map.rework}`]);
    if (l.noPp) notes.push(['', l.mapNoPp === false ? 'if these mods were ranked' : 'if this map were ranked']);
    if (l.misses > 0 && l.fcPp) notes.push([`${pp(l.fcPp)}pp`, 'with a full combo']);
    else if (map.ssPp - l.pp >= 0.5) notes.push([`${pp(map.ssPp)}pp`, 'for an SS']);
    if (old?.pp != null && !replay && !l.noPp && l.rankPp - old.pp >= 0.5) notes.push([`+${pp(l.rankPp - old.pp)}pp`, `over ${same(name, l.localPlayer) ? 'your' : 'their'} best on this map`, 'best']);
    setNodes(q('.notes'), notes, ([value, text, kind]) => `<div class="${kind ?? ''}"><b></b> <span></span></div>`, (el, [value, text]) => { setText(el.firstChild, value); setText(el.lastChild, text); });

    const top = l.topPlays, mine = same(name, l.localPlayer);
    q('.plays').style.display = top ? '' : 'none';
    const playsKey = JSON.stringify([top, map.rework]);
    if (top && q('.plays').dataset.key !== playsKey) {
      q('.plays').dataset.key = playsKey;
      const title = document.createElement('h2');
      title.innerHTML = '<span></span><b></b>';
      // The other plays' pp comes from osu!, so this play's does too, whatever the rest is calculated with.
      setText(title.firstChild, (mine ? 'Your top plays' : 'Their top plays') + (map.rework && !map.reworkFailed ? " (osu!'s current pp)" : ''));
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

    const droplets = l.tinyMisses == null ? [] : [[thousands(l.tinyMisses), l.tinyMisses === 1 ? 'Missed droplet' : 'Missed droplets', '', '']];
    const lines = [[[`${(Math.floor(l.accuracy * 100 + 1e-6) / 100).toFixed(2)}`, 'Accuracy', '', '%'], [thousands(l.maxCombo), 'Max combo', '', ` / ${thousands(map.maxCombo)}`], [thousands(l.score), 'Score', '', '']],
      [[String(l.misses), l.misses === 1 ? 'Miss' : 'Misses', l.misses ? 'bad' : 'none', ''], ...droplets]];
    box.querySelectorAll('.numbers').forEach((line, n) => {
      setNodes(line, lines[n], ([, , kind]) => `<div class="${kind}"><b><u></u><i></i></b><span></span></div>`, (el, [value, label, , unit]) => {
        setText(el.querySelector('u'), value); setText(el.querySelector('i'), unit); setText(el.querySelector('span'), label);
      });
      [...line.children].forEach((el, i) => { el.style.transitionDelay = `${150 + (n * 3 + i) * 90}ms`; });
    });
    showStanding(l);
    // Long numbers and wide fonts shrink to stay clear of both sides.
    for (const el of q('.middle').children) { el.style.transform = ''; const k = 680 / el.scrollWidth; if (k < 1 && !el.classList.contains('letter')) el.style.transform = `scale(${k})`; }
  }

  // The map's leaderboard around this play, as copies of the layout's own rows: those are hidden here, and can have other colours.
  function showStanding(l) {
    const { list, mine } = standing, any = map.beatmapId === board.beatmapId && (board.scores.length > 0 || !!board.mods);
    q('.standing').style.display = any ? '' : 'none';
    if (!any) return;
    setText(q('.standing h2 span'), $('caption').textContent);
    fitText(q('.standing h2 span'), 22, 380);
    const start = Math.max(0, Math.min(list.length - ROWS, mine - (ROWS >> 1)));
    const copies = list.slice(start, start + ROWS).map(({ row }) => {
      showAvatar(row);
      const el = row.el.cloneNode(true);
      el.style.cssText = '';
      if (row === me) el.querySelector('.pp span').textContent = Math.round(l.rankPp);
      return el;
    });
    const key = copies.map(el => el.outerHTML).join('');
    if (q('.standing').dataset.key === key) return;
    q('.standing').dataset.key = key;
    q('.standing > div').replaceChildren(...copies);
  }

  // Rebuilds a list only when its shape changes, so osu!'s final numbers don't restart anything.
  function setNodes(el, list, html, write) {
    const shape = list.map(html).join('');
    if (el.dataset.shape !== shape) { el.dataset.shape = shape; el.innerHTML = shape; }
    list.forEach((item, i) => write(el.children[i], item));
  }

  // Blurred, and darkened as much as the picture needs for white text: a little for a dark one, more for a white one.
  function showBackground() {
    const url = `/background?${map.beatmapId}-${Date.now()}`, picture = new Image();
    q('.bg').style.backgroundImage = `url("${url}")`;
    box.style.setProperty('--dark', 0.6);
    picture.onload = () => {
      const small = Object.assign(document.createElement('canvas'), { width: 32, height: 18 }), pen = small.getContext('2d');
      pen.drawImage(picture, 0, 0, 32, 18);
      const d = pen.getImageData(0, 0, 32, 18).data, light = [];
      for (let i = 0; i < d.length; i += 4) light.push((0.3 * d[i] + 0.59 * d[i + 1] + 0.11 * d[i + 2]) / 255);
      const bright = light.sort((a, b) => a - b)[Math.floor(light.length * 0.9)];
      box.style.setProperty('--dark', Math.max(0.3, Math.min(0.68, 1 - 0.32 / Math.max(0.01, bright))).toFixed(2));
    };
    picture.src = url;
  }

  function step(now) {
    if (!shown) return;
    const t = Math.max(0, Math.min(1, (now - started - WAIT) / COUNT));
    setText(q('.total b'), String(pp(shown.pp * (1 - (1 - t) ** 3))));
    if (t === 1) box.classList.add('done');
    requestAnimationFrame(step); // also after counting up: osu!'s own final numbers can come a moment later
  }

  const chips = { mods: q('.mods') };
  return {
    live(l) { update(l); },
    settings(st) { enabled = st.showResults || preview; box.style.setProperty('--results-base', themeLook(st).background); if (live) update(live); },
    // The Preview button: a pretend play on the selected map. Click to see it again.
    pretend() {
      const pp = map.ssPp * 0.87;
      setLive({ connected: true, status: 'Playing', ended: true, time: map.lastObjectTime, player: 'You', localPlayer: 'You', avatar: null, silver: false, pp, rankPp: pp, fcPp: map.ssPp * 0.98,
        topPlays: { gain: 14.2, rows: [...Array(11).keys(), 22].map(i => ({ position: i + 1, pp: pp * (1.4 - i * 0.03), current: false, play: { setId: 0, title: 'Some other song', version: 'Difficulty', mods: i % 2 ? 'HR' : 'NM' } })).map((r, i) => i === 11 ? { position: 23, pp, current: true, play: null } : r) },
        playerInfo: { username: 'You', avatarUrl: '', country: 'NO', rank: 1234, countryRank: 12 }, score: board.scores.map(s => s.score).sort((a, b) => b - a)[13] + 1000 || 12345678, accuracy: 99.37, misses: 2, tinyMisses: 9, maxCombo: Math.round(map.maxCombo * 0.38) });
    },
    again() { const l = live; update({ ...l, ended: false }); setTimeout(() => update(l), 450); },
  };
})();
