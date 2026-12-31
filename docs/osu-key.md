# Your own osu! key, for leaderboards with the mods you pick

With your own osu! key, the leaderboard in osu!catch Live PP can show only the scores with certain mods, for example only HDHR. It's free, takes about two minutes, and you only do it once.

You don't need a key for anything else. Without one, the leaderboard shows all mods, as always.

> [!IMPORTANT]
> **Streaming or recording?** Do this off stream, or keep your browser off screen. osu! shows your Client Secret on the page, and that one is private, like a password.

## 1. Open osu!'s website

1. In the app, open the **Leaderboard** tab and click **Add osu! key**.
2. Click **Open osu!'s website**. Your account settings open in your browser. Log in if osu! asks, and then click the button again.
3. Find **OAuth** on that page. It's near the bottom, with a part called **own clients**.

If the button doesn't work, go to <https://osu.ppy.sh/home/account/edit#oauth> yourself.

## 2. Make the key

1. Click **New OAuth Application**. Already have some there? Make a new one anyway, so you can delete it later without breaking anything else.
2. Fill in the form:
   - **Application Name**: `Live PP`, or anything you like. Only you need to recognise it.
   - **Application Callback URLs**: leave it empty.
3. Click **Register application**.

osu! may ask you to confirm it's you, with a code it sends by email or from your authenticator app.

## 3. Copy it into the app

osu! now shows a **Client ID** (a number) and a **Client Secret** (a long row of letters and numbers). Keep that page open until you're done: osu! shows the secret only this once.

1. Copy the **Client ID** into the same box in the app.
2. Copy the **Client Secret** into the box under it. It shows as dots, so nobody can read it off your screen.
3. Click **Test and save**. The app tries the key with osu!, and the window closes when it works.

## 4. Pick the mods

On the **Leaderboard** tab, next to **Scores**:

| Choice | What the leaderboard shows |
|---|---|
| **All mods** | Everyone's best score, whatever the mods. The normal leaderboard. |
| **Same mods as my play** | Playing HDHR? Only HDHR scores. In song select it follows the mods you've picked there, and in a replay the replay's mods. |
| **Only these mods** | Always the mods you tick, whatever you play. Tick none for scores without mods. |

The line above the scores says which mods they are, for example "Top 100 HDHR by score". You get the real top 100 for those mods, not only the ones that made it into the normal top 100.

- **Mods have to match exactly.** HR doesn't include HDHR.
- **NC counts as DT**, and lazer's custom speeds are in the same list as normal DT.

## Is it safe?

- The key can only read what's already public on osu!. It can't log in as you, change your account or send scores.
- The app saves it encrypted on your PC, for your Windows user only, and never sends it to anyone but osu!.
- **Never share your Client Secret**, not even when asking for help.

**Someone saw your secret?** On osu!'s website, click **Edit** next to Live PP, then **Reset client secret**. The old one stops working right away. Copy the new one into the app with **Change osu! key**.

**Don't want it anymore?** In the app, click **Change osu! key**, then **Remove key**. On osu!'s website, click **Delete** next to Live PP.

## Something's not working

**"osu! doesn't know this ID and secret."**
Copy both again, without spaces before or after. Check that they're from the same application, and that the number is in the Client ID box.

**I closed the page before copying the secret.**
Click **Edit** next to Live PP on osu!'s website, then **Reset client secret**. That gives you a new one.

**"osu! doesn't accept your key anymore."**
The secret was reset, or the application was deleted on osu!'s website. Click **Change osu! key** and fill in the new one.

**osu! says "Exceeded maximum number of allowed OAuth applications".**
Delete one you no longer use. If you need them all, you can use one of them here: you'll need its secret. Resetting that secret stops it from working everywhere else you use it, until you fill in the new one there too.

**"Nobody has a score with ... here yet."**
That's a real answer: no scores on this map have exactly those mods. Pick **All mods** to see everyone.

**"osu! is busy."**
osu! got too many requests. The app tries again by itself.

**Still stuck?** [Open an issue](https://github.com/CyCeph/osucatch-live-pp/issues) and say what the app window shows. Don't include your Client Secret, or a picture of it.
