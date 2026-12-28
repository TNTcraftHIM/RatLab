using System;
using System.Linq;
using System.Text;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckGuestPanel()
    {
        var canvas = GameCanvas.instance;
        var guest = new NetworkManager { LocalClientId = 1 };
        NetworkManager.Singleton = guest;
        Draw();
        var sent = guest.CustomMessagingManager.Sent;
        var report = sent.Single();
        string manifest = string.Join("|", Chainloader.PluginInfos.Keys.OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => id + "=" + Panel.Version));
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
            Require(UiProbe.Notes.Any(note => note.Contains("等待")) && UiProbe.Toggles.Count == 0 && UiProbe.Steps.Count == 0,
                "before the first snapshot a guest sees a waiting message instead of their local settings");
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
        if (enabled != null)
            enabled.Value = true;
        Draw();
        Require(!guest.CustomMessagingManager.Registered(TestProtocol.Lobby) && guest.DisconnectSubscribers == 0 &&
            host.CustomMessagingManager.Registered(TestProtocol.Lobby), "a host does not inherit the prior guest registration");
        host.CustomMessagingManager.Inject(1, report.Bytes, report.Channel);
        Time.time = 1;
        Draw();
        Time.time = 2;
        Draw();
        var replies = host.CustomMessagingManager.Sent;
        Require(replies.Count > 0 && replies.All(packet => packet.Channel == TestProtocol.Lobby && packet.Id == 1 &&
            packet.Delivery == NetworkDelivery.ReliableFragmentedSequenced && packet.Bytes[0] == 2 &&
            BitConverter.ToUInt32(packet.Bytes, 1) == BitConverter.ToUInt32(report.Bytes, 1)),
            "host snapshots reach only clients who reported, including when no Config renderer is installed");
        var snapshot = replies.Last().Bytes;
        byte[] changed = null;
        if (enabled != null)
        {
            var slots = (ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")];
            slots.Value = 5;
            MatchOption("ExpandedGoals").Value = false;
            MatchOption("GoalOvens").Value = false;
            MatchOption("GoalDoors").Value = false;
            Time.time = 2.375f;
            Draw();
            Time.time = 2.875f;
            Draw();
            changed = replies.Last().Bytes;
            MatchOption("ExpandedGoals").Value = true;
            MatchOption("GoalOvens").Value = true;
            MatchOption("GoalDoors").Value = true;
            Require(!snapshot.SequenceEqual(changed), "the host republishes changed rules while the menu is closed");
            foreach (int raw in new[] { -2, 55 })
            {
                slots.Value = raw;
                Time.time += .375f;
                Draw();
                Require(slots.Value == raw, "publishing a clamped slot count cannot rewrite the host configuration");
            }
            slots.Value = 3;
        }
        if (menu)
            CheckHostReports(host, manifest);
        if (enabled != null)
            enabled.Value = false;
        NetworkManager.Singleton = guest;
        Time.time = 4;
        Draw();
        Require(!host.CustomMessagingManager.Registered(TestProtocol.Lobby) && host.DisconnectSubscribers == 0 &&
            sent.Count == 2, "rejoining the lobby replaces the host binding and requests a fresh snapshot");
        if (menu)
            ReplayGuestRules(guest, snapshot, changed, enabled);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Require(!guest.CustomMessagingManager.Registered(TestProtocol.Lobby) && guest.DisconnectSubscribers == 0 &&
            Game.CurrentGameState.Subscribers == 0, "leaving the lobby releases the channel before the next draw");
        NetworkManager.Singleton = Net;
        Time.time = 0;
        Game.CurrentGameState.Value = GameState.InLobby;
        canvas.SetScreen<GameScreen>();
        Draw();
    }

    private static void CheckHostReports(NetworkManager host, string manifest)
    {
        void Report(ulong id, string modules)
        {
            byte[] packet = new byte[] { 1 }.Concat(BitConverter.GetBytes((uint)id)).Concat(Encoding.UTF8.GetBytes(modules)).ToArray();
            host.CustomMessagingManager.Inject(id, packet, TestProtocol.Lobby);
        }

        Report(2, manifest.Replace("ratlab.api=" + Panel.Version, "ratlab.api=0.0.16"));
        Report(3, string.Join("|", manifest.Split('|').Where(item => !item.StartsWith("ratlab.config="))));
        Report(4, manifest + "|ratlab.ztest=" + Panel.Version);
        for (ulong id = 5; id <= 9; id++)
            host.ConnectedClients.Add(id, new object());
        var originalName = Scout.UserNameVar.Value;
        Scout.UserNameVar.Value = new("Luna\n\u202e星");
        PressF8();
        OpenPage("模组状态");
        Require(UiProbe.Notes.Contains("10 人 · 5 人已上报") && UiProbe.Notes.Any(note => note.Contains("版本不同 api 0.0.16")) &&
            UiProbe.Notes.Any(note => note.Contains("缺少 config")) && UiProbe.Notes.Any(note => note.Contains("额外安装")) &&
            UiProbe.Notes.Any(note => note.Contains("未检测到")) && UiProbe.Notes.Any(note => note.Contains("一致")),
            "the host can distinguish matching, mismatched, missing, additional and unreported modules");
        Require(UiProbe.Notes.Any(note => note.Contains("Luna星")), "member names cannot inject another line or reverse status text");
        Scout.UserNameVar.Value = originalName;
        Require(Draw("模块详情") && Draw("下一页") && Draw("下一页"), "module details let the host step through players");
        Draw();
        Require(UiProbe.Notes.Any(note => note.Contains("第 3/10 人")) &&
            UiProbe.Notes.Any(note => note.StartsWith("api") && note.Contains("0.0.16") && note.Contains("0.0.23")),
            "a version mismatch shows the reported and expected versions on the selected member");
        Draw("下一页");
        Draw();
        Require(UiProbe.Notes.Any(note => note.StartsWith("config") && note.Contains("缺少")),
            "the detail page identifies an absent module by name");
        Draw("下一页");
        Draw();
        Require(UiProbe.Notes.Any(note => note.StartsWith("ztest") && note.Contains("额外安装")),
            "the detail page also includes peer-only modules");
        Require(Draw("返回模组状态"), "the detail back button returns to the overview");
        Require(Draw("下一页"), "a large lobby exposes the remaining members");
        Draw();
        Require(UiProbe.Buttons.Contains("上一页") && !UiProbe.Buttons.Contains("下一页") &&
            UiProbe.Notes.Any(note => note.Contains("玩家 10")), "the next page includes members without spawned bodies or reports");
        for (ulong id = 5; id <= 9; id++)
            host.Disconnect(id);
        Time.time += .5f;
        Draw();
        Require(UiProbe.Notes.Contains("5 人 · 5 人已上报") && !UiProbe.Buttons.Contains("上一页") &&
            !UiProbe.Buttons.Contains("下一页"), "losing the last page returns the host to the first members");
        BackToRules();
        PressF8();
    }

    private static void ReplayGuestRules(NetworkManager guest, byte[] snapshot, byte[] changed, ConfigEntry<bool> enabled)
    {
        var messages = guest.CustomMessagingManager;
        PressF8();
        messages.Inject(0, snapshot, TestProtocol.Lobby);
        Draw();
        Require(UiProbe.Notes.Any(note => note.Contains("等待")), "the previous lobby token cannot populate the new view");

        // A single CLR holds one lobby at a time. Preserve the host's serialized rows and
        // replace only the recipient token with the one issued by this guest's new connection.
        byte[] ForGuest(byte[] payload)
        {
            byte[] packet = (byte[])payload.Clone();
            Array.Copy(messages.Sent.Last().Bytes, 1, packet, 1, sizeof(uint));
            return packet;
        }
        byte[] current = ForGuest(snapshot);
        messages.Inject(2, current, TestProtocol.Lobby);
        Draw();
        Require(UiProbe.Notes.Any(note => note.Contains("等待")), "a peer cannot populate the host's settings page");
        messages.Inject(0, current, TestProtocol.Lobby);
        Draw();
        Require(Panel.ReadOnly && UiProbe.Buttons.Contains("模组状态"), "guests can navigate to module status");
        if (enabled != null)
        {
            Require(UiProbe.Toggles.Count == 0 && UiProbe.Steps.Count == 0 && UiProbe.Buttons.Contains("进阶对抗"),
                "guest home has only module entrances");
            OpenPage("进阶对抗");
            Require(UiProbe.Toggles["启用进阶对抗"] && !enabled.Value && !Draw("启用进阶对抗") && !enabled.Value,
                "server settings override guest display without editing the local advanced toggle");
            var slots = (ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")];
            var copy = new TextTable(_advanced.GetType(), "settings");
            Require(UiProbe.Notes.Contains(copy.Format("rats.draw", 3, 1)), "the guest sees the host's four-rat preview");
            Require(UiProbe.Steps["技能鼠上限"] == 3 && !Draw("技能鼠上限+") && slots.Value == 3 &&
                !Draw("恢复本页默认"), "guests can inspect a room subpage without changing values or running resets");
            messages.Inject(0, ForGuest(changed), TestProtocol.Lobby);
            SokLoc.instance.CurrentLanguage = "English";
            Draw();
            Require(UiProbe.Steps["技能鼠上限"] == 5 && UiProbe.Notes.Contains("进阶对抗") &&
                UiProbe.Buttons.Contains("Back to room rules") && slots.Value == 3 && !enabled.Value,
                "a live update refreshes the open page, preserves the host's labels and leaves the guest's local values untouched");
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            Require(UiProbe.Notes.Contains(copy.Format("rats.draw", 4, 0)), "the refreshed preview uses the host's changed cap");
            OpenPage("地图与任务");
            Require(!UiProbe.Toggles["扩展任务池"] && !Draw("扩展任务池") && MatchOption("ExpandedGoals").Value,
                "guest sees the host's disabled master without changing local settings");
            OpenFeature("扩展任务池");
            Require(!UiProbe.Toggles["两台微波炉同时运转"] && UiProbe.Toggles["堵住男女厕马桶"] && !UiProbe.Toggles["厨房门留缝"] &&
                !Draw("两台微波炉同时运转") && !Draw("堵住男女厕马桶") && !Draw("恢复本页默认") && MatchOption("GoalOvens").Value,
                "the guest can inspect a disabled feature but cannot edit its saved choices");
            messages.Inject(0, current, TestProtocol.Lobby);
            Draw();
            Require(UiProbe.Toggles.Count == 3 && UiProbe.Toggles.Values.All(v => v) &&
                UiProbe.Notes.Any(n => n.Contains("3/3")), "an incoming preset refreshes the open nested task page");
            BackToPage("地图与任务");
            BackToPage("进阶对抗");
            OpenPage("老鼠职业");
            Require(UiProbe.Notes.Contains(copy.Format("rats.draw", 3, 1)), "restoring the snapshot restores the host roster and cap");
            Require(UiProbe.Toggles.Count == 10 && !Draw("大力士"), "guest quick toggles are inert");
            OpenFeature("大力士");
            Require(UiProbe.Steps.Count == 5 && UiProbe.Notes.Count > 1 && !Draw("恢复本页默认"),
                "guest sees nested role settings and descriptions with no reset");
            BackToPage("老鼠职业");
            BackToPage("进阶对抗");
            OpenPage("厨师流派");
            OpenFeature("隐行者");
            Require(UiProbe.Notes.Count > 1 && UiProbe.Steps.Count == 0, "description-only styles are readable");
            BackToPage("厨师流派");
            BackToPage("进阶对抗");
            BackToRules();
        }
        if (_qol != null)
        {
            OpenPage("房间与救援");
            Require(!Draw("总人数-") && !Draw("逆风开笼"), "guests cannot change player limits or rescue rules");
            BackToRules();
        }
        OpenPage("模组状态");
        Require(UiProbe.Notes.Contains("5 人 · 2 人已上报") && UiProbe.Notes.Any(note => note.Contains("· 你")) &&
            UiProbe.Notes.Any(note => note.Contains("· 房主")), "the guest identifies the host, their own report and absent peers");
        SokLoc.instance.CurrentLanguage = "English";
        Draw();
        Require(UiProbe.Notes.Contains("Mod status") && UiProbe.Notes.Contains("2 of 5 players reported") &&
            UiProbe.Notes.Any(note => note.Contains("Not detected")), "the status page follows the guest language");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        BackToRules();
        Require(messages.Sent.Count == 2, "guest navigation and rejected edits send no additional messages");
        PressF8();
    }
}
