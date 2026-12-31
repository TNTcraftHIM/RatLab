using System;
using System.Linq;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

// Rules of the board itself. The modules are registered here, so no bundled setting has to change.
internal static partial class Scenarios
{
    private static void CheckBoardRules()
    {
        Draw();
        if (!UiProbe.Expanded)
            Draw("panel");
        CheckResetOrder();
        CheckTabOwnerFirst();
        CheckSkippedModuleNotice();
    }

    // A switch that defaults to off hides its rows as soon as a reset turns it off.
    // Those rows have to be back at their defaults by then, also behind a second switch.
    private static void CheckResetOrder()
    {
        bool outer = false, inner = false;
        int amount = 3, deep = 3;
        void Rows(Panel panel)
        {
            outer = panel.Toggle("外层开关", outer, false);
            if (!outer)
                return;
            amount = panel.Step("外层数值", amount, 0, 9, 1, 1, 3);
            inner = panel.Toggle("里层开关", inner, false);
            if (inner)
                deep = panel.Step("里层数值", deep, 0, 9, 1, 1, 3);
        }
        void Change()
        {
            outer = inner = true;
            amount = deep = 7;
        }
        string Found() => $"found {outer}/{amount}/{inner}/{deep}";
        bool Clean() => !outer && !inner && amount == 3 && deep == 3;

        using (Panel.RegisterOptions("test.reset", "恢复顺序", Rows))
        {
            Draw();
            OpenTab("more");
            Pick("恢复顺序");
            Change();
            ResetEntry();
            Require(Clean(), "the reset of one entry also restores the rows behind the switches it turns off, " + Found());
            Change();
            ResetTab();
            Require(Clean(), "the reset of a tab also restores the rows behind the switches it turns off, " + Found());
            // Resetting everything would also touch the bundled settings, so try it where the test owns every row.
            if (_qol == null && _advanced == null)
                using (Panel.RegisterOptions("test.match", "本局", panel => panel.Tab("match", tab => tab.Card("test", card => card.Note("test")))))
                {
                    Change();
                    Draw();
                    ResetAll();
                    Require(Clean(), "resetting everything also restores the rows behind the switches it turns off, " + Found());
                }
            OpenTab("more");
            Recount();
            Require(!UiProbe.ChangedTabs.Contains(BoardText["tab.more"]) && UiProbe.Marks.Count == 0 &&
                !UiProbe.Buttons.Contains(BoardText["board.reset"]) && !UiProbe.Buttons.Contains(BoardText["board.reset-tab"]) &&
                (_qol != null || _advanced != null || UiProbe.ChangedTabs.Count == 0),
                "nothing on the reset tab counts as changed after the resets");
        }
        Draw();
    }

    // A mod with others filed under it gets a tab of its own. Its own page comes first on that tab,
    // whatever the order of the plugin GUIDs.
    private static void CheckTabOwnerFirst()
    {
        using (Panel.RegisterOptions("test.a-cart", null, "奶酪车", panel => panel.Note("cart"), "test.z-base"))
        using (Panel.RegisterOptions("test.z-base", "载具基座", panel => panel.Note("base")))
        {
            Draw();
            Require(Draw("tab:载具基座") && UiProbe.Tab == "载具基座", "a mod with another one filed under it opens its own tab");
            Require(UiProbe.Items.SequenceEqual(new[] { "载具基座", "奶酪车" }) && UiProbe.Pane == "载具基座",
                "the owner of a tab is listed first and shown first, found " + string.Join("/", UiProbe.Items));
        }
        Draw();
    }

