# Setting up osu!catch Live PP, step by step

This takes about five minutes. You need Windows, osu! (stable or lazer) and OBS (or another streaming app with a browser source).

## 1. Download it

1. Open the [latest release](https://github.com/CyCeph/osucatch-live-pp/releases/latest).
2. Under **Assets**, click `osucatch-live-pp.zip` to download it.
3. Right-click the zip, choose **Extract All...**, and pick a folder you'll keep, for example `Documents\osucatch-live-pp`. Don't run it from inside the zip.

Nothing else needs installing: the app carries everything it needs.

## 2. Start it

1. Open the folder and double-click `osucatch-live-pp.exe`.
2. The first time, Windows may show **"Windows protected your PC"**. That's because the app isn't signed, not because something is wrong. Click **More info**, then **Run anyway**. Windows remembers this, so you only do it once.
3. The app window opens. Start osu! if it isn't running. Within a few seconds the top left of the window says **Connected to osu!**, with the map you have selected and its stars. The line under it says whether an overlay is open in OBS.

<img src="window.png" alt="The app window, connected to osu!" width="720">

Until an overlay is open in OBS, the left side also shows three short steps, **Get started**, that tick themselves off, with the next thing to do in bold. After that they disappear.

Under them, **Calculate with** picks the pp both overlays show: leave it on **Live pp** for what osu! gives you, or try **Confirmed changes** or **Other reworks**. The overlay labels those, so viewers can tell they aren't osu!'s current pp.

On the right are three tabs: **PP card** and **Leaderboard**, one for each overlay, and **Settings** for what both share.

Keep this window open while you stream: it's what feeds the overlay. You can minimize it.

## 3. Add the overlay to OBS

1. On the app's **PP card** tab, click **Copy link** next to the link (`http://localhost:24051/`).
2. In OBS, in the **Sources** box at the bottom, click **+** and choose **Browser**.
3. Name it (for example "Live PP") and click **OK**.
4. In the settings that open:
   - **URL**: paste the URL you copied.
   - **Width**: `470`
   - **Height**: `200`
   - Leave everything else as it is, then click **OK**.
5. Drag the overlay where you want it on your scene. The tab in the app now says **Open in OBS**.

To make it bigger or smaller, change **Size** on the PP card tab rather than stretching it in OBS: stretching makes the text blurry.

**Streamlabs Desktop:** the same steps work: **+** in Sources, then **Browser Source**.

### Or use the leaderboard layout

For full-screen videos or streams there's a second overlay: the map's top 100 with your play climbing it, plus the pp card. It already includes the pp card, so use it instead of the small overlay, not on top of it.

Follow the same steps, but copy the URL from the app's **Leaderboard** tab (`http://localhost:24051/leaderboard`), and set **Width** to `1920` and **Height** to `1080`. It only shows during a play, so it's normal that it's empty in song select.

## 4. Check it works

The overlay stays invisible until the app is connected to osu! and you have a map selected, so an empty source right after adding it is normal.

- Select any catch map in osu!. The overlay appears with the map's title and difficulty graph.
- To see it move without playing, click **Preview** on the PP card tab. It opens the overlay in your browser and plays a pretend run over the selected map.
- Play the map. The pp counts up, and the graph fills in as you go.

## 5. Change how it looks (optional)

Everything is in the app window, and the overlay updates right away:

On the **PP card** tab:

- **Style**: click the picture you like, from the full card down to only the pp. **Custom** lets you choose each thing yourself.
- **Size** of the card.

On the **Leaderboard** tab: whether it fades out between plays, and which mods the scores have (that one needs [your own osu! key](osu-key.md)). **Edit layout** has the rest: what's on screen, where it goes, and whether the scores are sorted by pp or score.

On the **Settings** tab, for both overlays:

- **Theme**: Default (blue) or track.cyceph.xyz (gold).
- **Accent colour** and **Background opacity**. The example card at the top shows how they look.

Your settings are saved and come back the next time you start the app.

## Something's not working

**The window keeps saying "Waiting for osu!...".**
Make sure osu! is running. If you start osu! as administrator, right-click the app and choose **Run as administrator** too.

**The overlay is empty in OBS.**
- Is the app running and saying "Connected to osu!"?
- Is a map selected in osu!? The overlay hides until one is.
- Does the URL in OBS exactly match the one in the app window?
- Right-click the source in OBS, choose **Properties**, and click **Refresh cache of current page**.

**The window says "Can't use port 24051".**
Something else on your PC is using that port. Pick another number in **Port** on the Settings tab, restart the app, and update the URL in OBS to match (for example `http://localhost:24052/`).

**Nothing happens when I open the app.**
It's probably already running. Opening it again brings the open window to the front; check your taskbar.

**Still stuck?** [Open an issue](https://github.com/CyCeph/osucatch-live-pp/issues) and say what the app window shows.
