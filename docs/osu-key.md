# Getting your own osu! key

You need this if you want the leaderboard to show only certain mods, like the HDHR top 100. It's free, takes about two minutes, and you only do it once. Everything else in the app works without it.

> [!IMPORTANT]
> If you're live or recording, keep your browser off screen while you do this. osu! will show you a Client Secret, and you should treat it like a password.

## 1. Make the key

1. In the app, go to the **Leaderboard** tab and click **Add osu! key**, then **Open osu!'s website**. If you have to log in first, click the button again afterwards.
2. You're now in your osu! account settings. Look for **OAuth**, close to the bottom, and click **New OAuth Application**.
3. For **Application Name**, type `Live PP`, or whatever you'll recognise later. Leave **Application Callback URLs** empty.
4. Click **Register application**. osu! might ask for a code from your email or authenticator app.

If the button in the app doesn't open anything, here's the page: <https://osu.ppy.sh/home/account/edit#oauth>

If you've made one of these before for something else, make a new one anyway. Then you can delete it later without breaking the other thing.

## 2. Put it in the app

osu! now shows a **Client ID**, which is a number, and a **Client Secret**, which is a long mess of letters and numbers. Don't close that page yet, because you only get to see the secret once.

Copy both into the app and click **Test and save**. The secret shows up as dots. If the window closes, the key works.

## 3. Pick your mods

On the **Leaderboard** tab, next to **Scores**, you can choose:

- **All mods**: the normal leaderboard, with everyone's best score.
- **Same mods as my play**: if you play HDHR, you see HDHR scores. It also follows the mods you pick in song select, and the replay's mods when you watch one.
- **Only these mods**: always the mods you tick. Tick none to see scores without mods.

You get the real top 100 for those mods, including scores that aren't in the normal top 100.

The mods have to match exactly, so HR won't show HDHR scores. NC counts as DT, and lazer scores with a custom speed are mixed in with the normal DT ones.

## Is this safe?

The key can only read things that are already public on osu!. Nobody can use it to log in as you, change your account or submit scores.

The app saves it encrypted on your PC and only sends it to osu!. Still, don't give your Client Secret to anyone, even if they're helping you with a problem.

If someone did see it, go back to the OAuth page, click **Edit** next to Live PP, then **Reset client secret**. The old one stops working right away. Put the new one in the app with **Change osu! key**.

To get rid of the key, click **Change osu! key** and then **Remove key** in the app, and **Delete** next to Live PP on osu!'s website.

## If something goes wrong

**"osu! doesn't know this ID and secret."**
Copy both again and make sure you got all of it. Both have to come from the same application, and the number goes in the Client ID box.

**I closed the page before copying the secret**
Click **Edit** next to Live PP on the OAuth page, then **Reset client secret** to get a new one.

**"osu! doesn't accept your key anymore."**
The secret was reset or the application was deleted on osu!'s website. Click **Change osu! key** and put in the new one.

**"Exceeded maximum number of allowed OAuth applications"**
This one comes from osu!'s website. Delete an application you don't use. If you use all of them, you can put the ID and secret of one of them in this app instead. If you no longer have its secret you'll have to reset it, and then you also need to change it everywhere else you use it.

**"Nobody has a score with ... here yet."**
Nobody has played this map with exactly those mods. Pick **All mods** to see everyone.

**"osu! is busy."**
osu! got too many requests. If you see this on the leaderboard, the app tries again by itself. If you see it while saving your key, wait half a minute and click **Test and save** again.

If you're still stuck, [open an issue](https://github.com/CyCeph/osucatch-live-pp/issues) and tell me what the app says. Just don't include your Client Secret, or a screenshot with it.
