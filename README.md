# osu!catch Live PP

**See your osu!catch pp live while you play, as a stream overlay.** Exactly the pp osu! will give you, worked out with osu!'s own calculator.

<img src="docs/overlay.png" alt="The overlay during an HDDT play: 1150pp so far, 1626pp if FC, with the difficulty graph filled in up to the current point" width="470">

- **PP with the changes osu! has confirmed** for its next pp update, and proposed reworks or pre-2020 pp: see what your play would be worth
- **Current pp**, and what you'd get if you FC from here
- **SS pp in song select**: scroll through maps and see what each one gives for an SS, in the pp you picked
- **A difficulty graph** of the map that fills in as you play
- **Stars, accuracy, misses and combo**, updated live
- **A small pp window** on top of osu!, to see it yourself without OBS
- **A live leaderboard layout** for videos and streams: your play climbs the map's top 100 as you go

Free and open source, for Windows, osu!stable and osu!lazer. It only reads osu!'s memory, like tosu does, and never changes the game.

## Get started

New to OBS overlays? The [step-by-step setup guide](docs/setup.md) walks through every click.

1. **Download** `osucatch-live-pp.zip` from the [latest release](https://github.com/CyCeph/osucatch-live-pp/releases/latest) and unzip it anywhere. Nothing else to install.
2. **Run** `osucatch-live-pp.exe`. osu! can be open or closed; the window says "Connected to osu!" once it finds the game. Keep it running while you stream.
3. **Add it to OBS**: Sources, +, Browser. Paste the URL from the app's **PP card** tab (`http://localhost:24051/`) and set Width 470, Height 200. Streamlabs and other streaming apps work the same way, with their own browser source.

<img src="docs/window.png" alt="The app window. On the left: connected to osu!, the selected map, and the choice of pp. On the right the PP card tab: the OBS link, the card styles, size, and the window on top of osu!. Leaderboard and Settings are the other tabs." width="720">

That's it. Play a catch map and the overlay fills in. To set it up without playing, click **Preview** in the app: it plays a pretend run over the map you have selected.

> [!NOTE]
> Windows may say "Windows protected your PC" the first time, because the app isn't signed. Click **More info**, then **Run anyway**.

## Leaderboard layout

A second overlay for full-screen videos and streams: the map's top 100 on the left, with your play climbing it live, and the pp card at the bottom right.

<img src="docs/leaderboard.png" alt="The leaderboard: eight players with avatar, grade, mods, score, combo, misses, accuracy and pp, and the current play highlighted among them" width="352">

Copy its URL from the app's **Leaderboard** tab (`http://localhost:24051/leaderboard`) into a Browser Source with Width 1920 and Height 1080.

- **Edit layout** (Leaderboard tab) opens an editor in your browser. Its menu has everything you can have on screen: the player card, leaderboard and pp card, plus a small pp counter (only pp, or pp / if FC), a score counter, a combo counter, the map's info (song, mapper, difficulty and mods) and the time in the map (as a ring or a bar), which are off until you tick them. On the pp card you can switch each piece on or off, like the graph, misses or combo. Drag them where you want, stretch or scale them, and give each its own colours, opacity, font and text outline (the **Style** button). The small boxes and the player card can also have their text to the left, in the center or to the right. It saves as you go, and OBS follows along. **Save backup** keeps the layout in a small file you can load again or share. Still one source in OBS.
- **Results screen** (off until you tick it, Leaderboard tab): after a play, a full-screen page over osu!'s own results with your grade, pp, accuracy, combo, score and misses, the map's leaderboard around your play, and where it lands among your top plays. **Preview** shows it on the selected map.
- **Font:** any font installed on your PC, under **Settings**. It applies to both overlays.
- **Sorted by** pp or score, picked in Edit layout.
- **Only the mods you want** (Leaderboard tab): the top 100 with the same mods as your play, or with mods you pick. It needs your own free osu! key; the [guide](docs/osu-key.md) shows how to make one in about two minutes.
- **Replays work too**: the climbing row gets the replay player's name and avatar. Tick **Hide the player's existing score in replays** to see only that climbing row, not the score that's already on the leaderboard too. It works for your own replays, other players' replays and when spectating.
- **Player card:** picture, name, world rank, flag and country rank of whoever is playing, at the top left, just under osu!'s default health bar. Ranks can be up to an hour old. Turn it off in Edit layout if it covers something in your skin.
- **Already on the leaderboard?** Your old score stays as a dimmed "your best" row.
- **It fades out between plays**, so it never covers the results screen. Untick **Fade out between plays** to keep it up.
- **Scores are at most 2 minutes old** when a play starts, and stay put while you play. **Refresh scores** reads them again right away.

osu! only gives out the top 100 scores of a map, so below that it says "Outside the top 100". A "~" before someone's pp means osu! hasn't worked it out yet and the app did; "-" means osu! gives that score no pp.

**Loved and unranked maps** give no pp. The overlay still works it out, and labels it "if ranked"; the leaderboard then always sorts by score.

## See the pp yourself

Turn on **Show pp on top of osu!** (PP card tab) for the pp card in a window of its own. It follows the **Style** you pick there and has its own size. Drag it where you want it, then turn on **Lock it** so clicks go through to osu!. While it's locked, it hides when osu! is closed.

osu!stable's fullscreen covers every other window. To see it on the same monitor, untick **Fullscreen mode** in osu!'s Options, Graphics, and pick your screen's own resolution. Or drag it to another monitor and keep playing in fullscreen.

## Is the pp right?

Yes. It uses osu!'s own osu!catch calculator, at the exact version osu!'s servers use right now. Other pp counters often run behind osu!'s latest catch changes; this one doesn't.

Checked against 45 real scores (FCs and plays with up to 11 misses, NM and HR; every mod goes through the same osu! code): every one within 0.01% of the pp osu! gave, most within 0.0002%.

**How "if FC" works:** it assumes you catch every fruit and droplet left in the map. Tiny droplets you've already missed stay missed, so the number can tick down a little as you play.

## Make it yours

Everything is set in the app window, and the overlay changes as you click:

- **Pick a style** for the card, from the full one down to only the pp, or **Custom** to choose the map title, graph, current pp, if-FC pp and stats row yourself, and set the card's **size** (PP card tab)
- **Theme**: Default, or track.cyceph.xyz (dark card, gold accent), for both overlays (Settings tab)
- **Accent colour and background opacity** (Settings tab, with an example card that changes as you pick)

<table>
  <tr>
    <td><img src="docs/theme-default.png" alt="The Default theme: blue accent" width="400"></td>
    <td><img src="docs/theme-track.png" alt="The track.cyceph.xyz theme: gold accent, Exo font" width="400"></td>
  </tr>
  <tr>
    <td align="center">Default</td>
    <td align="center">track.cyceph.xyz</td>
  </tr>
</table>

The overlay is see-through in OBS. Opened in a normal browser it gets a dark background, so you can check it there too.

## PP reworks and old pp

**Calculate with**, on the left in the app, picks the pp both overlays show:

- **Live pp**: what osu! gives you today
- **Confirmed changes**: the osu!catch changes osu! has confirmed for its next pp update, so far
- **Other reworks**: three by trig0n (his catch rework, edge dash and visual changes), harmonic weighting (part of the confirmed changes), and osu!catch pp as it used to be: before May 2020, from May 2020 to late 2025, and from late 2025 to July 2026

On the leaderboard layout it changes everything, rows included: the app works out every score in the top 100 again on your PC, and the line above the rows says which rework it is. A score that can't be calculated shows "-". Only the top plays on the results screen keep osu!'s current pp.

The first time you pick one, the app asks before downloading it (about 5 MB). It stays in use across app updates, and only downloads again when the rework itself has changed. The overlay always labels these numbers ("pp: Confirmed changes", "proposed: ..." or "historical: ..."), so viewers don't mistake them for real pp.

Tick **Compare with live pp** to show live pp under the rework's, with the difference: green when the rework gives more, red when it gives less.

## Updates

When a new version is out, a coloured bar appears at the top of the app window, also while the app is already running (it looks every 30 minutes, or when you click **Check for updates** in Settings). Click **Update now** and the app downloads it and restarts. Nothing updates on its own. (Versions before v0.4.0 need one manual download.)

## Questions

**Is it safe to use with osu!?** It only reads osu!'s memory, the same way other stream overlays (like tosu) do. It never writes to osu! or changes the game.

**Does it send anything anywhere?** It checks GitHub for updates. While the leaderboard layout is open, or when you click Refresh scores, it asks track.cyceph.xyz for the selected map's scores, and sends the player's name to look up their avatar, country and ranks, with the pictures coming from osu!. Nothing else leaves your PC.

**The window says "Waiting for osu!...".** Make sure osu! is running. If you run osu! as administrator, run this app as administrator too.

**The overlay is blank in OBS.** Check the app is running and the Browser Source URL matches the one on the app's tab. If you changed the port, restart the app.

**Does it work on osu!lazer?** Yes, both osu!stable and osu!lazer, including custom speeds like DT at 1.2x. With both open, it follows the one you used last. A big lazer update can break it until this app is updated too.

**Something else?** [Open an issue](https://github.com/CyCeph/osucatch-live-pp/issues).

**Where are my settings?** In `%APPDATA%\osucatch-live-pp`. To uninstall, delete that folder and the app's folder.

## For developers

Needs the .NET 10 SDK.

```sh
dotnet build src/CatchLive -c Release
```

`osucatch-live-pp pp <file.osu> <mods> <300> <100> <50> <katu> <miss> <combo>` prints the pp of a finished play, for checking against osu!.

The rework calculators are built from each rework's osu! fork by GitHub Actions on every release (`.github/workflows/release.yml`, `src/Rework`).

**After an osu! pp update:** bump `ppy.osu.Game` and `ppy.osu.Game.Rulesets.Catch` in `src/CatchLive/CatchLive.csproj` to the version [ppy/osu-queue-score-statistics](https://github.com/ppy/osu-queue-score-statistics) uses (osu!'s live score processor), not simply the newest one: newer releases can carry pp changes that aren't live yet.

## License

MIT. osu!'s calculators belong to ppy, under their own MIT license. The mod icons come from [ppy/osu-resources](https://github.com/ppy/osu-resources) (CC BY-NC 4.0).
