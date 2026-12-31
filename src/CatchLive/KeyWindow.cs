using static CatchLive.MainWindow;
using static CatchLive.Ui;

namespace CatchLive;

/// <summary>Walks the player through making their own osu! API key, tries it, and saves it. <see cref="Key"/> is the result, null when it was removed.</summary>
internal sealed class KeyWindow : Form
{
    private const string guide = "https://github.com/CyCeph/osucatch-live-pp/blob/main/docs/osu-key.md";

    public OsuKey? Key { get; private set; }

    private readonly TextBox id = box("Client ID"), secret = box("Client Secret");
    private readonly Label result = hint("");
    private readonly Button save;

    public KeyWindow(OsuKey? current)
    {
        Key = current;
        Text = "Your osu! key";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Font = SystemFonts.MessageBoxFont!;
        BackColor = back;
        ForeColor = text;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16, 8, 16, 14);

        var root = column();
        root.Dock = DockStyle.Fill;
        root.Controls.Add(hint("With your own free key from osu!, you can pick which mods the leaderboard shows. It takes about two minutes, once.", text));
        root.Controls.Add(hint("Streaming or recording? Keep your browser off screen: osu! shows your secret when you make the key.", wait));

        root.Controls.Add(heading("1. Make the key on osu!'s website"));
        root.Controls.Add(hint("Log in, and find OAuth on the page that opens. Click \"New OAuth Application\", type \"Live PP\" as the Application Name, leave Application Callback URLs empty, and click \"Register application\"."));
        var links = row();
        links.Margin = new Padding(0, 8, 0, 0);
        links.Controls.Add(button("Open osu!'s website", () => open("https://osu.ppy.sh/home/account/edit#oauth")));
        links.Controls.Add(button("Guide with more help", () => open(guide)));
        root.Controls.Add(links);

        root.Controls.Add(heading("2. Copy these two from osu!"));
        var fields = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        secret.UseSystemPasswordChar = true;
        id.Text = current?.Id ?? "";
        fields.Controls.AddRange([label("Client ID"), id, label("Client Secret"), secret]);
        root.Controls.Add(fields);
        root.Controls.Add(hint("Saved encrypted on this PC, and only ever sent to osu!."));

        save = button("Test and save", async () => await test());
        var buttons = row();
        buttons.Margin = new Padding(0, 14, 0, 0);
        buttons.Controls.Add(save);
        if (current != null) buttons.Controls.Add(button("Remove key", () => { OsuKey.Remove(); Key = null; DialogResult = DialogResult.OK; }));
        var cancel = button("Cancel", () => DialogResult = DialogResult.Cancel);
        buttons.Controls.Add(cancel);
        root.Controls.Add(buttons);
        root.Controls.Add(result);
        Controls.Add(root);
        AcceptButton = save;
        CancelButton = cancel;
        ResumeLayout();
    }

    private async Task test()
    {
        string newId = id.Text.Trim(), newSecret = secret.Text.Trim();
        if (newId == "" || newSecret == "") { say("Fill in both the Client ID and the Client Secret.", bad); return; }
        if (!newId.All(char.IsAsciiDigit)) { say("The Client ID is only numbers. Check that the two aren't swapped.", bad); return; }
        save.Enabled = false;
        say("Asking osu!...", muted);
        try
        {
            var key = new OsuKey(newId, newSecret);
            await key.SignIn();
            key.Save();
            Key = key;
            DialogResult = DialogResult.OK;
        }
        catch (OsuKey.RejectedException) { say("osu! doesn't know this ID and secret. Copy both again, without anything extra around them.", bad); }
        catch (LeaderboardFeed.BusyException) { say("osu! is busy. Try again in half a minute.", bad); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { say("Couldn't reach osu!. Check your internet connection and try again.", bad); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { say($"The key works, but couldn't be saved: {e.Message}", bad); }
        finally { if (!IsDisposed) save.Enabled = true; }
    }

    private void say(string words, Color colour) => (result.Text, result.ForeColor) = (words, colour);

    private static TextBox box(string name) => new() { Width = 290, BackColor = field, ForeColor = text, BorderStyle = BorderStyle.FixedSingle, AccessibleName = name, Margin = new Padding(0, 3, 0, 3) };
}