    // When a host skips a module that exceeds the 32 KiB snapshot budget, the root-level notice
    // reaches the guest's board footer, follows language switches, and clears on a clean snapshot.
    private static void CheckSkippedModuleNotice()
    {
        var previous = NetworkManager.Singleton;
        var language = SokLoc.instance.CurrentLanguage;
        float time = Time.time;
        var canvas = GameCanvas.instance;
        try
        {
            canvas.SetScreen<GameScreen>();
            var guest = NetworkManager.Singleton = new NetworkManager { LocalClientId = 1 };
            Draw();
            var report = guest.CustomMessagingManager.Sent.Single();
            var host = NetworkManager.Singleton = new NetworkManager { IsHost = true };
            host.ConnectedClients.Add(0, new object());
            host.ConnectedClients.Add(1, new object());
            byte[] skippedPacket, cleanPacket, onlySkippedPacket = null;
            if (_qol == null && _advanced == null)
            {
                using (Panel.RegisterOptions("test.huge", "超大", p => p.Note(new string('x', 33000)), false))
                {
                    Draw();
                    host.CustomMessagingManager.Inject(1, report.Bytes, report.Channel);
                    Time.time += .375f;
                    Draw();
                    Time.time += .5f;
                    Draw();
                    onlySkippedPacket = host.CustomMessagingManager.Sent.Last(m => m.Id == 1).Bytes;
                }
            }
            using (Panel.RegisterOptions("test.kept", "保留", p => p.Note("kept"), false))
            {
                using (Panel.RegisterOptions("test.huge", "超大", p => p.Note(new string('x', 33000)), false))
                {
                    Draw();
                    host.CustomMessagingManager.Inject(1, report.Bytes, report.Channel);
                    Time.time += .375f;
                    Draw();
                    Time.time += .5f;
                    Draw();
                    skippedPacket = host.CustomMessagingManager.Sent.Last(m => m.Id == 1).Bytes;
                }
                Time.time += .375f;
                Draw();
                Time.time += .5f;
                Draw();
                cleanPacket = host.CustomMessagingManager.Sent.Last(m => m.Id == 1).Bytes;
            }
            string skippedRules = PublishedRules(skippedPacket);
            Require(skippedRules.StartsWith("P\t\t\nD\t", StringComparison.Ordinal) &&
                !skippedRules.Contains("test.huge") && skippedRules.Contains("P\ttest.kept\t"),
                "host snapshot skips the oversized module and writes the root-level limit notice");

            NetworkManager.Singleton = guest;
            Draw();
            var messages = guest.CustomMessagingManager;
            byte[] Rebind(byte[] packet)
            {
                var copy = (byte[])packet.Clone();
                Array.Copy(messages.Sent.Last().Bytes, 1, copy, 1, sizeof(uint));
                return copy;
            }
            if (onlySkippedPacket != null)
            {
                messages.Inject(0, Rebind(onlySkippedPacket), TestProtocol.Lobby);
                PressF8();
                Require(Panel.ReadOnly && UiProbe.Footer != null && UiProbe.Footer.Contains(BoardText["lobby.limit"]) &&
                    !UiProbe.Footer.Contains(BoardText["lobby.invalid"]),
                    "when every module exceeds the budget, the guest still sees the limit notice instead of invalid rules");
                PressF8();
            }
            messages.Inject(0, Rebind(skippedPacket), TestProtocol.Lobby);
            PressF8();
            Require(Panel.ReadOnly && UiProbe.Footer != null && UiProbe.Footer.Contains(BoardText["lobby.limit"]),
                "guest sees the skipped-module notice in the board footer");
            OpenTab("more");
            Require(UiProbe.Items.Contains("保留") && !UiProbe.Items.Contains("超大"),
                "guest still sees modules that fit alongside the footer notice");
            SokLoc.instance.CurrentLanguage = "English";
            Draw();
            Require(UiProbe.Footer != null && UiProbe.Footer.Contains(BoardText["lobby.limit"]) &&
                UiProbe.Footer.Contains("unavailable"),
                "the skipped-module footer notice follows guest language switches");
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            messages.Inject(0, Rebind(cleanPacket), TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Footer != null && UiProbe.Footer.StartsWith(BoardText["board.guest-note"], StringComparison.Ordinal) &&
                !UiProbe.Footer.Contains(BoardText["lobby.limit"]),
                "a clean snapshot clears the skipped-module notice from the guest footer");
            PressF8();
        }
        finally
        {
            SokLoc.instance.CurrentLanguage = language;
            NetworkManager.Singleton = previous;
            Time.time = time;
            canvas.SetScreen<LobbySettingsScreen>();
            Draw();
            if (!UiProbe.Expanded)
                Draw("panel");
        }
    }
}
