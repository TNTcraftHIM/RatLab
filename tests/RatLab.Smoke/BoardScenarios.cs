using System;
using System.Linq;
using System.Reflection;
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
        CheckFailedResetScope();
        CheckBoardIsolation();
        CheckSkippedModuleNotice();
    }

    // A provider can fail on the first page, inside a child, while accepting a reset or on an actual click.
    // End still runs exactly once and the original exception remains available to the developer.
    private static void CheckBoardIsolation()
    {
        var failure = new InvalidOperationException("faulty settings module");
        bool first = false, last = false, root = false, detail = false, reset = false;
        int failures = 0;
        void Fail()
        {
            failures++;
            throw failure;
        }
        void Broken(Panel p)
        {
            p.Note("partial");
            if (root)
                Fail();
            p.Page("Details", child =>
            {
                bool next = child.Toggle("Broken switch", detail || reset, false);
                if (detail || (reset && !next) || child.Button("Fail here"))
                    Fail();
            });
        }
        void CheckFrame(Action frame)
        {
            int ends = UiProbe.PanelEnds;
            failures = 0;
            ExpectCallbackFailure(frame, failure);
            Require(failures == 1 && UiProbe.PanelEnds == ends + 1, "one failed callback per board draw, with one End");
        }
        using (Panel.RegisterOptions("test.first", "First", p => first = p.Toggle("Working switch", first, false)))
        using (Panel.RegisterOptions("test.middle", "Broken", Broken))
        using (Panel.RegisterOptions("test.third", "Last", p => last = p.Toggle("Another switch", last, false)))
        {
            OpenTab("more");
            Pick("First");
            reset = true;
            Recount();
            Require(UiProbe.Marks.ContainsKey("Broken"), "the provider initially contributes a changed option");
            reset = false;
            root = true;
            CheckFrame(() => Draw());
            Require(!UiProbe.ChangedTabs.Contains(BoardText["tab.more"]), "a failed scan clears the stale change mark");
            CheckFrame(() => Draw("Working switch"));
            Require(first && UiProbe.Items.SequenceEqual(new[] { "First", "Broken", "Last" }),
                "a failed scan keeps the registered list stable and other modules editable");
            CheckFrame(() => Draw("tab:" + BoardText["tab.players"]));
            Require(UiProbe.Tab == BoardText["tab.players"], "a failed scan cannot block another tab");
            var second = new InvalidOperationException("another failed provider");
            using (Panel.RegisterOptions("test.second", "Second", _ => throw second))
            {
                try
                {
                    Draw();
                    throw new InvalidOperationException("missing board failures");
                }
                catch (TargetInvocationException error) when (error.InnerException is AggregateException both)
                {
                    Require(both.InnerExceptions.Count == 2 && both.InnerExceptions.Contains(failure) &&
                        both.InnerExceptions.Contains(second) && UiProbe.Tab == BoardText["tab.players"],
                        "independent failures retain both causes after completing the frame");
                }
            }
            root = false;
            OpenTab("more");
            first = false;
            detail = true;
            CheckFrame(Recount);
            Require(!UiProbe.ChangedTabs.Contains(BoardText["tab.more"]) && !UiProbe.Marks.ContainsKey("Broken") &&
                !UiProbe.Buttons.Contains(BoardText["board.reset-tab"]), "a failed audit contributes no partial changes");
            detail = false;
            reset = first = last = true;
            Recount();
            Require(Draw(BoardText["board.reset-tab"]) && Draw(BoardText["board.confirm"]), "confirm the tab reset");
            CheckFrame(() => Draw());
            Require(!first && !last, "a failed reset does not block the entries on either side of it");
            reset = false;
            Pick("Broken");
            CheckFrame(() => Draw("Fail here"));
            Require(UiProbe.Items.Contains("Last"), "a failed click leaves later entries reachable");
            Draw();
            Require(failures == 1, "the board does not replay a failed click");
            first = reset = true;
            Recount();
            root = true;
            CheckFrame(() => Draw(BoardText["board.reset"]));
            Require(UiProbe.Pane == "Broken" && UiProbe.PageRows.Count == 0 && !UiProbe.Buttons.Contains(BoardText["board.reset"]),
                "only the registered heading remains, without an incomplete page or reset key");
            root = reset = false;
            Draw();
            Require(first, "the failed pane's reset click cannot move to a different module");
        }
        Recount();
    }

    // A temporarily unavailable parent or child is still registered. Its peer cannot move into a pending More reset.
    private static void CheckFailedResetScope()
    {
        var failure = new InvalidOperationException("linked module failed");
        bool? failOwner = null;
        bool parent = true, child = true, other = true;
        void Provider(Panel panel, bool owner)
        {
            if (failOwner == owner)
                throw failure;
            if (owner)
                parent = panel.Toggle("Parent option", parent, false);
            else
                child = panel.Toggle("Child option", child, false);
        }
        using (Panel.RegisterOptions("test.base", "Base", panel => Provider(panel, true)))
        using (Panel.RegisterOptions("test.cart", null, "Cart", panel => Provider(panel, false), "test.base"))
        using (Panel.RegisterOptions("test.other", "Other", panel => other = panel.Toggle("Other option", other, false)))
        {
            OpenTab("more");
            foreach (bool owner in new[] { true, false })
            {
                other = true;
                Recount();
                Require(Draw(BoardText["board.reset-tab"]) && Draw(BoardText["board.confirm"]), "confirm the More reset");
                failOwner = owner;
                ExpectCallbackFailure(() => Draw(), failure);
                Require(parent && child && !other && UiProbe.Tabs.Contains("Base"),
                    "the registered tab stays outside More when its " + (owner ? "owner" : "child") + " fails");
                failOwner = null;
            }
        }
        Recount();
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
            using var local = Panel.RegisterOptions("test.kept", "Local", _ => throw new InvalidOperationException("local callback"));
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
            Pick("保留");
            Require(Panel.ReadOnly && UiProbe.Notes.Contains("kept"), "the guest replays the host page without calling local options");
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
