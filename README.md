# osu!catch Live PP

Live pp for osu!catch, as an OBS overlay. It runs on your PC while you play and shows:

- a difficulty graph of the map, filled in as you play
- your current pp, and the pp if you FC from here (SS pp before the map starts)
- live star rating, accuracy, misses and combo

![The overlay](docs/overlay.png)

![The app window](docs/window.png)

Two themes, picked in the app window: Default, and track.cyceph.xyz (gold accent, Exo font).

![Default theme](docs/theme-default.png) ![track.cyceph.xyz theme](docs/theme-track.png)

The pp comes from osu!'s own osu!catch difficulty and performance calculators (the `ppy.osu.Game.Rulesets.Catch` package), pinned to the version osu!'s live servers use. That's what makes it match the pp osu! gives you, including catch changes that other pp calculators don't have yet.

Checked against 45 real scores (FCs and plays with up to 11 misses, NM and HR): all within 0.01% of osu!'s pp, most within 0.0002%.

## Use

1. Download `osucatch-live-pp.zip` from Releases and unzip it anywhere.
2. Start osu!, then `osucatch-live-pp.exe`.
3. In OBS, add a Browser Source with the URL shown in the window (`http://localhost:24051/`, size 470 x 200). The window also has the overlay settings: what to show, accent colour, size, background opacity and port.

`http://localhost:24051/?demo` (the Preview button) plays a pretend run over the selected map, for setting the source up without playing.

## Updates

From v0.4.0 the app checks GitHub when it starts. When there's a newer version, the window shows "Update available" with an Update button: one click downloads it, swaps it in and restarts. Nothing updates without the click.

## PP mode: reworks and old pp

The window's PP mode can switch the overlay from live pp to a proposed osu!catch pp rework (trig0n's catch rework, harmonic weighting, trig0n's edge dash and visual changes reworks) or to osu!catch pp as it was before May 2020, the same list as the Fruitino Discord bot. A rework's calculator (about 4 MB) is downloaded from the `rework-calculators` release the first time you pick it, after asking. The overlay always marks these numbers with a small "proposed: ..." or "historical: ..." next to the if-FC pp. The difficulty graph stays live.

"Compare with live pp" adds live pp under the rework's, with the difference (green when the rework gives more, red when less), and the same difference after the if-FC pp.

GitHub Actions builds each rework's calculator from its osu! fork for every release (`.github/workflows/release.yml`, `src/Rework`).

## Supported clients

- **osu!stable**: yes. It reads the game's memory (read-only; nothing in osu! is written to or hooked), the same way other stream overlays do.
- **osu!lazer**: not yet.

## Build

Needs the .NET 10 SDK.

```
dotnet build src/CatchLive -c Release
```

`osucatch-live-pp pp <file.osu> <mods> <300> <100> <50> <katu> <miss> <combo>` prints the pp of a finished play, for checking against osu!.

## Updating after an osu! pp update

Bump `ppy.osu.Game` and `ppy.osu.Game.Rulesets.Catch` in `src/CatchLive/CatchLive.csproj` to the version in [ppy/osu-queue-score-statistics](https://github.com/ppy/osu-queue-score-statistics) (the live score processor), not just the newest one: newer releases can carry pp changes that aren't live yet.

## License

MIT. osu!'s calculators are ppy's, under their own MIT license.
