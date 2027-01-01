using System;
using System.Linq;
using System.Text;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckGuestPanel()
    {
        var canvas = GameCanvas.instance;
        string manifest = string.Join("|", Chainloader.PluginInfos.Keys.OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => id + "=" + Panel.Version));
        CheckLoadingReports(manifest);
        if (_config != null && _advanced != null)
            CheckExtensionNotes();
        var guest = new NetworkManager { LocalClientId = 1 };
        NetworkManager.Singleton = guest;
        Draw();
        var sent = guest.CustomMessagingManager.Sent;
        var report = sent.Single();
        Require(report.Channel == TestProtocol.Lobby && report.Id == 0 && report.Bytes[0] == 1 &&
            BitConverter.ToUInt32(report.Bytes, 1) != 0 && Encoding.UTF8.GetString(report.Bytes, 5, report.Bytes.Length - 5) == manifest,
            "every plugin combination reports its actual loaded modules to the host on the lobby channel");
        bool menu = _config != null;
        Require(!UiProbe.Visible && UiProbe.LobbyNote == menu, "guests with Config see the lobby shortcut");
        canvas.SetScreen<PauseScreen>();
        Draw();
        Require(!UiProbe.Visible && !Panel.ReadOnly, "opening the ordinary pause menu does not opt into guest settings");
        canvas.SetScreen<GameScreen>();
        canvas.TransitionScreen.InTransition = true;
        PressF8();
        Require(canvas.CurrentScreen is GameScreen && !Panel.OpenSettings(), "guests cannot open rules during a transition");
        canvas.TransitionScreen.InTransition = false;
        PressF8();
        if (menu)
        {
            Require(canvas.CurrentScreen is PauseScreen && UiProbe.Visible && UiProbe.Expanded && Panel.ReadOnly &&
                !((Panel)_api).Hosting && !UiProbe.LobbyNote, "F8 opens read-only guest rules on the pause screen");
            Require(UiProbe.Footer == BoardText["lobby.wait"] && UiProbe.Tabs.SequenceEqual(new[] { BoardText["tab.players"] }) &&
                UiProbe.Toggles.Count == 0 && UiProbe.Steps.Count == 0,
                "before the first snapshot a guest sees a waiting message in the footer instead of their local settings");
            PressF8();
            Require(canvas.CurrentScreen is GameScreen && !UiProbe.Visible && !UiProbe.Expanded,
                "F8 closes the guest view without entering native host settings");
            Require(Draw("lobby note") && canvas.CurrentScreen is PauseScreen, "the guest shortcut also opens the pause screen");
            Draw();
            Require(Panel.ReadOnly && UiProbe.Visible && UiProbe.Expanded,
                "a lobby note request survives the frame in which it opens guest rules");
            PressF8();
        }
        else
            Require(canvas.CurrentScreen is GameScreen && !UiProbe.Visible && !Panel.OpenSettings(),
                "status reporting alone does not install a settings UI");
        canvas.SetScreen<LobbySettingsScreen>();
        Draw();
        Require(!UiProbe.Visible && sent.Count == 1, "guests cannot edit native host settings or send clicks as requests");
        canvas.SetScreen<GameScreen>();

        var host = new NetworkManager { IsHost = true };
        for (ulong id = 0; id <= 4; id++)
            host.ConnectedClients.Add(id, new object());
        NetworkManager.Singleton = host;
        var enabled = (ConfigEntry<bool>)_advanced?.Config.Items[("Match", "Enabled")];
        // Exercise the actual Choice wire format without loading a map or running Rooms callbacks on the guest.
        int expansion = 0, map = 0;
        bool manual = false;
        var rooms = new TextTable(typeof(Scenarios), "rooms");
        string[] mapsByKey =
        {
            "rooms.gravity-layout", "rooms.furniture-layout", "rooms.storm-layout",
            "rooms.mirror-layout", "rooms.flooded-layout", "rooms.unfinished-layout"
        };
        void MapRows(Panel panel)
        {
            panel.Choice(rooms, "rooms.choose", manual ? 2 : expansion > 0 ? 3 : 0,
                new[] { "rooms.off", "rooms.random-reorder", "rooms.manual", "rooms.expansion" }, initial: 0);
            if (manual)
            {
                map = panel.Choice(rooms, "rooms.map", map, mapsByKey, initial: 0);
                panel.Button(rooms["rooms.browse-open"]);
                return;
            }
            if (expansion > 0)
                panel.Choice(rooms, "rooms.annex", expansion, new[] { "rooms.random", "rooms.store", "rooms.office",
                    "rooms.sorting", "rooms.turned-store", "rooms.turned-office", "rooms.pantry" }, initial: 0);
            panel.Choice(rooms, "rooms.screen", 0,
                new[] { "rooms.no-screen", "rooms.random", "rooms.screen-west", "rooms.screen-east" }, initial: 0);
        }
        using var maps = menu && enabled != null ? Panel.RegisterOptions("ratlab.rooms", rooms, "rooms.menu",
            panel => panel.Tab(Panel.TabMaps, tab => tab.Card("rooms", MapRows))) : null;
        if (enabled != null)
        {
            var tasks = MatchOption("Tasks");
            Require(enabled.DefaultValue && enabled.Value && tasks.DefaultValue && tasks.Value &&
                MatchOption("CageCheck").Value && MatchOption("FillRoles").Value &&
                MatchOption("GoalOvens").Value && MatchOption("GoalToilets").Value && MatchOption("GoalHeist").Value &&
                MatchOption("GoalPaper").Value && MatchOption("GoalFlour").Value && MatchOption("GoalNapkins").Value &&
                MatchOption("GoalRelight").Value && MatchOption("GoalLock").Value && MatchOption("PoisonAlarm").Value &&
                MatchOption("FastPoison").Value && JobSwitch(Job.Wisp).Value,
                "roles and task variants start enabled with all seven approved goals, task lock and both poison aids on");
            enabled.Value = false;
            Require(tasks.Value, "disabling roles after binding leaves task variants enabled");
            enabled.Value = true;
        }
        int? roleSaves = _advanced?.Config.Saves, roomSaves = _qol?.Config.Saves;
        Draw();
        Require(!guest.CustomMessagingManager.Registered(TestProtocol.Lobby) && guest.DisconnectSubscribers == 0 &&
            host.CustomMessagingManager.Registered(TestProtocol.Lobby), "a host does not inherit the prior guest registration");
        host.CustomMessagingManager.Inject(1, report.Bytes, report.Channel);
        Time.time = 1;
        Draw();
        Time.time = 2;
        Draw();
        Require(roleSaves == _advanced?.Config.Saves && roomSaves == _qol?.Config.Saves,
            "background listing leaves host files alone");
        var replies = host.CustomMessagingManager.Sent;
        Require(replies.Count > 0 && replies.All(packet => packet.Channel == TestProtocol.Lobby && packet.Id == 1 &&
            packet.Delivery == NetworkDelivery.ReliableFragmentedSequenced && packet.Bytes[0] == 2 &&
            BitConverter.ToUInt32(packet.Bytes, 1) == BitConverter.ToUInt32(report.Bytes, 1)),
            "host snapshots reach only clients who reported, including when no Config renderer is installed");
        var snapshot = replies.Last().Bytes;
        byte[] changed = null, tasksOnly = null, compact = null, disabled = null, mapPacket = null, budgetPacket = null;
        if (enabled != null)
        {
            MatchOption("FillRoles").Value = false;
            MatchOption("RandomPhone").Value = false;
            MatchOption("CageCheck").Value = false;
            MatchOption("ExpandedGoals").Value = false;
            MatchOption("GoalOvens").Value = false;
            MatchOption("GoalHeist").Value = false;
            MatchOption("GoalRelight").Value = false;
            MatchOption("GoalFlour").Value = false;
            MatchOption("PoisonAlarm").Value = true;
            MatchOption("FastPoison").Value = true;
            JobSwitch(Job.Wisp).Value = false;
            JobSwitch(Job.Tarot).Value = StyleOption(ChefStyle.Gambler).Value = false;
            Chance(TarotCard.Angel).Value = 5;
            Chance(TarotCard.Death).Value = 0;
            foreach (var p in Presets)
                p.Entry.Value = p.Edited;
            expansion = 2;
            Time.time = 2.375f;
            Draw();
            Time.time = 2.875f;
            Draw();
            Time.time = 3.375f;
            Draw();
            changed = replies.Last().Bytes;
            string rules = PublishedRules(changed);
            int taskMaster = rules.IndexOf("F\tratlab.advanced/match/host.tasks\t任务异化\t1\td=1", StringComparison.Ordinal);
            const string taskTab = "ratlab.advanced/tasks";
            int taskPage = rules.IndexOf($"P\t{taskTab}\t任务\tt=tasks", StringComparison.Ordinal);
            int extra = rules.IndexOf($"F\t{taskTab}/host.expanded-goals\t", StringComparison.Ordinal);
            int sites = rules.IndexOf($"F\t{taskTab}/host.goals\t", StringComparison.Ordinal);
            Require(taskMaster >= 0 && taskPage > taskMaster && taskPage < extra && extra < sites,
                "the lobby preserves the task tab path and publishes the extra pool before the shuffled sites");
            Require(Encoding.UTF8.GetByteCount(rules) <= 32 * 1024 && Presets.All(p =>
                rules.Contains($"\t{p.Edited}\t{p.Scale}\td={p.Initial}\t@{p.Caption}\n") && p.Entry.Value == p.Edited) &&
                Cards.All(card => rules.Contains($"\t{CustomChance(card)}\t1\td={CardInitial(card)}\t@tarot:{card.ToString().ToLowerInvariant()}.name\n")),
                "the 32 KiB lobby snapshot contains every skill and all fifteen translated effective percentages with defaults");
            compact = CheckCompactNotes(host, manifest, rules, out disabled);
            Chance(TarotCard.Angel).Value = Chance(TarotCard.Death).Value = TarotOdds.Auto;
            foreach (var p in Presets)
                p.Entry.Value = p.Initial;
            MatchOption("RandomPhone").Value = true;
            MatchOption("CageCheck").Value = true;
            MatchOption("ExpandedGoals").Value = true;
            MatchOption("GoalOvens").Value = true;
            MatchOption("GoalHeist").Value = true;
            MatchOption("GoalRelight").Value = true;
            MatchOption("GoalFlour").Value = true;
            MatchOption("PoisonAlarm").Value = false;
            MatchOption("FastPoison").Value = false;
            JobSwitch(Job.Wisp).Value = true;
            JobSwitch(Job.Tarot).Value = StyleOption(ChefStyle.Gambler).Value = true;
            Require(!snapshot.SequenceEqual(changed), "the host republishes changed rules while the menu is closed");
            enabled.Value = false;
            MatchOption("GoalLock").Value = true;
            expansion = 1;
            Time.time += .375f;
            Draw();
            Time.time += .5f;
            Draw();
            tasksOnly = replies.Last().Bytes;
            Require(!changed.SequenceEqual(tasksOnly), "disabling only roles republishes the task-only preset");
            enabled.Value = true;
            MatchOption("FillRoles").Value = true;
            MatchOption("GoalLock").Value = false;
            budgetPacket = CheckSettingsBudget(host, maps != null);
            if (maps != null)
            {
                manual = true;
                mapPacket = CheckMapChoices(host, rooms, mapsByKey);
                manual = false;
            }
        }
        if (menu)
            CheckHostReports(host, manifest);
        if (enabled != null)
        {
            enabled.Value = false;
            MatchOption("Tasks").Value = false;
            if (menu)
                CheckGuestWithoutAdvanced(changed, compact);
        }
        NetworkManager.Singleton = guest;
        Time.time = 6;
        Draw();
        Require(!host.CustomMessagingManager.Registered(TestProtocol.Lobby) && host.DisconnectSubscribers == 0 &&
            sent.Count == 2, "rejoining the lobby replaces the host binding and requests a fresh snapshot");
        if (menu)
            ReplayGuestRules(guest, snapshot, changed, tasksOnly, compact, disabled, mapPacket, budgetPacket, enabled);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Require(sent.Count == (menu ? 2 : 3) && (menu || sent[1].Bytes.SequenceEqual(sent[2].Bytes)),
            "only an unacknowledged guest repeats its exact lobby report when the load starts");
        Require(!guest.CustomMessagingManager.Registered(TestProtocol.Lobby) && guest.DisconnectSubscribers == 0 &&
            Game.CurrentGameState.Subscribers == 1, "loading keeps only the state listener after releasing the lobby channel");
        NetworkManager.Singleton = Net;
        if (enabled != null)
            enabled.Value = MatchOption("Tasks").Value = true;
        Time.time = 0;
        Game.CurrentGameState.Value = GameState.InLobby;
        Require(Game.CurrentGameState.Subscribers == 0, "the cancelled guest load is detached before the next lobby draw");
        canvas.SetScreen<GameScreen>();
        Draw();
    }

    [LobbyModule]
    private sealed class ReportingExtension : BepInEx.BaseUnityPlugin { }

    private static void CheckExtensionNotes()
    {
        const string id = "example.notes", version = "1.2.3";
        var previous = NetworkManager.Singleton;
        var language = SokLoc.instance.CurrentLanguage;
        float time = Time.time;
        var words = new TextTable(typeof(Scenarios), "rooms");
        Chainloader.PluginInfos.Add(id, new BepInEx.PluginInfo
        {
            Instance = new ReportingExtension(),
            Metadata = new BepInEx.BepInPlugin(id, "Notes", version)
        });
        try
        {
            // Both sides report the same plugin, but only the host registers its settings and dictionary.
            var guest = NetworkManager.Singleton = new NetworkManager { LocalClientId = 1 };
            Draw();
            var report = guest.CustomMessagingManager.Sent.Single();
            var host = NetworkManager.Singleton = new NetworkManager { IsHost = true };
            host.ConnectedClients.Add(0, new object());
            host.ConnectedClients.Add(1, new object());
            string title = words["rooms.manual"], note = words["rooms.swap-note"];
            byte[] packet;
            using (Panel.RegisterOptions(id, words, "rooms.manual", p => p.Note(words.Label("rooms.swap-note"))))
            {
                Draw();
                host.CustomMessagingManager.Inject(1, report.Bytes, report.Channel);
                Require(Panel.AllClientsReportModule(id, version), "the external plugin is present on both peers");
                Time.time += .375f;
                Draw();
                Time.time += .5f;
                Draw();
                packet = host.CustomMessagingManager.Sent.Last(m => m.Id == 1).Bytes;
            }
            // As in ReplayGuestRules, only the token changes when switching back to the guest in one CLR.
            NetworkManager.Singleton = guest;
            SokLoc.instance.CurrentLanguage = "English";
            Draw();
            var messages = guest.CustomMessagingManager;
            Array.Copy(messages.Sent.Last().Bytes, 1, packet, 1, sizeof(uint));
            messages.Inject(0, packet, TestProtocol.Lobby);
            PressF8();
            Require(Panel.ReadOnly && UiProbe.Tabs.Contains(BoardText["tab.match"]) && UiProbe.Tabs.Contains(BoardText["tab.more"]) &&
                UiProbe.Toggles.ContainsKey("Versus roles"),
                "a reported extension without a guest page cannot invalidate the other modules");
            OpenTab("more");
            Require(UiProbe.Items.Contains(title) && UiProbe.Pane == title,
                "the unreported guest extension opens under More with the host's title");
            string rules = PublishedRules(packet);
            Require(UiProbe.Notes.Contains(note) && rules.Contains($"D\t{note}\t@rooms.swap-note\n") &&
                rules.Contains("D\t\t@fighter:fighter.note\n"),
                "external notes retain host text and translation tags while bundled notes stay compact");
            using (Panel.RegisterOptions(id, words, "rooms.manual", _ => throw new InvalidOperationException("guest callback")))
            {
                Draw();
                Require(UiProbe.Pane == words["rooms.manual"] && UiProbe.Notes.Contains(words["rooms.swap-note"]) && !UiProbe.Notes.Contains(note),
                    "registering the guest dictionary translates the same snapshot without another packet");
            }
            Draw();
            Require(UiProbe.Pane == title && UiProbe.Notes.Contains(note), "removing the guest dictionary restores the host's note");
            PressF8();
        }
        finally
        {
            Chainloader.PluginInfos.Remove(id);
            SokLoc.instance.CurrentLanguage = language;
            NetworkManager.Singleton = previous;
            Time.time = time;
        }
    }

    private static void CheckLoadingReports(string manifest)
    {
        byte[] Report(bool sawLobby, bool stateFirst)
        {
            var guest = NetworkManager.Singleton = new NetworkManager { LocalClientId = 1 };
            var messages = guest.CustomMessagingManager;
            Game.CurrentGameState.Value = GameState.InLobby;
            if (sawLobby)
                Invoke(_api, "LateUpdate");
            if (stateFirst)
                Game.CurrentGameState.Value = GameState.InitializingGame;
            Game.StartLoadLevelClientRpc();
            Game.StartLoadLevelClientRpc();
            if (!stateFirst)
                Game.CurrentGameState.Value = GameState.InitializingGame;
            Invoke(_api, "LateUpdate");
            var sent = messages.Sent;
            Require(sent.Count == (sawLobby ? 2 : 1) && sent.All(p => p.Channel == TestProtocol.Lobby &&
                p.Id == NetworkManager.ServerClientId && p.Bytes.SequenceEqual(sent[0].Bytes)) &&
                sent[0].Bytes[0] == 1 && BitConverter.ToUInt32(sent[0].Bytes, 1) != 0 &&
                Encoding.UTF8.GetString(sent[0].Bytes, 5, sent[0].Bytes.Length - 5) == manifest &&
                !messages.Registered(TestProtocol.Lobby) && guest.DisconnectSubscribers == 0 && Game.CurrentGameState.Subscribers == 1,
                $"one report survives duplicate load RPCs with only the state listener (lobby={sawLobby}, state first={stateFirst})");
            int count = sent.Count;
            Game.CurrentGameState.Value = stateFirst ? GameState.InLobby : GameState.InGame;
            Require(Game.CurrentGameState.Subscribers == 0 && sent.Count == count,
                "ending the guest load releases the state listener without another report");
            return sent[0].Bytes;
        }

        // Exercise the actual patched RPC on each side, preserving the guest's bytes across simulated connections.
        var original = NetworkManager.Singleton;
        try
        {
            Report(sawLobby: true, stateFirst: false);
            Report(sawLobby: false, stateFirst: false);
            var report = Report(sawLobby: false, stateFirst: true);
            var host = NetworkManager.Singleton = new NetworkManager { IsHost = true };
            Game.CurrentGameState.Value = GameState.InitializingGame;
            host.ConnectedClients.Add(0, new object());
            host.ConnectedClients.Add(1, new object());
            var messages = host.CustomMessagingManager;
            Game.StartLoadLevelClientRpc();
            Require(messages.Registered(TestProtocol.Lobby) && !Panel.AllClientsReportModule(Panel.Id, Panel.Version),
                "a host that missed the lobby waits for the original connection's report");
            messages.Inject(1, report, TestProtocol.Lobby);
            Game.StartLoadLevelClientRpc();
            ReportModules(host, 1, "ratlab.api=0.0.55");
            Require(Panel.AllClientsReportModule(Panel.Id, Panel.Version) && messages.Sent.Count == 0,
                "a repeated load and a conflicting late report cannot replace the first valid report or broadcast settings");
            host.ConnectedClients[1] = new object();
            messages.Inject(1, report, TestProtocol.Lobby);
            Require(!Panel.AllClientsReportModule(Panel.Id, Panel.Version),
                "a different connection on the same seat cannot inherit or resubmit that loading report");
            Game.CurrentGameState.Value = GameState.InLobby;
            Require(!messages.Registered(TestProtocol.Lobby) && Game.CurrentGameState.Subscribers == 0,
                "cancelling the load unregisters the temporary host listener");
        }
        finally
        {
            Game.CurrentGameState.Value = GameState.InLobby;
            NetworkManager.Singleton = original;
        }
    }

    private static string PublishedRules(byte[] packet)
    {
        string body = Encoding.UTF8.GetString(packet, 5, packet.Length - 5);
        return body.Substring(body.IndexOf("\n\n", StringComparison.Ordinal) + 2);
    }

    private static void ReportModules(NetworkManager host, ulong id, string modules)
    {
        byte[] packet = new byte[] { 1 }.Concat(BitConverter.GetBytes((uint)id)).Concat(Encoding.UTF8.GetBytes(modules)).ToArray();
        host.CustomMessagingManager.Inject(id, packet, TestProtocol.Lobby);
    }

    private static int CardInitial(TarotCard card) =>
        Chance(card).Value == TarotOdds.Auto ? CustomChance(card) : TarotOdds.Default[card];

    private static (string Page, string Key)[] GuestRolePages(bool rats)
    {
        var names = new TextTable(_advanced.GetType(), "roles");
        var keys = rats ? JobDraw.Roles.Select(job => job.ToString()) : JobDraw.Styles.Select(style => style.ToString());
        string prefix = rats ? "job." : "style.";
        return keys.Select(key =>
        {
            var role = Registered(key);
            return (role != null ? role.Words[role.Name] : names[prefix + key.ToLowerInvariant()], key);
        }).ToArray();
    }

    private static byte[] CheckCompactNotes(NetworkManager host, string manifest, string original, out byte[] disabled)
    {
        const string marker = "D\t\t@fighter:fighter.note\n";
        string full = "D\t" + Registered("Fighter").Words["fighter.note"];
        var replies = host.CustomMessagingManager.Sent;
        Require(original.Contains(full) && !original.Contains("D\t\t@"),
            "a peer who has not reported needs the host's full descriptions");
        byte[] Compact(bool off = false)
        {
            int start = replies.Count;
            Time.time += .375f;
            Draw();
            Time.time += .5f;
            Draw();
            var packet = replies.Skip(start).LastOrDefault(m => m.Id == 1).Bytes;
            Require(packet != null, "matching reports publish a fresh snapshot for an existing guest");
            string rules = PublishedRules(packet);
            string bit = off ? "0" : "1";
            Require(rules.Contains(marker) && !rules.Contains(full) &&
                rules.Contains(off ? "D\t\t@rats.off\n" : "D\t\t@rats.draw,2,2\n") &&
                rules.Contains($"F\tratlab.advanced/match/host.enabled\t职业对抗\t{bit}\td=1\t@host.enabled\n") &&
                rules.Contains($"F\tratlab.advanced/match/host.tasks\t任务异化\t{bit}\td=1\t@host.tasks\n") &&
                Encoding.UTF8.GetByteCount(rules) <= 32 * 1024 &&
                Presets.All(p => rules.Contains($"\t{p.Edited}\t{p.Scale}\td={p.Initial}\t@{p.Caption}\n")) &&
                Cards.All(card => rules.Contains($"\t{CustomChance(card)}\t1\td={CardInitial(card)}\t@tarot:{card.ToString().ToLowerInvariant()}.name\n")),
                "matched guests receive compact descriptions, complete skill rows and all fifteen effective percentages");
            return packet;
        }

        for (ulong id = 2; id <= 4; id++)
            ReportModules(host, id, manifest);
        var compact = Compact();
        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var saved = (roles.Value, tasks.Value);
        try
        {
            roles.Value = tasks.Value = false;
            int writes = _advanced.Config.Saves;
            disabled = Compact(off: true);
            Require(!roles.Value && !tasks.Value && _advanced.Config.Saves == writes,
                "publishing the disabled preset never turns a feature on or saves over the host's values");
        }
        finally
        {
            (roles.Value, tasks.Value) = saved;
        }
        Compact();
        foreach (string peer in new[]
        {
            string.Join("|", manifest.Split('|').Where(row => !row.StartsWith("ratlab.advanced=", StringComparison.Ordinal))),
            manifest.Replace("ratlab.advanced=" + Panel.Version, "ratlab.advanced=0.0.55"),
            manifest.Replace("ratlab.api=" + Panel.Version, "ratlab.api=0.0.55")
        })
        {
            host.ConnectedClients.Add(5, new object());
            int start = replies.Count;
            ReportModules(host, 5, peer);
            // The newcomer arrives after capture. Check its first reply, even if a second draw repairs a stale snapshot.
            Time.time += .5f;
            Draw();
            Draw();
            var reply = replies.Skip(start).FirstOrDefault(m => m.Id == 5).Bytes;
            Require(reply != null, "a new peer receives a snapshot after the host refreshes the listing");
            string first = PublishedRules(reply);
            Require(first.Contains(full) && !first.Contains(marker) && first.Contains("@skill.chef-cd") &&
                Encoding.UTF8.GetByteCount(first) <= 32 * 1024,
                "the first reply to a missing or mismatched module carries usable host text");
            host.Disconnect(5);
            Compact();
        }
        for (ulong id = 2; id <= 4; id++)
        {
            host.Disconnect(id);
            host.ConnectedClients.Add(id, new object());
        }
        return compact;
    }

    private static byte[] CheckSettingsBudget(NetworkManager host, bool maps)
    {
        using var large = Panel.RegisterOptions("a.large", "Large", p => p.Note(new string('x', 26000)), false);
        using var small = Panel.RegisterOptions("b.small", "Small", p => p.Toggle("Extra", true), false);
        Time.time += .375f;
        Draw();
        Time.time += .5f;
        Draw();
        byte[] packet = host.CustomMessagingManager.Sent.Last().Bytes;
        string rules = PublishedRules(packet);
        int first = rules.IndexOf("P\tb.small\t", StringComparison.Ordinal);
        Require(Encoding.UTF8.GetByteCount(rules) <= 32768 && rules.StartsWith("P\t\t\nD\t") &&
            !rules.Contains("a.large") && first >= 0 && first < rules.IndexOf("P\tratlab.advanced\t", StringComparison.Ordinal) &&
            rules.Contains("P\tratlab.qol\t") == (_qol != null) && rules.Contains("P\tratlab.rooms\t") == maps &&
            rules.Contains("B\tExtra\t1\n") && rules.Contains("@skill.chef-cd"),
            "an earlier large extension cannot crowd out bundled settings; smaller modules stay in menu order");
        return packet;
    }

    private static byte[] CheckMapChoices(NetworkManager host, TextTable words, string[] keys)
    {
        PressF8();
        OpenTab("maps");
        Require(UiProbe.MapChoices.Count == 6 && UiProbe.MapChoices[1] == "每晚都不一样" &&
            UiProbe.MapChoices.SequenceEqual(keys.Select(key => words[key])) &&
            UiProbe.Notes.Contains("失重厅") && !Draw("地图-"), "all six map names reach the host in manual order");
        for (int index = 1; index < keys.Length; index++)
            Require(Draw("地图+") && UiProbe.Steps["地图"] == index && UiProbe.Notes.Contains(words[keys[index]]),
                $"the host can select map {index + 1}");
        Require(!Draw("地图+") && UiProbe.Buttons.Contains(words["rooms.browse-open"]), "the host can browse from the final map");
        int last = keys.Length - 1;
        string saved = keys[last];
        try
        {
            keys[last] = keys[0];
            Draw();
            Require(UiProbe.Notes.Contains("失重厅") && !UiProbe.Notes.Contains("没画完的餐厅"),
                "a provider can replace a key in the same choice array without retaining the previous label");
            SokLoc.instance.CurrentLanguage = "English";
            Draw();
            Require(UiProbe.Steps["Map"] == last && UiProbe.MapChoices[1] == "Different Every Night" &&
                UiProbe.MapChoices.SequenceEqual(keys.Select(key => words[key])) &&
                UiProbe.Notes.Contains("Gravity Hall"), "switching language resolves the current keys at the same index");
            keys[last] = saved;
            Draw();
            Require(UiProbe.Notes.Contains("Unfinished Diner") && UiProbe.Buttons.Contains(words["rooms.browse-open"]),
                "restoring the original key updates the displayed English name");
        }
        finally
        {
            keys[last] = saved;
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        }
        Draw();
        Require(UiProbe.Notes.Contains("没画完的餐厅"), "the final map remains selected after switching back");
        PressF8();
        var sent = host.CustomMessagingManager.Sent;
        int start = sent.Count;
        Time.time += .375f;
        Draw();
        Time.time += .5f;
        Draw();
        var packet = sent.Skip(start).Last(m => m.Id == 1).Bytes;
        string rules = PublishedRules(packet);
        Require(rules.Contains("C\t地图\t没画完的餐厅\tm=1\t@rooms.map|rooms.unfinished-layout\n") &&
            !rules.Contains(words["rooms.browse-open"]) && !rules.Contains("失重厅") && Encoding.UTF8.GetByteCount(rules) <= 32 * 1024,
            "the host publishes the chosen map without the map browser button or unselected maps");
        return packet;
    }

    private static void CheckGuestWithoutAdvanced(byte[] snapshot, byte[] compact)
    {
        const string id = "ratlab.advanced";
        var plugin = Chainloader.PluginInfos[id];
        Chainloader.PluginInfos.Remove(id);
        var guest = new NetworkManager { LocalClientId = 1 };
        try
        {
            NetworkManager.Singleton = guest;
            SokLoc.instance.CurrentLanguage = "English";
            Draw();
            var messages = guest.CustomMessagingManager;
            var report = messages.Sent.Single().Bytes;
            string own = Encoding.UTF8.GetString(report, 5, report.Length - 5);
            Require(!own.Contains(id), "the returning guest reports no Advanced plugin");
            // Rebind only this guest's token and manifest. Keep the host's actual tagged settings.
            void Receive(byte[] packet)
            {
                string body = Encoding.UTF8.GetString(packet, 5, packet.Length - 5);
                int start = body.IndexOf("\n1\t", StringComparison.Ordinal) + 3;
                int end = body.IndexOf('\n', start);
                byte[] rebound = packet.Take(1).Concat(report.Skip(1).Take(sizeof(uint)))
                    .Concat(Encoding.UTF8.GetBytes(body.Substring(0, start) + own + body.Substring(end))).ToArray();
                messages.Inject(0, rebound, TestProtocol.Lobby);
            }
            Receive(compact);
            PressF8();
            OpenTab("match");
            Require(Panel.ReadOnly && UiProbe.Tab == "Match" &&
                UiProbe.Notes.Contains(BoardText.Format("lobby.unread", 1)),
                "a missing dictionary marks a compact note unread instead of silently erasing it");
            Receive(snapshot);
            Draw();
            Require(UiProbe.Tab == "Match" && UiProbe.Tabs.Contains("Rats") && UiProbe.Tabs.Contains("Tasks") &&
                UiProbe.Toggles.ContainsKey("职业对抗") && !UiProbe.Notes.Contains(BoardText.Format("lobby.unread", 1)) &&
                (_qol == null || UiProbe.Steps.ContainsKey("Player limit")),
                "only the missing module falls back to the host's language");
            Require(!UiProbe.Toggles["全员职业"] && UiProbe.Steps["药夹毒发（秒）"] == 45 && !Draw("药夹毒发（秒）+") &&
                UiProbe.Footer != null && UiProbe.Footer.StartsWith(BoardText["board.guest-note"], StringComparison.Ordinal) &&
                messages.Sent.Count == 1,
                "the fallback keeps the host's numeric preset read-only and the guest's own tab and footer language");
            PressF8();
        }
        finally
        {
            Chainloader.PluginInfos.Add(id, plugin);
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        }
    }

    private static void CheckHostReports(NetworkManager host, string manifest)
    {
        void Report(ulong id, string modules) => ReportModules(host, id, modules);

        string older = manifest.Replace("ratlab.api=" + Panel.Version, "ratlab.api=0.0.16");
        Report(2, older);
        Report(3, string.Join("|", manifest.Split('|').Where(item => !item.StartsWith("ratlab.config="))));
        string[] all = { "ratlab.advanced", "ratlab.api", "ratlab.config", "ratlab.qol", "ratlab.rooms", "ratlab.rooms.extra" };
        Report(4, string.Join("|", all.Select(id => id + "=" + Panel.Version)));
        for (ulong id = 5; id <= 9; id++)
            host.ConnectedClients.Add(id, new object());
        var savedNames = (Scout.UserNameVar.Value, Other.UserNameVar.Value, Chef.UserNameVar.Value);
        Scout.UserNameVar.Value = new("Luna\n\u202e星");
        Other.UserNameVar.Value = new("Milo");
        Chef.UserNameVar.Value = new("Chef");
        try
        {
            PressF8();
            Require(UiProbe.Status == "10 人 · 5 人已上报 · 未检测到 5 · 未上报 1 · 版本不同 1" && UiProbe.StatusAlert &&
                !UiProbe.Status.Contains("Luna"), "the footer summarizes lobby issues without player names");
            OpenTab("players");
            Require(UiProbe.Items.Count == 10 &&
                UiProbe.Items[0] == "Player · 房主 · 你" && UiProbe.Marks["Player · 房主 · 你"] == "Ok" &&
                UiProbe.Items[1] == "Player" && UiProbe.Marks["Player"] == "Ok" &&
                UiProbe.Items[2] == "Luna星" && UiProbe.Marks["Luna星"] == "Alert" &&
                UiProbe.Items[3] == "Milo" && UiProbe.Marks["Milo"] == "Alert" &&
                UiProbe.Items[4] == "Chef" && UiProbe.Marks["Chef"] == "Ok" &&
                UiProbe.Items[9] == "玩家 10" && UiProbe.Marks["玩家 10"] == "Alert" &&
                UiProbe.Pane == "Player · 房主 · 你" && UiProbe.Notes.Contains("已报项一致"),
                "the players tab lists all ten members, marks mismatches and sanitizes line breaks and direction controls");
            Pick("Luna星");
            Require(UiProbe.Notes.Contains("版本不同 核心接口 0.0.16") &&
                UiProbe.Notes.Contains($"核心接口 (api)    0.0.16 · 版本不同 ({Panel.Version})"),
                "a version mismatch shows the reported and expected versions on the selected member");
            string ApiLine() => UiProbe.Notes.Single(line => line.Contains(" (api)    "));
            string mismatch = ApiLine();
            Draw();
            Require(ReferenceEquals(mismatch, ApiLine()), "an unchanged detail reuses the formatted module line");
            try
            {
                SokLoc.instance.CurrentLanguage = "English";
                Draw();
                Require(ApiLine() == $"Core API (api)    0.0.16 · Version mismatch ({Panel.Version})",
                    "a language change updates the selected module without another report");
                Report(2, manifest);
                Draw();
                Require(ApiLine() == "Core API (api)    " + Panel.Version && UiProbe.Marks["Luna星"] == "Ok",
                    "a new report refreshes the open detail and mark immediately");
            }
            finally
            {
                SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
                Report(2, older);
            }
            Draw();
            Require(ApiLine() == mismatch && UiProbe.Marks["Luna星"] == "Alert",
                "restoring the report and language restores the original mismatch");
            Pick("Milo");
            Require(UiProbe.Notes.Contains("未上报 模组设置") && UiProbe.Notes.Contains("模组设置 (config)    未上报"),
                "the detail pane identifies an unreported module by name");
            Pick("Chef");
            Require(UiProbe.Notes.Contains("额外上报") &&
                UiProbe.Notes.Count(line => line.Contains("    ")) == all.Length &&
                UiProbe.Notes.Contains($"ratlab.rooms.extra    {Panel.Version} · 额外上报") &&
                new[] { "核心接口 (api)", "模组设置 (config)", "房间与救援 (qol)", "职业与任务 (advanced)",
                    "地图与房间 (rooms)" }.All(label =>
                        UiProbe.Notes.Any(line => line.StartsWith(label + "    " + Panel.Version, StringComparison.Ordinal))),
                "the detail pane also includes peer-only modules");
            Pick("玩家 10");
            Require(UiProbe.Notes.SequenceEqual(new[] { "未检测到" }),
                "members without spawned bodies or reports are selectable on the players tab");
            for (ulong id = 5; id <= 9; id++)
                host.Disconnect(id);
            Time.time += .5f;
            Draw();
            Require(UiProbe.Items.Count == 5 && UiProbe.Pane == "Player · 房主 · 你" &&
                UiProbe.Status == "5 人 · 5 人已上报 · 未上报 1 · 版本不同 1" && UiProbe.StatusAlert,
                "disconnecting the five unreported peers returns selection to the first player and removes that bucket");
            Report(2, manifest);
            Report(3, manifest);
            Time.time += .5f;
            Draw();
            Require(UiProbe.Status == "5 人 · 5 人已上报 · 已报项一致" && !UiProbe.StatusAlert,
                "corrected same-seat reports clear the footer alert even when one peer has extra modules");
            PressF8();
        }
        finally
        {
            (Scout.UserNameVar.Value, Other.UserNameVar.Value, Chef.UserNameVar.Value) = savedNames;
        }
    }

    // The host published a non-default value for every field in Chinese. The guest
    // has the untouched local defaults and opens the same settings in English.
    private static void CheckGuestSkills(TextTable text)
    {
        var seen = new System.Collections.Generic.HashSet<string>();
        var cardNames = new TextTable(_advanced.GetType(), "tarot");
        void Details(params string[] owners)
        {
            var controls = owners.SelectMany(owner => Presets.Where(p => p.Page == owner)).ToArray();
            Require(controls.Length > 0 && UiProbe.Steps.Count == controls.Length &&
                !UiProbe.Buttons.Contains(BoardText["board.reset"]) && !Draw(BoardText["board.reset"]) &&
                !UiProbe.Buttons.Contains(BoardText["board.reset-tab"]),
                $"the guest can inspect {string.Join("+", owners)} without reset actions");
            foreach (var p in controls)
            {
                string name = text[p.Caption];
                Require(seen.Add(p.Key) && !Draw(name + "+") && !Draw(name + "-") &&
                    UiProbe.Steps[name] == p.Edited && UiProbe.Scales[name] == p.Scale &&
                    UiProbe.Pins[name] == p.Initial && p.Entry.Value == p.Initial,
                    $"{p.Page}/{p.Key} shows the translated host value, default pin and rejects guest edits");
            }
        }

        void Group(bool rats)
        {
            OpenTab(rats ? "rats" : "chef");
            Require(!UiProbe.Buttons.Contains("All on") && !UiProbe.Buttons.Contains("All off"),
                "guests never get bulk switches on role lists");
            if (rats)
                Require(!UiProbe.Toggles["Wisp"] && !Draw("Wisp") && JobSwitch(Job.Wisp).Value,
                    "the host's Wisp exclusion stays read-only on the guest");
            string option = rats ? "Tarot Reader" : "Gambler";
            Require(!UiProbe.Toggles[option] && !Draw(option) &&
                (rats ? JobSwitch(Job.Tarot) : StyleOption(ChefStyle.Gambler)).Value,
                $"the guest sees the host's {option} exclusion and keeps the local switch on");
            foreach (var (title, key) in GuestRolePages(rats))
            {
                Pick(title);
                if (Registered(key) is { } role)
                {
                    Require(!UiProbe.Buttons.Contains(BoardText["board.reset"]) && !Draw(BoardText["board.reset"]),
                        $"ported {key} exposes no reset button on the guest");
                    foreach (var number in role.Numbers)
                    {
                        string label = role.Words[role.Name + "." + number.Key];
                        Require(UiProbe.Steps[label] == number.Initial && UiProbe.Scales[label] == number.Scale &&
                            !Draw(label + "+") && !Draw(label + "-"),
                            $"ported {key}/{number.Key} is read-only on the guest");
                    }
                    if (role.Words.Contains(role.Name + ".note"))
                        Require(UiProbe.Notes.Contains(role.Words[role.Name + ".note"]),
                            $"ported {key} translates its usage note on the guest");
                    if (key == nameof(Job.Tarot))
                    {
                        int saves = _advanced.Config.Saves;
                        Require(UiProbe.Notes.Contains(role.Words["tarot.note"]) &&
                            UiProbe.Notes.Contains(text["odds.help"]) &&
                            UiProbe.Notes.Contains(text.Format("odds.free", 95)) &&
                            !UiProbe.Buttons.Contains(text["odds.reset"]) && !Draw(text["odds.reset"]),
                            "the Tarot Reader pane shows inline odds guidance without reset actions");
                        foreach (var card in Cards)
                        {
                            string name = cardNames[card.ToString().ToLowerInvariant() + ".name"];
                            int percent = CustomChance(card);
                            bool pinned = card is TarotCard.Angel or TarotCard.Death;
                            Require(UiProbe.Steps[name] == percent && UiProbe.Scales[name] == 1 &&
                                (pinned ? UiProbe.Pins[name] == TarotOdds.Default[card] : !UiProbe.Pins.ContainsKey(name)) &&
                                !Draw(name + "+") && !Draw(name + "-") && !Draw(text.Format("odds.release", name)) &&
                                Chance(card).Value == TarotOdds.Auto && _advanced.Config.Saves == saves,
                                $"the guest sees the effective {card} percentage with accurate default pin and cannot edit it");
                        }
                    }
                    continue;
                }
                Details(key);
                if (key == nameof(ChefStyle.Shepherd))
                    Require(UiProbe.Notes.Contains(text.Format("chef.shepherd", 3.1f)),
                        "the Shepherd pane shows the host's teleport window");
            }
        }
        Group(rats: true);
        Group(rats: false);
        Pick(text["page.common"]);
        Details("page.common", "page.cooldowns");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Pane == "厨师通用" && UiProbe.PageRows.Contains("基础冷却") &&
            UiProbe.Steps[text["skill.chef-cd"]] == 31 && !Draw(BoardText["board.reset"]) &&
            !Draw(text["skill.chef-cd"] + "+"),
            "the translated guest pane preserves the host's cooldown and stays read-only");
        SokLoc.instance.CurrentLanguage = "English";
        Draw();
        OpenTab("match");
        Require(seen.Count == Presets.Length && Presets.All(p => p.Entry.Value == p.Initial),
            "all synchronized settings and the host-only timer are readable without touching the guest's local preset");
    }

    private static void CheckGuestNotes(CustomMessagingManager messages, byte[] compact)
    {
        var settings = new TextTable(_advanced.GetType(), "settings");
        int saves = _advanced.Config.Saves;
        string body = Encoding.UTF8.GetString(compact, 5, compact.Length - 5);
        const string marker = "D\t\t@rats.draw,2,2\n";
        void ReplaceNote(string row)
        {
            var bytes = Encoding.UTF8.GetBytes(body.Replace(marker, row));
            messages.Inject(0, compact.Take(5).Concat(bytes).ToArray(), TestProtocol.Lobby);
            Draw();
        }
        foreach (string row in new[] { "D\t\t@missing.key\n", "D\t\t@rats.draw,2,?\n" })
        {
            ReplaceNote(row);
            OpenTab("match");
            Require(UiProbe.Notes.Contains(BoardText.Format("lobby.unread", 1)) && UiProbe.Toggles.ContainsKey("职业对抗"),
                "an unknown key or malformed compact argument counts as unread without wiping the board");
        }
        ReplaceNote("P\tbad\n");
        Require(UiProbe.Footer == BoardText["lobby.invalid"] && UiProbe.Tabs.SequenceEqual(new[] { BoardText["tab.players"] }),
            "a broken page hierarchy rejects the whole listing and warns in the footer");
        ReplaceNote("D\tRaw\nD\t\nD\tHost\t@x\n");
        OpenTab("match");
        Require(UiProbe.Notes.Contains("Raw") && UiProbe.Notes.Contains("Host"),
            "untagged text and a legacy fallback survive an empty spacer and an unknown optional tag");
        messages.Inject(0, compact, TestProtocol.Lobby);
        Draw();
        Require(UiProbe.Notes.Contains(settings.Format("rats.draw", 2, 2)) &&
            UiProbe.Toggles["快速下药"] && !Draw("快速下药"), "the guest recovers the compact Chinese preset on the Match tab");
        SokLoc.instance.CurrentLanguage = "English";
        Draw();
        Require(UiProbe.Notes.Contains(settings.Format("rats.draw", 2, 2)) &&
            UiProbe.Toggles["Quick poisoning"] && !Draw("Quick poisoning") && !MatchOption("FastPoison").Value &&
            _advanced.Config.Saves == saves, "compact notes relocalize without a new packet or guest writes");
        OpenTab("rats");
        var fighter = Registered("Fighter").Words;
        Pick("Brawler");
        Require(UiProbe.Notes.Contains(fighter["fighter.note"]), "compact role notes also relocalize on list panes");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Pane == "格斗家" && UiProbe.Notes.Contains(fighter["fighter.note"]),
            "switching back to Chinese keeps the selected role pane and localizes its compact note");
        OpenTab("match");
    }

    private static void ReplayGuestRules(NetworkManager guest, byte[] snapshot, byte[] changed, byte[] tasksOnly,
        byte[] compact, byte[] disabled, byte[] mapPacket, byte[] budgetPacket, ConfigEntry<bool> enabled)
    {
        var messages = guest.CustomMessagingManager;
        PressF8();
        messages.Inject(0, snapshot, TestProtocol.Lobby);
        Draw();
        Require(UiProbe.Footer == BoardText["lobby.wait"], "the previous lobby token cannot populate the new view");

        // A single CLR holds one lobby at a time. Preserve the host's serialized rows and
        // replace only the recipient token with the one issued by this guest's new connection.
        byte[] ForGuest(byte[] payload)
        {
            byte[] packet = (byte[])payload.Clone();
            Array.Copy(messages.Sent.Last().Bytes, 1, packet, 1, sizeof(uint));
            return packet;
        }
        byte[] current = ForGuest(snapshot);
        messages.Inject(0, current, "ratlab.lobby.2");
        Draw();
        Require(UiProbe.Footer == BoardText["lobby.wait"], "the old lobby channel cannot populate the new view");
        messages.Inject(2, current, TestProtocol.Lobby);
        Draw();
        Require(UiProbe.Footer == BoardText["lobby.wait"], "a peer cannot populate the host's settings page");
        messages.Inject(0, current, TestProtocol.Lobby);
        Draw();
        string BaseFooter() => _qol == null && enabled == null ? BoardText["lobby.none"] : BoardText["board.guest-note"];
        Require(Panel.ReadOnly && UiProbe.Tabs.Contains(BoardText["tab.players"]) &&
            UiProbe.Status == "5 人 · 2 人已上报 · 未检测到 3" && UiProbe.StatusAlert &&
            UiProbe.Footer == BaseFooter(),
            "guests see the count of unreported peers and the read-only note in the footer");
        if (enabled != null)
        {
            CheckGuestNotes(messages, ForGuest(compact));
            messages.Inject(0, current, TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Tabs.Contains(BoardText["tab.match"]) && UiProbe.Tabs.Contains(BoardText["tab.maps"]),
                "guest sees the room settings on the Maps tab");
            OpenTab("maps");
            Require(UiProbe.PageRows.Where(UiProbe.Steps.ContainsKey).SequenceEqual(new[] { "餐厅布局", "桌间隔断" }) &&
                UiProbe.Notes.Contains("保持原图") && UiProbe.Notes.Contains("不加隔断") &&
                !Draw("餐厅布局-") && !Draw("桌间隔断+"), "the default restaurant has two read-only choices");
            messages.Inject(0, ForGuest(tasksOnly), TestProtocol.Lobby);
            Draw();
            Require(UiProbe.PageRows.Where(UiProbe.Steps.ContainsKey).SequenceEqual(new[] { "餐厅布局", "扩建房间", "桌间隔断" }) &&
                UiProbe.Notes.Contains("单间扩建") && UiProbe.Notes.Contains("备货间") && !Draw("扩建房间+"),
                "the guest sees an extra room only while the host selects an annex");
            messages.Inject(0, ForGuest(changed), TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Notes.Contains("值班室") && !UiProbe.Notes.Contains("备货间") &&
                UiProbe.Notes.Contains("单间扩建") && !Draw("扩建房间-"),
                "a room refreshes by name even though the read-only index is still zero");
            messages.Inject(0, ForGuest(mapPacket), TestProtocol.Lobby);
            Draw();
            Require(UiProbe.MapChoices.Single() == "没画完的餐厅" && UiProbe.Notes.Contains("手选地图") &&
                !UiProbe.Steps.ContainsKey("扩建房间") && !UiProbe.Buttons.Contains("展开地图列表") &&
                !Draw("地图+") && !Draw("地图-"), "the guest sees only the host's selected map without browsing controls");
            messages.Inject(0, current, TestProtocol.Lobby);
            Draw();
            OpenTab("match");
            var tasks = MatchOption("Tasks");
            var copy = new TextTable(_advanced.GetType(), "settings");
            int saves = _advanced.Config.Saves;
            Require(UiProbe.Changes.SequenceEqual(new[] { BoardText["board.no-changes"] }) &&
                !UiProbe.Buttons.Contains(BoardText["board.reset-all"]) &&
                !UiProbe.Buttons.Contains(BoardText["board.reset-tab"]),
                "a default host snapshot shows no unexpected changes and exposes no reset buttons to guests");
            messages.Inject(0, ForGuest(disabled), TestProtocol.Lobby);
            foreach (string language in new[] { "English", "Chinese (Simplified)" })
            {
                SokLoc.instance.CurrentLanguage = language;
                Draw();
                string rolesTitle = copy["host.enabled"], tasksTitle = copy["host.tasks"];
                Require(Panel.ReadOnly && !UiProbe.Toggles[rolesTitle] && !UiProbe.Toggles[tasksTitle] &&
                    UiProbe.Notes.Contains(copy["rats.off"]) &&
                    UiProbe.Pins[rolesTitle] == 1 && UiProbe.Pins[tasksTitle] == 1 &&
                    !UiProbe.Buttons.Contains(BoardText["board.reset-all"]) && !Draw(BoardText["board.reset-all"]) &&
                    !UiProbe.Buttons.Contains(BoardText["board.reset-tab"]) && !Draw(rolesTitle) && !Draw(tasksTitle) &&
                    !enabled.Value && !tasks.Value && _advanced.Config.Saves == saves,
                    "a guest reads the host's disabled preset in either language without applying defaults or saving");
            }
            messages.Inject(0, ForGuest(changed), TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Toggles["职业对抗"] && UiProbe.Toggles["任务异化"] && UiProbe.FooterPin &&
                UiProbe.Footer.StartsWith(BoardText["board.guest-note"] + " · ", StringComparison.Ordinal) &&
                UiProbe.Changes.Count > 0 && !UiProbe.Buttons.Contains(BoardText["board.reset-all"]) &&
                _advanced.Config.Saves == saves && Presets.All(p => p.Entry.Value == p.Initial),
                "a customized host preset pins changes in the footer and note without exposing write actions or overwriting guest values");
            messages.Inject(0, current, TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Toggles["职业对抗"] && UiProbe.Toggles["任务异化"] &&
                !Draw("职业对抗") && !Draw("任务异化") && !enabled.Value && !tasks.Value &&
                UiProbe.Notes.Contains(copy.Format("rats.draw", 4, 0)) &&
                UiProbe.Toggles["快速下药"] && UiProbe.Toggles["全员职业"] && !UiProbe.Steps.ContainsKey("技能鼠上限") &&
                UiProbe.Footer == BaseFooter() && !UiProbe.FooterPin,
                "the default host roster gives all four rats a role without changing guest preferences");
            messages.Inject(0, ForGuest(changed), TestProtocol.Lobby);
            SokLoc.instance.CurrentLanguage = "English";
            Draw();
            Require(UiProbe.Tab == "Match" && !UiProbe.Toggles["Roles for all"] &&
                UiProbe.Notes.Contains(copy.Format("rats.draw", 2, 2)) &&
                UiProbe.Toggles["Poisoned bait alert"] && !Draw("Poisoned bait alert") && !MatchOption("PoisonAlarm").Value &&
                UiProbe.Toggles["Quick poisoning"] && !Draw("Quick poisoning") && !MatchOption("FastPoison").Value &&
                !UiProbe.Toggles["Cage timing check"] && !Draw("Cage timing check") && MatchOption("CageCheck").Value &&
                UiProbe.Toggles["Cage hunger multiplier"] && !Draw("Cage hunger multiplier") &&
                !Draw("Roles for all") && MatchOption("FillRoles").Value && !enabled.Value && !tasks.Value,
                "a live update shows the host's preview, fill switch and match rules in the guest's language without changing local settings");
            CheckGuestSkills(copy);
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            Draw();
            Require(UiProbe.Tab == "本局" && UiProbe.Notes.Contains(copy.Format("rats.draw", 2, 2)) &&
                !UiProbe.Toggles["全员职业"] &&
                !UiProbe.Toggles["开笼时机判定"] && !Draw("开笼时机判定") && MatchOption("CageCheck").Value &&
                UiProbe.Toggles["快速下药"] && !Draw("快速下药") && !MatchOption("FastPoison").Value &&
                !UiProbe.Toggles.ContainsKey("Roles for all"),
                "switching languages on the same snapshot keeps the active tab, preview and fill switch");
            OpenTab("tasks");
            Require(!UiProbe.Toggles["随机电话号码"] && !Draw("随机电话号码") && MatchOption("RandomPhone").Value &&
                !UiProbe.Toggles["扩展任务池"] && !Draw("扩展任务池") && MatchOption("ExpandedGoals").Value &&
                !UiProbe.Toggles["两台微波炉同时运转"] && UiProbe.Toggles["堵住男女厕马桶"] &&
                !UiProbe.Toggles[RelightChinese] && !Draw(RelightChinese) && MatchOption("GoalRelight").Value &&
                !UiProbe.Toggles[FlourChinese] && UiProbe.Toggles[NapkinsChinese] && !Draw(FlourChinese) &&
                !Draw(NapkinsChinese) && MatchOption("GoalFlour").Value && MatchOption("GoalNapkins").Value &&
                !UiProbe.Toggles[HeistChinese] && !Draw(HeistChinese) && MatchOption("GoalHeist").Value &&
                !Draw("两台微波炉同时运转") && !Draw("堵住男女厕马桶") && !Draw(BoardText["board.reset-tab"]) &&
                MatchOption("GoalOvens").Value,
                "the guest can inspect disabled task features on the Tasks tab without editing saved choices");
            SokLoc.instance.CurrentLanguage = "English";
            Draw();
            Require(UiProbe.Tab == "Tasks" &&
                !UiProbe.Toggles["Run both microwaves"] && UiProbe.Toggles["Clog both toilets"] &&
                !UiProbe.Toggles[RelightEnglish] && !Draw(RelightEnglish) && MatchOption("GoalRelight").Value &&
                !UiProbe.Toggles[FlourEnglish] && UiProbe.Toggles[NapkinsEnglish] && !Draw(FlourEnglish) && !Draw(NapkinsEnglish) &&
                !UiProbe.Toggles[HeistEnglish] && !Draw(HeistEnglish) && MatchOption("GoalHeist").Value &&
                !Draw("Run both microwaves") && !Draw("Clog both toilets") && MatchOption("GoalOvens").Value &&
                MatchOption("GoalToilets").Value, "translated host task options remain read-only");
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            messages.Inject(0, current, TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Toggles["两台微波炉同时运转"] &&
                UiProbe.Toggles["堵住男女厕马桶"] && UiProbe.Toggles[HeistChinese] && UiProbe.Toggles[RelightChinese] &&
                UiProbe.Toggles["从抽纸架抽纸"] && UiProbe.Toggles[FlourChinese] && UiProbe.Toggles[NapkinsChinese],
                "an incoming preset refreshes all seven approved choices");
            messages.Inject(0, ForGuest(tasksOnly), TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Toggles["随机电话号码"] &&
                !UiProbe.Toggles.ContainsKey("开笼时机判定") && !UiProbe.Toggles.ContainsKey("快速下药") &&
                !UiProbe.Toggles.ContainsKey("鼠夹与受伤") &&
                !UiProbe.Buttons.Contains("任务内容") && !Draw("任务内容") && UiProbe.Toggles["任务锁定"] &&
                !Draw("任务锁定") && UiProbe.Steps.Count == 0 &&
                !MatchOption("GoalLock").Value && !tasks.Value,
                "the guest sees the host's task-only lock without exposing retired options or writing local settings");
            OpenTab("match");
            Require(!UiProbe.Toggles["职业对抗"] && UiProbe.Toggles["任务异化"] && !enabled.Value && !tasks.Value &&
                UiProbe.Notes.Contains(copy["rats.off"]) && UiProbe.Toggles["开笼时机判定"] && !UiProbe.Toggles["全员职业"],
                "tasks remain enabled when the host switches off roles while retaining the role preset");
            messages.Inject(0, current, TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Toggles["全员职业"] && UiProbe.Notes.Contains(copy.Format("rats.draw", 4, 0)),
                "restoring the snapshot restores roles for all and the full roster preview");
            OpenTab("rats");
            Require(UiProbe.Toggles.Count == 11 && UiProbe.Toggles.Values.All(on => on) &&
                !Draw("塔罗师") && !Draw("格斗家"), "guest quick toggles are inert");
            Pick("格斗家");
            Require(UiProbe.Steps.Count == 4 && UiProbe.Steps["挣脱所需按键（次）"] == 8 &&
                !Draw("挣脱所需按键（次）+") && UiProbe.Notes.Count >= 1 && !Draw(BoardText["board.reset"]),
                "the guest can read the fighter threshold and description without changing or resetting the pane");
            OpenTab("chef");
            Require(UiProbe.Items.Count == 9 && GuestRolePages(rats: false).All(style => UiProbe.Toggles[style.Page]) &&
                !Draw("追猎者") && !Draw("枪手") && !Draw("放逐者") && !Draw("赌徒"),
                "the guest sees all eight read-only host switches");
            Pick("隐行者");
            var cloakWords = Registered("Cloak").Words;
            Require(UiProbe.Notes.Contains(cloakWords["cloak.note"]) &&
                UiProbe.Steps[cloakWords["cloak.enter"]] == 15 && UiProbe.Steps[cloakWords["cloak.exit"]] == 15 &&
                UiProbe.Steps["渐显减速（%）"] == 65 && UiProbe.Steps[cloakWords["cloak.cooldown"]] == 8 &&
                !Draw(cloakWords["cloak.cooldown"] + "+"),
                "the Chinese snapshot restores the read-only fade timers, fade-in slowdown and cloak cooldown");
            messages.Inject(0, ForGuest(budgetPacket), TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Footer != null && UiProbe.Footer.Contains(BoardText["lobby.limit"]),
                "a budget-trimmed snapshot surfaces the skipped-module notice in the guest footer");
            SokLoc.instance.CurrentLanguage = "English";
            Draw();
            Require(UiProbe.Footer != null && UiProbe.Footer.Contains(BoardText["lobby.limit"]),
                "the skipped-module footer notice follows guest language changes");
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            messages.Inject(0, current, TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Footer == BaseFooter(),
                "restoring a complete snapshot clears the skipped-module footer notice");
        }
        if (_qol != null)
        {
            OpenTab("match");
            Require(!Draw("总人数-") && !Draw("逆风开笼"), "guests cannot change player limits or rescue rules");
        }
        OpenTab("players");
        Require(UiProbe.Status == "5 人 · 2 人已上报 · 未检测到 3" && UiProbe.StatusAlert &&
            UiProbe.Items.Count == 5 && UiProbe.Items.Any(item => item.Contains("· 你")) &&
            UiProbe.Items.Any(item => item.Contains("· 房主")),
            "the guest identifies the host, their own report and absent peers on the Players tab");
        Pick(UiProbe.Items.Single(item => item.Contains("· 你")));
        Require(UiProbe.Notes.Contains("已报项一致"), "the guest sees their own matching report");
        Pick("Player");
        Require(UiProbe.Notes.SequenceEqual(new[] { "未检测到" }), "the guest sees absent peers as undetected");
        SokLoc.instance.CurrentLanguage = "English";
        Draw();
        Require(UiProbe.Tab == "Players" && UiProbe.Status == "2 of 5 players reported · Not detected 3" && UiProbe.StatusAlert &&
            UiProbe.Footer == BaseFooter() &&
            !UiProbe.Status.Contains("未检测到") &&
            UiProbe.Items.Any(item => item.Contains("· Host")) && UiProbe.Items.Any(item => item.Contains("· You")),
            "the players tab, footer and status summary follow the guest language");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(messages.Sent.Count == 2, "guest navigation and rejected edits send no additional messages");
        PressF8();
    }
}
