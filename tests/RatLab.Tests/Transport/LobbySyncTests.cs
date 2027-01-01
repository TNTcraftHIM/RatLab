using System;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport;

[Collection("Network transport")]
public sealed class LobbySyncTests : IDisposable
{
    private const string Version = BuildInfo.Version;
    private const string Api = "ratlab.api=" + Version;
    private const string Local = "ratlab.advanced=" + Version + "|" + Api;
    private const string Extension = "Example.Rats_v2-1";
    private const string ExtensionVersion = "1.2.3";
    private const string WithExtension = Extension + "=" + ExtensionVersion + "|" + Local;
    private const string Tea = "+ta8afd1a984655d20";
    private const string Future = "Future.Tools";
    private readonly NetworkManager _net = new() { IsHost = true };
    private CustomMessagingManager Bus => _net.CustomMessagingManager;
    private static GameManager Game => GameManager.instance;

    [LobbyModule]
    private class ListedPlugin : BaseUnityPlugin { }
    private sealed class UnmarkedChild : ListedPlugin { }

    private static PluginInfo ListPlugin(string id)
    {
        var info = new PluginInfo { Metadata = new BepInPlugin(id, id, ExtensionVersion), Instance = new ListedPlugin() };
        Chainloader.PluginInfos.Add(id, info);
        return info;
    }

    private static BaseUnityPlugin TaskPlugin(string id = Extension, string version = ExtensionVersion)
    {
        var info = new PluginInfo { Metadata = new BepInPlugin(id, id, version) };
        var plugin = new BaseUnityPlugin { Info = info };
        info.Instance = plugin;
        Chainloader.PluginInfos.Add(id, info);
        return plugin;
    }

    public LobbySyncTests()
    {
        Time.unscaledTime = 0;
        NetworkManager.Singleton = _net;
        GameManager.instance = new GameManager();
        _net.ConnectedClients.Add(0, new object());
        _net.ConnectedClients.Add(7, new object());
        foreach (string id in new[] { "ratlab.api", "other.mod", "ratlab.advanced", "ratlab.disabled" })
            Chainloader.PluginInfos.Add(id, new PluginInfo
            {
                Metadata = new BepInPlugin(id, id, Version),
                Instance = id == "ratlab.disabled" ? null : new TestObject()
            });
    }

    public void Dispose()
    {
        LobbySync.Close();
        RatLab.Advanced.Session.Close();
        Chainloader.PluginInfos.Clear();
        GameManager.instance = null;
        NetworkManager.Singleton = null;
        Time.unscaledTime = 0;
    }

    private static byte[] Packet(byte kind, uint token, string text) =>
        [kind, .. BitConverter.GetBytes(token), .. Encoding.UTF8.GetBytes(text)];

    private static void ExpectIssue(ulong client, string module, string reported) =>
        Assert.Equal<(ulong, string, string)?>((client, module, reported),
            LobbySync.ModuleIssue("ratlab.advanced", Version, Version));

    private void Poll(float at)
    {
        Time.unscaledTime = at;
        LobbySync.Poll(Game);
    }

    private static void Loading(GameManager game) =>
        typeof(LobbySync).GetMethod("Loading", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, [game]);

    private uint Guest()
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Poll(0);
        var report = Assert.Single(Bus.Sent);
        Assert.Equal(TestProtocol.Lobby, report.Channel);
        Assert.Equal(0ul, report.Id);
        Assert.Equal(NetworkDelivery.ReliableFragmentedSequenced, report.Delivery);
        uint token = BitConverter.ToUInt32(report.Bytes, 1);
        Assert.NotEqual(0u, token);
        Assert.Equal(Packet(1, token, Local), report.Bytes);
        return token;
    }

    [Fact]
    public void GuestsKeepUnmarkedOrdinaryPluginsPrivate()
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Chainloader.PluginInfos["ratlab.advanced"].Instance.enabled = false;
        Poll(0);
        // The enabled other.mod and the disabled ratlab.advanced are both outside this report.
        var packet = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(Packet(1, BitConverter.ToUInt32(packet, 1), Api), packet);
        Assert.Equal(Api, LobbySync.Local);
        Assert.Equal(0, LobbySync.Omitted);
    }

    [Fact]
    public void RetiredAndSoloPluginsDoNotAdvertiseEvenIfTheLoaderListsThemAsEnabled()
    {
        foreach (string id in new[] { "ratlab.maploader", "ratlab.multiplayer", "ratlab.practice", "ratlab.testroom" })
            ListPlugin(id);
        ListPlugin(Extension);
        const string extra = "ratlab.practice.extra";
        ListPlugin(extra).Instance = new BaseUnityPlugin();
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Poll(0);
        string expected = $"{WithExtension}|{extra}={ExtensionVersion}";
        var packet = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(Packet(1, BitConverter.ToUInt32(packet, 1), expected), packet);
        Assert.Equal(expected, LobbySync.Local);
        Assert.Equal(0, LobbySync.Omitted);
    }

    [Fact]
    public void OnlyDirectlyMarkedExtensionsWithMatchingLiveMetadataAreReported()
    {
        ListPlugin(Extension);
        ListPlugin("Example.Child").Instance = new UnmarkedChild();
        ListPlugin("Example.Off").Instance.enabled = false;
        ListPlugin("Example.Missing").Instance = null;
        ListPlugin("Example.Empty").Metadata = null;
        ListPlugin("Example.BadVersion").Metadata = new BepInPlugin("Example.BadVersion", "", "not-a-version");
        ListPlugin("Example.WrongCase").Metadata = new BepInPlugin("example.wrongcase", "", ExtensionVersion);
        ListPlugin("RatLab.Unmarked").Instance = new BaseUnityPlugin();
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Poll(0);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(TestProtocol.Lobby, sent.Channel);
        Assert.Equal(Packet(1, BitConverter.ToUInt32(sent.Bytes, 1), WithExtension), sent.Bytes);
        Assert.Equal(WithExtension, LobbySync.Local);
        Assert.Equal(0, LobbySync.Omitted);
    }

    [Fact]
    public void AnUnknownFutureModuleDoesNotChangeVersionChecksForKnownModules()
    {
        ListPlugin(Extension).Metadata = new BepInPlugin(Extension, "", "1.0.00");
        ListPlugin("Example.Beta").Metadata = new BepInPlugin("Example.Beta", "", "1.0.0-beta+build");
        Poll(0);
        // BepInEx normalizes numeric components and leaves unparseable metadata unset.
        Assert.Equal($"{Extension}=1.0.0|{Local}", LobbySync.Local);
        string unknown = $"{Future}=9.0.0|{Local}";
        Bus.Inject(7, Packet(1, 1, $"{Extension}=1.0.1|{unknown}"), TestProtocol.Lobby);
        Assert.Equal("9.0.0", LobbySync.VersionOf(LobbySync.Reports[7], Future));
        Assert.False(LobbySync.AllClientsReportModule(Future, "9.0.0"));
        Assert.True(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        Assert.Equal<(ulong, string, string)?>((7, Extension, "1.0.1"), LobbySync.ModuleIssue(Extension, "1.0.0", Version));
        Bus.Inject(7, Packet(1, 2, $"{Extension}=1.0.0|{unknown}"), TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule(Extension, "1.0.0"));
    }

    [Fact]
    public void ANewerCoreVersionRemainsAMismatchThroughoutLoading()
    {
        Poll(0);
        string report = $"ratlab.advanced={Version}|ratlab.api=9.0.0";
        Bus.Inject(7, Packet(1, 17, report), TestProtocol.Lobby);
        Assert.Equal(report, LobbySync.Reports[7]);
        Assert.False(LobbySync.AllClientsReportModule("ratlab.api", Version));
        ExpectIssue(7, "ratlab.api", "9.0.0");
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Bus.Inject(7, Packet(1, 18, Local), TestProtocol.Lobby);
        ExpectIssue(7, "ratlab.api", "9.0.0");
    }

    [Fact]
    public void ExtensionChecksUseTheCurrentProviderAndItsOwnReportedVersion()
    {
        var plugin = ListPlugin(Extension);
        Poll(0);
        (ulong, string, string)? Issue() => LobbySync.ModuleIssue(Extension, ExtensionVersion, Version);
        Bus.Inject(7, Packet(1, 1, Local), TestProtocol.Lobby);
        Assert.Equal<(ulong, string, string)?>((7, Extension, null), Issue());
        Assert.True(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        Bus.Inject(7, Packet(1, 2, $"{Extension}=1.2.30|{Local}"), TestProtocol.Lobby);
        Assert.Equal<(ulong, string, string)?>((7, Extension, "1.2.30"), Issue());
        Bus.Inject(7, Packet(1, 3, WithExtension), TestProtocol.Lobby);
        Assert.Null(Issue());
        Assert.True(LobbySync.AllClientsReportModule(Extension, ExtensionVersion));
        plugin.Instance.enabled = false;
        Assert.Equal<(ulong, string, string)?>((0, Extension, null), Issue());
        plugin.Instance.enabled = true;
        Assert.Null(Issue());
        plugin.Instance = new BaseUnityPlugin();
        Assert.False(LobbySync.AllClientsReportModule(Extension, ExtensionVersion));
        plugin.Instance = new ListedPlugin();
        plugin.Metadata = new BepInPlugin(Extension, "", "1.2.4");
        Assert.Equal<(ulong, string, string)?>((0, Extension, "1.2.4"), Issue());
        plugin.Metadata = new BepInPlugin(Extension, "", ExtensionVersion);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Assert.Null(Issue());
        _net.ConnectedClients[7] = new object();
        Bus.Inject(7, Packet(1, 4, WithExtension), TestProtocol.Lobby);
        Assert.Equal<(ulong, string, string)?>((7, null, null), Issue());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1.2.4")]
    [InlineData(ExtensionVersion)]
    public void RegisteringATaskAloneReportsItsPluginAndChecksPeersAtMatchStart(string peerVersion)
    {
        using var registration = Tasks.Register(TaskPlugin(), TaskRegistrationTests.Valid);
        Poll(0);
        Assert.Equal($"{Extension}={ExtensionVersion}{Tea}|{Local}", LobbySync.Local);
        string report = peerVersion == null ? Local : $"{Extension}={peerVersion}{Tea}|{Local}";
        Bus.Inject(7, Packet(1, 1, report), TestProtocol.Lobby);
        Game.CurrentGameState.Value = GameState.InitializingGame;

        Assert.Null(LobbySync.ModuleIssue("ratlab.advanced", Version, Version));
        (ulong, string, string)? expected = peerVersion == ExtensionVersion ? null : (7ul, Extension, peerVersion);
        Assert.Equal(expected, LobbySync.ModuleIssue(Extension, ExtensionVersion, Version));
        Assert.Equal(peerVersion == ExtensionVersion, LobbySync.TaskSetMatches(Extension, ExtensionVersion));
    }

    private static TaskInfo TaskNamed(string name) =>
        new(name, TaskRegistrationTests.Valid.Words) { Logic = TaskRegistrationTests.Valid.Logic };

    [Fact]
    public void DifferentNamesSharingOneGameGoalDoNotMatchAcrossClients()
    {
        var plugin = TaskPlugin();
        string peer;
        using (Tasks.Register(plugin, TaskNamed("tray-24fo6j")))
        {
            Assert.Equal(0x4457f8a8, (int)Assert.Single(Tasks.All).Goal);
            Poll(0);
            peer = LobbySync.Local;
            LobbySync.Close();
        }
        using var other = Tasks.Register(plugin, TaskNamed("tray-4knjwu"));
        Assert.Equal(0x4457f8a8, (int)Assert.Single(Tasks.All).Goal);
        Poll(1);
        Bus.Inject(7, Packet(1, 1, peer), TestProtocol.Lobby);
        Assert.Null(LobbySync.ModuleIssue(Extension, ExtensionVersion, Version));
        Assert.False(LobbySync.TaskSetMatches(Extension, ExtensionVersion));
    }

    [Theory]
    [InlineData("")]
    [InlineData(Tea)]
    [InlineData("+ta26426344ed41b41")]
    public void MissingOrPartialTaskListsKeepRolesAvailableButExcludeThatPluginsTasks(string suffix)
    {
        var plugin = TaskPlugin();
        using var role = Roles.Register(plugin, new RoleInfo("teatime", TaskRegistrationTests.Valid.Words) { Passive = true });
        using var tea = Tasks.Register(plugin, TaskRegistrationTests.Valid);
        using var coffee = Tasks.Register(plugin, TaskNamed("coffee"));
        Poll(0);
        Bus.Inject(7, Packet(1, 1, $"{Extension}={ExtensionVersion}{suffix}|{Local}"), TestProtocol.Lobby);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Assert.True(LobbySync.AllClientsReportModule(Extension, ExtensionVersion));
        Assert.Null(LobbySync.ModuleIssue(Extension, ExtensionVersion, Version));
        Assert.False(LobbySync.TaskSetMatches(Extension, ExtensionVersion));
    }

    [Fact]
    public void TaskReportsIgnoreLoadOrderAndSettingsButRecheckTheCurrentHostList()
    {
        var plugin = TaskPlugin();
        byte[] report;
        using (Tasks.Register(plugin, TaskRegistrationTests.Valid))
        using (Tasks.Register(plugin, TaskNamed("coffee")))
        {
            _net.IsHost = false;
            _net.LocalClientId = 7;
            Poll(0);
            report = Assert.Single(Bus.Sent).Bytes;
            Assert.Equal($"{Extension}={ExtensionVersion}+taaec13ccf6c95fee|{Local}", LobbySync.Local);
            LobbySync.Close();
        }
        _net.IsHost = true;
        _net.LocalClientId = 0;
        using var coffee = Tasks.Register(plugin, TaskNamed("coffee"));
        using (Tasks.Register(plugin, TaskRegistrationTests.Valid))
        {
            Tasks.All[0].Enabled.Value = false;
            Poll(1);
            Bus.Inject(7, report, TestProtocol.Lobby);
            Assert.True(LobbySync.TaskSetMatches(Extension, ExtensionVersion));
            Game.CurrentGameState.Value = GameState.InitializingGame;
            Assert.True(LobbySync.TaskSetMatches(Extension, ExtensionVersion));
        }
        Assert.Null(LobbySync.ModuleIssue(Extension, ExtensionVersion, Version));
        Assert.False(LobbySync.TaskSetMatches(Extension, ExtensionVersion));
    }

    [Fact]
    public void AnOrdinaryVersionReportDoesNotImplyAnyRegisteredTasks()
    {
        ListPlugin(Extension);
        Poll(0);
        Assert.Equal(WithExtension, LobbySync.Local);
        Bus.Inject(7, Packet(1, 1, $"{Extension}={ExtensionVersion}{Tea}|{Local}"), TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule(Extension, ExtensionVersion));
        Assert.False(LobbySync.TaskSetMatches(Extension, ExtensionVersion));
    }

    [Fact]
    public void ExtensionIdsUseTheSameAsciiBoundsForLocalAndRemoteReports()
    {
        const string shortest = "A";
        string longest = new('Z', 64);
        string[] invalid = ["", "ratlab.", "A/B", "A B", "A=B", "A|B", "A\0", "A鼠", new string('Z', 65)];
        const string mixed = "RatLab.Example";
        foreach (string id in invalid.Append(shortest).Append(longest).Append(mixed))
            ListPlugin(id);
        Poll(0);
        string valid = $"{shortest}={ExtensionVersion}|{mixed}={ExtensionVersion}|{longest}={ExtensionVersion}|{Local}";
        Assert.Equal(valid, LobbySync.Local);
        foreach (string id in invalid)
        {
            Bus.Inject(7, Packet(1, 1, $"{id}={ExtensionVersion}|{Api}"), TestProtocol.Lobby);
            Assert.False(LobbySync.Reports.ContainsKey(7));
        }
        Bus.Inject(7, Packet(1, 2, valid), TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule(shortest, ExtensionVersion));
        Assert.True(LobbySync.AllClientsReportModule(mixed, ExtensionVersion));
        Assert.True(LobbySync.AllClientsReportModule(longest, ExtensionVersion));
    }

    [Fact]
    public void ADisabledHostModuleCannotUseItsEarlierReport()
    {
        const string id = "ratlab.advanced";
        Poll(0);
        Bus.Inject(7, Packet(1, 1, Local), TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule(id, Version));
        Chainloader.PluginInfos[id].Instance.enabled = false;
        Assert.False(LobbySync.AllClientsReportModule(id, Version));
        ExpectIssue(0, id, null);
        Assert.True(LobbySync.AllClientsReportModule("ratlab.api", Version));
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Assert.False(LobbySync.AllClientsReportModule(id, Version));
        Assert.True(LobbySync.AllClientsReportModule("ratlab.api", Version));
    }

    [Theory]
    [InlineData(2048, false, false)]
    [InlineData(2049, false, false)]
    [InlineData(2048, true, false)]
    [InlineData(2049, true, false)]
    [InlineData(2048, true, true)]
    [InlineData(2049, true, true)]
    public void AFullListKeepsWholeBundledAndReportedExtensionEntries(int bytes, bool optIn, bool withTask)
    {
        string taskId = null;
        void Add(string id) => Chainloader.PluginInfos.Add(id, new PluginInfo
        {
            Metadata = new BepInPlugin(id, id, Version),
            Instance = optIn && !id.StartsWith("ratlab.", StringComparison.Ordinal) ? new ListedPlugin() : new TestObject()
        });
        string Manifest(params string[] ids) => string.Join("|",
            ids.OrderBy(id => id, StringComparer.Ordinal).Select(id => id + "=" + Version + (id == taskId ? Tea : "")));
        string[] bundle = ["ratlab.advanced", "ratlab.api", "ratlab.config", "ratlab.qol", "ratlab.rooms"];
        foreach (var id in bundle.Skip(2))
            Add(id);
        // All extension IDs sort before the host modules. At 2049 bytes the
        // last extension, not the alphabetically last bundled module, must go.
        var extra = new string[30];
        int left = bytes - Manifest(bundle).Length - extra.Length * (2 + Version.Length) - (withTask ? Tea.Length : 0);
        for (int i = 0; i < extra.Length; i++)
        {
            int length = left / (extra.Length - i);
            Assert.InRange(length, 12, 64);
            extra[i] = ((optIn ? "Example.mod" : "ratlab.0mod") + i.ToString("00")).PadRight(length, 'x');
            left -= length;
        }
        taskId = withTask ? extra[^1] : null;
        using var task = withTask ? Tasks.Register(TaskPlugin(taskId, Version), TaskRegistrationTests.Valid) : null;
        foreach (var id in extra.Reverse())
            if (id != taskId)
                Add(id);
        string full = Manifest([.. bundle, .. extra]);
        Assert.Equal(bytes, Encoding.UTF8.GetByteCount(full));
        string expected = bytes == 2048 ? full : Manifest([.. bundle, .. extra[..^1]]);
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Poll(0);
        byte[] packet = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(expected, Encoding.UTF8.GetString(packet, 5, packet.Length - 5));
        Assert.Equal(bytes - 2048, LobbySync.Omitted);
        LobbySync.Close();
        Assert.Equal(0, LobbySync.Omitted);
        Bus.Sent.Clear();
        _net.IsHost = true;
        _net.LocalClientId = 0;
        Poll(1);
        Assert.Equal(expected, LobbySync.Local);
        Bus.Inject(7, packet, TestProtocol.Lobby);
        LobbySync.Publish("P\t\t\n");
        Poll(2);
        var state = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal($"0\t{expected}\n7\t{expected}\n\nP\t\t\n", Encoding.UTF8.GetString(state, 5, state.Length - 5));
        foreach (var id in bundle.Append(extra[0]))
            Assert.True(LobbySync.AllClientsReportModule(id, Version));
        Bus.Inject(7, Packet(1, 9, Manifest(bundle[0], bundle[1], extra[^1])), TestProtocol.Lobby);
        Assert.False(LobbySync.AllClientsReportModule(extra[0], Version));
        Assert.Equal(bytes == 2048, LobbySync.AllClientsReportModule(extra[^1], Version));
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Assert.True(LobbySync.AllClientsReportModule(bundle[0], Version));
        Assert.Equal(bytes == 2048, LobbySync.AllClientsReportModule(extra[^1], Version));
        Assert.Equal(withTask && bytes == 2048, LobbySync.TaskSetMatches(extra[^1], Version));
        LobbySync.FinishLoading();
        Assert.Empty(LobbySync.Local);
        Assert.False(LobbySync.AllClientsReportModule(bundle[0], Version));
    }

    [Fact]
    public void AShortExtensionStillFitsAfterAnEarlierLongOneIsSkipped()
    {
        var ids = Enumerable.Range(0, 29).Select(i => ("ratlab.0" + i.ToString("00")).PadRight(69 - Version.Length, 'x')).ToArray();
        const string small = "ratlab.z";
        foreach (string id in ids.Append(small))
            Chainloader.PluginInfos.Add(id, new PluginInfo
            {
                Metadata = new BepInPlugin(id, id, Version),
                Instance = new TestObject()
            });
        Poll(0);
        Assert.Equal(1, LobbySync.Omitted);
        Assert.Null(LobbySync.VersionOf(LobbySync.Local, ids[^1]));
        Assert.Equal(Version, LobbySync.VersionOf(LobbySync.Local, small));
        Bus.Inject(7, Packet(1, 1, Local + "|" + small + "=" + Version), TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule(small, Version));
        Chainloader.PluginInfos[small].Instance = null;
        Assert.False(LobbySync.AllClientsReportModule(small, Version));
    }

    [Theory]
    [InlineData("ratlab.api")]
    [InlineData("ratlab.advanced")]
    public void AHostCannotApproveAModuleAbsentFromItsOwnLobbyReport(string id)
    {
        var plugin = Chainloader.PluginInfos[id];
        Chainloader.PluginInfos.Remove(id);
        Poll(0);
        Chainloader.PluginInfos.Add(id, plugin);
        Bus.Inject(7, Packet(1, 1, Local), TestProtocol.Lobby);
        Assert.False(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Assert.False(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        Game.CurrentGameState.Value = GameState.InLobby;
        Poll(1);
        Bus.Inject(7, Packet(1, 2, Local), TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
    }

    [Fact]
    public void HostCoalescesSettingsAndSendsOnlyToReportedMembers()
    {
        _net.ConnectedClients.Add(12, new object());
        Poll(0);
        Assert.Equal(TestProtocol.Lobby, LobbySync.Channel);
        Assert.Equal(Local, LobbySync.Local);
        Assert.Equal(Local, LobbySync.Reports[0]);
        LobbySync.Publish("first");
        Poll(.5f);
        Assert.Empty(Bus.Sent);
        Bus.Inject(7, Packet(1, 42, Api), TestProtocol.Lobby);
        LobbySync.Publish("房间规则\t5\n地图");
        Poll(1);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, packet.Id);
        Assert.Equal(TestProtocol.Lobby, packet.Channel);
        Assert.Equal(NetworkDelivery.ReliableFragmentedSequenced, packet.Delivery);
        Assert.Equal(Packet(2, 42, $"0\t{Local}\n7\t{Api}\n\n房间规则\t5\n地图"), packet.Bytes);
        Bus.Inject(7, Packet(1, 42, Api), TestProtocol.Lobby);
        Poll(2);
        Assert.Single(Bus.Sent);
        LobbySync.Publish("next");
        Poll(2.125f);
        Assert.Equal(2, Bus.Sent.Count);
        LobbySync.Publish("latest");
        Poll(2.5f);
        Assert.Equal(2, Bus.Sent.Count);
        Poll(2.625f);
        Assert.Equal(3, Bus.Sent.Count);
        Assert.Equal(Packet(2, 42, $"0\t{Local}\n7\t{Api}\n\nlatest"), Bus.Sent[^1].Bytes);
        Bus.Inject(12, Packet(1, 91, Local), TestProtocol.Lobby);
        Poll(4);
        string roster = $"0\t{Local}\n7\t{Api}\n12\t{Local}\n\nlatest";
        Assert.Equal(Packet(2, 42, roster), Bus.Sent.Last(p => p.Id == 7).Bytes);
        Assert.Equal(Packet(2, 91, roster), Bus.Sent.Last(p => p.Id == 12).Bytes);
        _net.Disconnect(7);
        Assert.False(LobbySync.Reports.ContainsKey(7));
        Poll(5);
        Assert.Equal(Packet(2, 91, $"0\t{Local}\n12\t{Local}\n\nlatest"), Bus.Sent[^1].Bytes);
    }

    [Fact]
    public void RevertingBeforeTheNextBroadcastDoesNotSendOrDelayAnotherChange()
    {
        Poll(0);
        Bus.Inject(7, Packet(1, 42, Api), TestProtocol.Lobby);
        LobbySync.Publish("A");
        Poll(.125f);
        Assert.Single(Bus.Sent);
        Bus.Sent.Clear();

        LobbySync.Publish("B");
        Poll(.375f);
        LobbySync.Publish(new string('A', 1));
        Poll(.625f);
        Assert.Empty(Bus.Sent);

        LobbySync.Publish("C");
        Poll(.75f);
        Assert.Equal(Packet(2, 42, $"0\t{Local}\n7\t{Api}\n\nC"), Assert.Single(Bus.Sent).Bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewTokenOrConnectionNeedsItsOwnReplyWhileTheRosterIsUnchanged(bool replaceConnection)
    {
        _net.ConnectedClients.Add(12, new object());
        Poll(0);
        Bus.Inject(7, Packet(1, 42, Api), TestProtocol.Lobby);
        Bus.Inject(12, Packet(1, 91, Local), TestProtocol.Lobby);
        LobbySync.Publish("A");
        Poll(1);
        Assert.Equal(2, Bus.Sent.Count);
        Bus.Sent.Clear();

        if (replaceConnection)
            _net.ConnectedClients[7] = new object();
        uint token = replaceConnection ? 42u : 43u;
        LobbySync.Publish("B");
        Bus.Inject(7, Packet(1, token, Api), TestProtocol.Lobby);
        Poll(1.25f);
        Assert.Empty(Bus.Sent);
        LobbySync.Publish("A");
        Poll(1.5f);
        var reply = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, reply.Id);
        Assert.Equal(Packet(2, token, $"0\t{Local}\n7\t{Api}\n12\t{Local}\n\nA"), reply.Bytes);
        Bus.Sent.Clear();

        Bus.Inject(12, Packet(1, 92, Local), TestProtocol.Lobby);
        Bus.Inject(7, Packet(1, token, Local), TestProtocol.Lobby);
        Poll(2);
        string roster = $"0\t{Local}\n7\t{Local}\n12\t{Local}\n\nA";
        Assert.Equal(Packet(2, token, roster), Assert.Single(Bus.Sent, p => p.Id == 7).Bytes);
        Assert.Equal(Packet(2, 92, roster), Assert.Single(Bus.Sent, p => p.Id == 12).Bytes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReplacingAConnectionCannotAdvertiseItsPriorReportToOtherGuests(bool changeRules)
    {
        _net.ConnectedClients.Add(12, new object());
        _net.ConnectedClients.Add(19, new object());
        Poll(0);
        Bus.Inject(7, Packet(1, 42, Api), TestProtocol.Lobby);
        Bus.Inject(12, Packet(1, 91, Local), TestProtocol.Lobby);
        Bus.Inject(19, Packet(1, 23, Local), TestProtocol.Lobby);
        LobbySync.Publish("first");
        Poll(1);
        Assert.Equal(3, Bus.Sent.Count);
        Bus.Sent.Clear();

        // The NGO connection changed before a disconnect callback could clear the old seat.
        _net.ConnectedClients[7] = new object();
        if (changeRules)
            LobbySync.Publish("next");
        else
            Bus.Inject(12, Packet(1, 92, Local), TestProtocol.Lobby);
        Poll(1.5f);
        // Even a token-only reply must refresh the surviving peers when a stale row is removed.
        uint token = changeRules ? 91u : 92u;
        string settings = changeRules ? "next" : "first";
        string remaining = $"0\t{Local}\n12\t{Local}\n19\t{Local}\n\n{settings}";
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Equal(Packet(2, token, remaining), Assert.Single(Bus.Sent, p => p.Id == 12).Bytes);
        Assert.Equal(Packet(2, 23, remaining), Assert.Single(Bus.Sent, p => p.Id == 19).Bytes);
        Assert.False(LobbySync.Reports.ContainsKey(7));
        ExpectIssue(7, null, null);

        Bus.Sent.Clear();
        Bus.Inject(7, Packet(1, 43, Local), TestProtocol.Lobby);
        Poll(2);
        string roster = $"0\t{Local}\n7\t{Local}\n12\t{Local}\n19\t{Local}\n\n{settings}";
        Assert.Equal(3, Bus.Sent.Count);
        Assert.Equal(Packet(2, 43, roster), Assert.Single(Bus.Sent, p => p.Id == 7).Bytes);
        Assert.Equal(Packet(2, token, roster), Assert.Single(Bus.Sent, p => p.Id == 12).Bytes);
        Assert.Equal(Packet(2, 23, roster), Assert.Single(Bus.Sent, p => p.Id == 19).Bytes);
        Assert.True(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
    }

    [Fact]
    public void AnotherPlayersOptInNeverOptsInMyLocalCopy()
    {
        uint token = Guest();
        string remote = $"other.mod={Version}|{Api}";
        Bus.Inject(0, Packet(2, token, $"0\t{remote}\n7\t{Local}\n\nfirst"), TestProtocol.Lobby);
        Assert.Equal(remote, LobbySync.Reports[0]);
        Assert.Equal(Local, LobbySync.Reports[7]);
        Assert.Null(LobbySync.VersionOf(LobbySync.Local, "other.mod"));
        Bus.Inject(0, Packet(2, token, $"0\t{remote}\n7\t{remote}\n\nchanged"), TestProtocol.Lobby);
        Assert.Equal("first", LobbySync.Snapshot);
        Assert.Equal(Local, LobbySync.Reports[7]);
        Assert.Single(Bus.Sent);
    }

    [Fact]
    public void TheNewLobbyChannelKeepsHostTextAndOptionalTagsIntact()
    {
        uint token = Guest();
        Assert.Equal("ratlab.lobby.4", LobbySync.Channel);
        const string listing = "P\t\t\nP\tratlab.advanced\t职业与任务\t@page.advanced\n" +
            "D\t当前 7 只鼠都有职业，其中甲鼠共 7 只。\t@note.single,7,$cards:role.alpha,7\nD\t原文\nE\n";
        var packet = Packet(2, token, $"0\t{Local}\n7\t{Local}\n\n" + listing);
        Bus.Inject(0, packet, "ratlab.lobby.2");
        Bus.Inject(0, packet, "ratlab.lobby.3");
        Assert.True(string.IsNullOrEmpty(LobbySync.Snapshot));
        Bus.Inject(0, packet, TestProtocol.Lobby);
        Assert.Equal(listing, LobbySync.Snapshot);
        Assert.Single(Bus.Sent);
    }

    [Fact]
    public void SnapshotLimitCountsUtf8BytesAndRejectedUpdatesKeepThePreviousRules()
    {
        Poll(0);
        Bus.Inject(7, Packet(1, 77, Api), TestProtocol.Lobby);
        string full = new string('鼠', 21845) + "\n";
        Assert.Equal(64 * 1024, Encoding.UTF8.GetByteCount(full));
        LobbySync.Publish(full);
        Poll(1);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(Packet(2, 77, $"0\t{Local}\n7\t{Api}\n\n" + full), sent.Bytes);
        LobbySync.Publish(full + ".");
        LobbySync.Publish("nul\0");
        LobbySync.Publish("\ud800");
        Poll(2);
        Assert.Single(Bus.Sent);
        Assert.Equal(full, LobbySync.Snapshot);
        LobbySync.Publish("");
        Poll(3);
        Assert.Equal(Packet(2, 77, $"0\t{Local}\n7\t{Api}\n\n"), Bus.Sent[^1].Bytes);
    }

    [Fact]
    public void RejoiningWithTheSameClientIdCannotReceiveUntilTheNewReport()
    {
        Poll(0);
        Bus.Inject(7, Packet(1, 17, Api), TestProtocol.Lobby);
        Poll(1);
        Assert.Single(Bus.Sent);
        _net.Disconnect(7);
        _net.ConnectedClients.Add(7, new object());
        LobbySync.Publish("updated");
        Poll(2);
        Assert.Single(Bus.Sent);
        Bus.Inject(7, Packet(1, 18, Local), TestProtocol.Lobby);
        Poll(3);
        Assert.Equal(Packet(2, 18, $"0\t{Local}\n7\t{Local}\n\nupdated"), Bus.Sent[^1].Bytes);
        var old = Bus;
        _net.ShutdownInProgress = true;
        Poll(4);
        Assert.False(old.Registered(TestProtocol.Lobby));
        Assert.Empty(LobbySync.Reports);
        Assert.Equal(0, _net.DisconnectSubscribers);
    }

    [Fact]
    public void GuestRetriesUntilItsOwnSnapshotArrivesAndDropsThePreviousLobbyToken()
    {
        uint token = Guest();
        Poll(1.875f);
        Assert.Single(Bus.Sent);
        Poll(2);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Equal(Bus.Sent[0].Bytes, Bus.Sent[1].Bytes);
        var snapshot = Packet(2, token, $"0\t{Api}\n7\t{Local}\n\n地图\t1");
        Bus.Inject(0, snapshot, TestProtocol.Lobby);
        Assert.Equal("地图\t1", LobbySync.Snapshot);
        Assert.Equal(Api, LobbySync.Reports[0]);
        Assert.Equal(Local, LobbySync.Reports[7]);
        Poll(20);
        Assert.Equal(2, Bus.Sent.Count);
        Game.CurrentGameState.Value = GameState.InGame;
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Assert.Equal(0, _net.DisconnectSubscribers);
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
        Assert.True(string.IsNullOrEmpty(LobbySync.Snapshot));
        Game.CurrentGameState.Value = GameState.InLobby;
        Poll(21);
        Assert.NotEqual(token, BitConverter.ToUInt32(Bus.Sent[^1].Bytes, 1));
        Bus.Inject(0, snapshot, TestProtocol.Lobby);
        Assert.True(string.IsNullOrEmpty(LobbySync.Snapshot));
        _net.Disconnect(0);
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
    }

    [Fact]
    public void HostRejectsMalformedOrUnattributedReports()
    {
        Poll(0);
        var valid = Packet(1, 17, Api);
        Bus.Inject(0, valid, TestProtocol.Lobby);
        Bus.Inject(99, valid, TestProtocol.Lobby);
        Bus.Inject(7, valid, TestProtocol.Channel);
        Bus.Inject(7, valid, "ratlab.lobby.3");
        Bus.Inject(7, Packet(2, 17, Api), TestProtocol.Lobby);
        Bus.Inject(7, Packet(1, 0, Api), TestProtocol.Lobby);
        Bus.Inject(7, [1, 17], TestProtocol.Lobby);
        Bus.Inject(7, [.. valid, 0xff], TestProtocol.Lobby);
        foreach (string invalid in new[] { "", "other=" + Version, "ratlab.config=" + Version, "ratlab.api=oops", "ratlab.api=",
            "other/mod=" + Version + "|" + Api, Api + "|" + Api, Api + "|ratlab.advanced=" + Version,
            Api + "\n", Api + "\0", new string('x', 2049) })
            Bus.Inject(7, Packet(1, 17, invalid), TestProtocol.Lobby);
        Poll(1);
        Assert.Empty(Bus.Sent);
        Assert.Single(LobbySync.Reports);
        Bus.Inject(7, valid, TestProtocol.Lobby);
        Assert.Equal(Api, LobbySync.Reports[7]);
        Bus.Inject(7, Packet(1, 17, "bad"), TestProtocol.Lobby);
        Assert.Equal(Api, LobbySync.Reports[7]);
    }

    [Fact]
    public void UnknownMessagesAndBrokenManifestsKeepTheLastCompleteReportAndSnapshot()
    {
        // Vary only the final extension ID to cross the byte limit with otherwise valid entries.
        string prefix = string.Concat(Enumerable.Range(0, 33).Select(i => $"Extra{i:00}".PadRight(53, 'x') + "=1.0.1|"));
        string suffix = "=9.0.0|" + Local;
        string id = Future.PadRight(2048 - prefix.Length - suffix.Length, 'x');
        Assert.InRange(id.Length, 1, 63);
        string full = prefix + id + suffix;
        Assert.Equal(2048, Encoding.UTF8.GetByteCount(full));
        string[] invalid =
        [
            prefix + id + "x" + suffix, $"{Future}=9.0.0", $"{Future}=|{Local}",
            $"{Future}=1.0.00|{Local}", $"{Future}=1.0.0-beta|{Local}", $"{Future}=1.0.0+build|{Local}",
            $"{Future}=1.0+t0123456789abcde|{Local}", $"{Future}=1.0+t0123456789abcdef0|{Local}",
            $"{Future}=1.0+t0123456789abcdeF|{Local}", $"{Future}=1.0+u0123456789abcdef|{Local}",
            $"{Future}=1.0+t0123456789abcdeg|{Local}", $"{Future}=1.0{Tea}{Tea}|{Local}",
            $"{Future}=1=2|{Local}", $"{Future}=1.0||{Local}", $"{Future}=1.0|{Future}=2.0|{Local}",
            $"{Local}|{Future}=1.0"
        ];
        Poll(0);
        Bus.Inject(7, Packet(1, 17, full), TestProtocol.Lobby);
        Assert.Equal(full, LobbySync.Reports[7]);
        foreach (byte kind in new byte[] { 0, 3, 255 })
            Bus.Inject(7, Packet(kind, 18, Api), TestProtocol.Lobby);
        foreach (string bad in invalid)
            Bus.Inject(7, Packet(1, 18, bad), TestProtocol.Lobby);
        LobbySync.Publish("original");
        Poll(1);
        Assert.Equal(Packet(2, 17, $"0\t{Local}\n7\t{full}\n\noriginal"), Assert.Single(Bus.Sent).Bytes);

        LobbySync.Close();
        Bus.Sent.Clear();
        uint token = Guest();
        byte[] State(byte kind, string report, string rules) =>
            Packet(kind, token, $"0\t{report}\n7\t{Local}\n\n{rules}");
        Bus.Inject(0, State(2, full, "original"), TestProtocol.Lobby);
        foreach (byte kind in new byte[] { 0, 3, 255 })
            Bus.Inject(0, State(kind, Api, "unknown"), TestProtocol.Lobby);
        foreach (string bad in invalid)
            Bus.Inject(0, State(2, bad, "broken"), TestProtocol.Lobby);
        Assert.Equal("original", LobbySync.Snapshot);
        Assert.Equal(full, LobbySync.Reports[0]);
        Assert.Equal(Local, LobbySync.Reports[7]);
        Assert.Equal("9.0.0", LobbySync.VersionOf(LobbySync.Reports[0], id));
    }

    [Fact]
    public void GuestAdoptsOnlyAnIntactHostSnapshotForThisConnection()
    {
        uint token = Guest();
        string header = $"0\t{Api}\n7\t{Local}\n\n";
        Bus.Inject(0, Packet(2, token, header + "original"), TestProtocol.Lobby);
        Assert.Equal("original", LobbySync.Snapshot);
        var replacement = Packet(2, token, header + "new");
        Bus.Inject(7, replacement, TestProtocol.Lobby);
        Bus.Inject(0, replacement, TestProtocol.Channel);
        Bus.Inject(0, Packet(2, token ^ 1u, header + "wrong lobby"), TestProtocol.Lobby);
        Bus.Inject(0, Packet(1, token, Api), TestProtocol.Lobby);
        Bus.Inject(0, [.. replacement, 0xff], TestProtocol.Lobby);
        foreach (string invalid in new[] { "", header + "\0", header + new string('界', 22000),
            $"0\t{Api}\n\nx", $"0\t{Api}\n7\t{Api}\n\nx", $"0\t{Api}\n7\t{Local}\n7\t{Local}\n\nx",
            $"0\t{Api}\n7\0\t{Local}\n\nx", $"0\t{Api}\n07\t{Local}\n\nx",
            $"7\t{Local}\n0\t{Api}\n\nx", $"1\t{Api}\n7\t{Local}\n\nx" })
            Bus.Inject(0, Packet(2, token, invalid), TestProtocol.Lobby);
        Assert.Equal("original", LobbySync.Snapshot);
        Assert.Equal(2, LobbySync.Reports.Count);
        Bus.Inject(0, replacement, TestProtocol.Lobby);
        Assert.Equal("new", LobbySync.Snapshot);
        // Later hosts may send more than this version does, up to the fixed receiving limit.
        string largest = new string('界', 21845) + ".";
        Assert.Equal(64 * 1024, Encoding.UTF8.GetByteCount(largest));
        Bus.Inject(0, Packet(2, token, header + largest), TestProtocol.Lobby);
        Assert.Equal(largest, LobbySync.Snapshot);
    }

    [Theory]
    [InlineData("0.0.27")]
    [InlineData("0.0.28")]
    [InlineData("0.0.29")]
    [InlineData("0.0.30")]
    [InlineData("0.0.31")]
    [InlineData("0.0.32")]
    [InlineData("0.0.33")]
    [InlineData("0.0.34")]
    [InlineData("0.0.35")]
    [InlineData("0.0.36")]
    [InlineData("0.0.37")]
    [InlineData("0.0.38")]
    [InlineData("0.0.55")] // 沿用 v53 频道的旧版仍不识别快速下药位。
    [InlineData("0.0.330")]
    public void ExpandedGoalsAndChallengesRequireTheSameLoadedVersionOnEveryCurrentConnection(string previous)
    {
        const string module = "ratlab.advanced";
        Poll(0);
        Assert.False(LobbySync.AllClientsReportModule(module, Version));
        Bus.Inject(7, Packet(1, 1, Api), TestProtocol.Lobby);
        Assert.False(LobbySync.AllClientsReportModule(module, Version));
        Bus.Inject(7, Packet(1, 2, "ratlab.advanced=" + previous + "|" + Api), TestProtocol.Lobby);
        Assert.False(LobbySync.AllClientsReportModule(module, Version));
        Bus.Inject(7, Packet(1, 3, Local + "|ratlab.config=" + Version), TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule(module, Version));
        Assert.False(LobbySync.AllClientsReportModule("ratlab.disabled", Version));
        Assert.False(LobbySync.AllClientsReportModule(module, previous));
        _net.ConnectedClients.Add(9, new object());
        Assert.False(LobbySync.AllClientsReportModule(module, Version));
        Bus.Inject(9, Packet(1, 4, Local), TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule(module, Version));
        _net.ConnectedClients[9] = new object();
        Assert.False(LobbySync.AllClientsReportModule(module, Version));
        Bus.Inject(9, Packet(1, 5, Local), TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule(module, Version));
        _net.ConnectedClients[0] = new object();
        Assert.False(LobbySync.AllClientsReportModule(module, Version));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GuestMissingTheEntireLobbyReportsOnlyOncePerLoad(bool rpcFirst)
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        uint previous = 0;
        for (int round = 1; round <= 2; round++)
        {
            Game.CurrentGameState.Value = GameState.InLobby;
            Game.CurrentGameState.Value = GameState.InitializingGame;
            if (rpcFirst)
                Loading(Game);
            else
                Poll(round);
            Assert.Equal(round, Bus.Sent.Count);
            var packet = Bus.Sent[^1];
            uint token = BitConverter.ToUInt32(packet.Bytes, 1);
            Assert.NotEqual(0u, token);
            Assert.NotEqual(previous, token);
            previous = token;
            Assert.Equal(TestProtocol.Lobby, packet.Channel);
            Assert.Equal(Packet(1, token, Local), packet.Bytes);
            Loading(Game);
            Poll(round + 10);
            Poll(round + 90);
            Assert.Empty(LobbySync.Local);
            Assert.False(Bus.Registered(TestProtocol.Lobby));
            Assert.Equal(0, _net.DisconnectSubscribers);
            Assert.Equal(1, Game.CurrentGameState.Subscribers);
            Game.CurrentGameState.Value = GameState.InGame;
            Assert.Equal(0, Game.CurrentGameState.Subscribers);
            Poll(round + 100);
            Assert.Equal(round, Bus.Sent.Count);
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void GuestReportsAgainWhenLoadingRestartsBeforeTheNextLobbyFrame(bool rpcFirst, bool nextRpcBeforeState)
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Game.CurrentGameState.Value = GameState.InitializingGame;
        if (rpcFirst)
            Loading(Game);
        else
            Poll(0);
        Loading(Game);
        uint first = BitConverter.ToUInt32(Assert.Single(Bus.Sent).Bytes, 1);

        // 建图失败返厅后立即再开，客机两次加载之间没有轮询到大厅。
        Game.CurrentGameState.Value = GameState.InLobby;
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
        if (nextRpcBeforeState)
        {
            Loading(Game);
            Assert.True(Bus.Registered(TestProtocol.Lobby));
            Bus.Inject(0, Packet(2, first, $"0\t{Api}\n7\t{Local}\n\nold"), TestProtocol.Lobby);
            Assert.Empty(LobbySync.Snapshot);
        }
        Game.CurrentGameState.Value = GameState.InitializingGame;
        if (!nextRpcBeforeState)
            Loading(Game);
        Assert.Equal(2, Bus.Sent.Count);
        Poll(5);
        Poll(95);
        Assert.Equal(2, Bus.Sent.Count);
        var second = Bus.Sent[1];
        uint token = BitConverter.ToUInt32(second.Bytes, 1);
        Assert.NotEqual(0u, token);
        Assert.NotEqual(first, token);
        Assert.Equal(TestProtocol.Lobby, second.Channel);
        Assert.Equal(Packet(1, token, Local), second.Bytes);
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Game.CurrentGameState.Value = GameState.InGame;
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGuestWhoseFirstLoadRpcPrecedesStateSyncDoesNotSendTwice(bool viaLobby)
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Loading(Game);
        var report = Assert.Single(Bus.Sent);
        Assert.Equal(Packet(1, BitConverter.ToUInt32(report.Bytes, 1), Local), report.Bytes);
        Poll(3);
        if (viaLobby)
            Game.CurrentGameState.Value = GameState.InitializingGame;
        Game.CurrentGameState.Value = GameState.InGame;
        Poll(10);
        Assert.Single(Bus.Sent);
        Assert.Empty(LobbySync.Local);
        Assert.False(Bus.Registered(TestProtocol.Lobby));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HostMissingTheLobbyFreezesConnectionsBeforeItsFirstFrame(bool rpcFirst)
    {
        Game.CurrentGameState.Value = GameState.InitializingGame;
        if (rpcFirst)
            Loading(Game);
        else
            Poll(0);
        Assert.True(Bus.Registered(TestProtocol.Lobby));
        Assert.Equal(1, Game.CurrentGameState.Subscribers);
        Assert.Equal(0, _net.DisconnectSubscribers);
        ExpectIssue(7, null, null);
        Loading(Game);
        Poll(1);
        Bus.Inject(7, Packet(1, 1, Local), TestProtocol.Lobby);
        Assert.Null(LobbySync.ModuleIssue("ratlab.advanced", Version, Version));
        Assert.Empty(Bus.Sent);
        Assert.Empty(LobbySync.Reports);
        Game.CurrentGameState.Value = GameState.InGame;
        LobbySync.FinishLoading();
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
        Assert.Empty(LobbySync.Local);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LoadingRpcDoesNotRetryAnAlreadyConfirmedGuest(bool rpcFirst)
    {
        uint token = Guest();
        Bus.Inject(0, Packet(2, token, $"0\t{Api}\n7\t{Local}\n\nconfirmed"), TestProtocol.Lobby);
        if (rpcFirst)
            Loading(Game);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Loading(Game);
        Poll(90);
        Assert.Single(Bus.Sent);
        Assert.False(Bus.Registered(TestProtocol.Lobby));
    }

    [Fact]
    public void TheNextHostLoadDoesNotReuseThePriorRoundsRoster()
    {
        for (int round = 1; round <= 2; round++)
        {
            Game.CurrentGameState.Value = GameState.InLobby;
            Game.CurrentGameState.Value = GameState.InitializingGame;
            Loading(Game);
            ExpectIssue(7, null, null);
            Bus.Inject(7, Packet(1, (uint)round, Local), TestProtocol.Lobby);
            Assert.Null(LobbySync.ModuleIssue("ratlab.advanced", Version, Version));
            Game.CurrentGameState.Value = GameState.InGame;
            LobbySync.FinishLoading();
            Assert.False(Bus.Registered(TestProtocol.Lobby));
            Assert.Equal(0, Game.CurrentGameState.Subscribers);
        }
    }

    [Fact]
    public void AReusedIdBeforeLoadingCanReportButCannotInheritItsPredecessor()
    {
        Poll(0);
        var old = _net.ConnectedClients[7];
        var report = Packet(1, 1, Local);
        Bus.Inject(7, report, TestProtocol.Lobby);
        _net.ConnectedClients[7] = new object();
        Game.CurrentGameState.Value = GameState.InitializingGame;
        ExpectIssue(7, null, null);
        var replacement = _net.ConnectedClients[7];
        _net.ConnectedClients[7] = old;
        Bus.Inject(7, report, TestProtocol.Lobby);
        ExpectIssue(7, null, null);
        _net.ConnectedClients[7] = replacement;
        Bus.Inject(7, report, TestProtocol.Lobby);
        Assert.True(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
    }

    [Fact]
    public void AStaleOrDisconnectedLoadCannotReopenThePreviousGuest()
    {
        Guest();
        var old = Game;
        _net.Disconnect(7);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Loading(old);
        Poll(1);
        Assert.Single(Bus.Sent);
        ExpectIssue(0, null, null);
        _net.IsConnectedClient = true;
        _net.LocalClientId = 12;
        GameManager.instance = new GameManager();
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Loading(old);
        Assert.Single(Bus.Sent);
        Loading(Game);
        Assert.Equal(2, Bus.Sent.Count);
        Loading(old);
        Poll(2);
        Assert.Equal(2, Bus.Sent.Count);
        _net.Disconnect(12);
        Poll(3);
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
        Assert.False(Bus.Registered(TestProtocol.Lobby));
    }

    [Theory]
    [InlineData(GameState.InitializingGame)]
    [InlineData(GameState.InGame)]
    public void AnUnconfirmedGuestRetriesOnceWhenStarting(GameState next)
    {
        uint token = Guest();
        Bus.Inject(0, Packet(2, token, $"0\t{Api}\n7\t{Api}\n\nwrong own report"), TestProtocol.Lobby);
        Game.CurrentGameState.Value = next;
        Game.CurrentGameState.Value = GameState.InGame;
        Poll(40);
        Assert.Equal(2, Bus.Sent.Count);
        var retry = Bus.Sent[1];
        Assert.Equal(Packet(1, token, Local), retry.Bytes);
        Assert.Equal(TestProtocol.Lobby, retry.Channel);
        Assert.Equal(NetworkManager.ServerClientId, retry.Id);
        Assert.Equal(NetworkDelivery.ReliableFragmentedSequenced, retry.Delivery);
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
        Assert.Equal(0, _net.DisconnectSubscribers);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AConfirmedOrDetachedGuestDoesNotSendAtDeparture(bool confirmed)
    {
        uint token = Guest();
        if (confirmed)
            Bus.Inject(0, Packet(2, token, $"0\t{Api}\n7\t{Local}\n\n"), TestProtocol.Lobby);
        else
            _net.ShutdownInProgress = true;
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Assert.Single(Bus.Sent);
        Assert.False(Bus.Registered(TestProtocol.Lobby));
    }

    [Fact]
    public void MatchChecksCoreThenGameplayWithoutChangingSingleModuleChecks()
    {
        const string advanced = "ratlab.advanced";
        const string old = "0.0.55";
        Poll(0);
        ExpectIssue(7, null, null);
        Bus.Inject(7, Packet(1, 1, Api), TestProtocol.Lobby);
        ExpectIssue(7, advanced, null);
        Bus.Inject(7, Packet(1, 2, $"{advanced}={Version}|ratlab.api={old}"), TestProtocol.Lobby);
        ExpectIssue(7, "ratlab.api", old);
        Assert.True(LobbySync.AllClientsReportModule(advanced, Version));
        Bus.Inject(7, Packet(1, 3, $"{advanced}={old}|{Api}"), TestProtocol.Lobby);
        ExpectIssue(7, advanced, old);
        Bus.Inject(7, Packet(1, 4, Local), TestProtocol.Lobby);
        Assert.Null(LobbySync.ModuleIssue(advanced, Version, Version));
        _net.ConnectedClients[7] = new object();
        ExpectIssue(7, null, null);
    }

    [Theory]
    [InlineData(GameState.InitializingGame)]
    [InlineData(GameState.InGame)]
    public void OnlyAnOriginalConnectionsFirstValidReportCanCompleteTheOpeningDraw(GameState next)
    {
        Poll(0);
        LobbySync.Publish("old lobby");
        Game.CurrentGameState.Value = next;
        Assert.True(Bus.Registered(TestProtocol.Lobby));
        Assert.Empty(LobbySync.Reports);
        Assert.Empty(LobbySync.Snapshot);
        Bus.Inject(7, Packet(2, 1, Local), TestProtocol.Lobby);
        Bus.Inject(7, Packet(1, 0, Local), TestProtocol.Lobby);
        Bus.Inject(7, Packet(1, 1, "invalid"), TestProtocol.Lobby);
        Bus.Inject(7, Packet(1, 1, new string('x', 2049)), TestProtocol.Lobby);
        Bus.Inject(7, [.. Packet(1, 1, Local), 0xff], TestProtocol.Lobby);
        ExpectIssue(7, null, null);
        Bus.Inject(7, Packet(1, 1, Local), TestProtocol.Lobby);
        Bus.Inject(7, Packet(1, 2, Api), TestProtocol.Lobby);
        Game.CurrentGameState.Value = GameState.InGame;
        LobbySync.Publish("late lobby");
        Poll(2);
        Assert.Null(LobbySync.ModuleIssue("ratlab.advanced", Version, Version));
        Assert.Empty(Bus.Sent);
        Assert.Empty(LobbySync.Reports);
        Assert.Empty(LobbySync.Snapshot);
        LobbySync.FinishLoading();
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Assert.Empty(LobbySync.Local);
    }

    [Fact]
    public void AReportedMissingModuleIsFrozenEvenWhenAnotherClientCanStillReport()
    {
        _net.ConnectedClients.Add(9, new object());
        Poll(0);
        Bus.Inject(7, Packet(1, 1, Api), TestProtocol.Lobby);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Bus.Inject(7, Packet(1, 2, Local), TestProtocol.Lobby);
        Bus.Inject(9, Packet(1, 3, Local), TestProtocol.Lobby);
        ExpectIssue(7, "ratlab.advanced", null);
        Assert.True(LobbySync.AllClientsReportModule("ratlab.api", Version));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LateReportsIgnoreReusedIdsAndNewConnections(bool replace)
    {
        Poll(0);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        if (replace)
            _net.ConnectedClients[7] = new object();
        else
            _net.ConnectedClients.Add(9, new object());
        Bus.Inject(7, Packet(1, 1, Local), TestProtocol.Lobby);
        Bus.Inject(9, Packet(1, 2, Local), TestProtocol.Lobby);
        ExpectIssue(replace ? 7ul : 9ul, null, null);
        Game.CurrentGameState.Value = GameState.InLobby;
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Poll(1);
        Assert.Single(LobbySync.Reports);
        Assert.False(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
    }

    [Fact]
    public void OpeningCallbacksCannotChangeTheCompatibilityDecision()
    {
        Poll(0);
        Game.CurrentGameState.Value = GameState.InGame;
        bool called = false;
        Round.Started += _ =>
        {
            called = true;
            Bus.Inject(7, Packet(1, 1, Local), TestProtocol.Lobby);
            ExpectIssue(7, null, null);
        };
        try
        {
            typeof(Round).GetMethod("Begin", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, [Game]);
            Assert.True(called);
            Assert.False(Bus.Registered(TestProtocol.Lobby));
            Assert.Empty(LobbySync.Local);
        }
        finally
        {
            Round.Shutdown();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheHostMayUseReportsForOnlyOneOpeningDraw(bool initializing)
    {
        Poll(0);
        Bus.Inject(7, Packet(1, 17, Local), TestProtocol.Lobby);
        if (initializing)
        {
            Game.CurrentGameState.Value = GameState.InitializingGame;
            Poll(.125f);
            Assert.True(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        }
        Game.CurrentGameState.Value = GameState.InGame;
        Poll(.25f);
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Assert.Empty(LobbySync.Reports);
        Assert.True(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        LobbySync.FinishLoading();
        LobbySync.FinishLoading();
        Assert.False(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
        Assert.Equal(0, _net.DisconnectSubscribers);
        Game.CurrentGameState.Value = GameState.InLobby;
        Poll(.5f);
        Assert.False(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
    }

    [Fact]
    public void JoiningOrReplacingAMemberWhileLoadingDisablesTheDraw()
    {
        Poll(0);
        Bus.Inject(7, Packet(1, 17, Local), TestProtocol.Lobby);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        Assert.True(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        _net.ConnectedClients[7] = new object();
        Bus.Inject(7, Packet(1, 18, Local), TestProtocol.Lobby);
        Assert.False(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        _net.StopServer();
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
        Assert.False(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
    }

    [Fact]
    public void OldStateChangeCannotCloseAReplacementLobby()
    {
        Game.CurrentGameState.OnValueChanged += (_, _) => ReplaceLobby();
        Poll(0);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        CheckReplacement();
    }

    [Fact]
    public void OldDisconnectCannotRetireAReportWithTheSameClientIdInANewLobby()
    {
        _net.OnClientDisconnectCallback += Rejoin;
        void Rejoin(ulong id)
        {
            _net.OnClientDisconnectCallback -= Rejoin;
            _net.ConnectedClients.Add(id, new object());
            ReplaceLobby();
        }
        Poll(0);
        _net.Disconnect(7);
        CheckReplacement();
    }

    [Fact]
    public void OldStopWhileLoadingCannotCloseAReplacementLobby()
    {
        _net.OnServerStopped += Rehost;
        void Rehost(bool wasHost)
        {
            _net.OnServerStopped -= Rehost;
            _net.IsHost = true;
            ReplaceLobby();
        }
        Poll(0);
        Game.CurrentGameState.Value = GameState.InitializingGame;
        _net.StopServer();
        CheckReplacement();
    }

    private void ReplaceLobby()
    {
        GameManager.instance = new GameManager();
        Poll(1);
        Bus.Inject(7, Packet(1, 77, Local), TestProtocol.Lobby);
    }

    private void CheckReplacement()
    {
        Assert.True(Bus.Registered(TestProtocol.Lobby));
        Assert.True(LobbySync.AllClientsReportModule("ratlab.advanced", Version));
        Assert.Equal(1, _net.DisconnectSubscribers);
        Assert.Equal(1, Game.CurrentGameState.Subscribers);
        _net.StopServer();
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Assert.Empty(LobbySync.Reports);
        Assert.Equal(0, _net.DisconnectSubscribers);
        Assert.Equal(0, Game.CurrentGameState.Subscribers);
    }

    [Fact]
    public void LobbyAndMatchChannelsHaveIndependentLifetimes()
    {
        RatLab.Advanced.Session.Poll();
        Poll(0);
        Poll(1);
        Assert.True(Bus.Registered(TestProtocol.Lobby));
        Assert.NotNull(Bus.Handler);
        Assert.Equal(2, _net.DisconnectSubscribers);
        var old = Bus;
        _net.CustomMessagingManager = new CustomMessagingManager();
        Poll(2);
        Assert.False(old.Registered(TestProtocol.Lobby));
        Assert.NotNull(old.Handler);
        Assert.True(Bus.Registered(TestProtocol.Lobby));
        RatLab.Advanced.Session.Poll();
        Assert.Null(old.Handler);
        Game.CurrentGameState.Value = GameState.InGame;
        Assert.True(Bus.Registered(TestProtocol.Lobby));
        LobbySync.FinishLoading();
        Assert.False(Bus.Registered(TestProtocol.Lobby));
        Assert.NotNull(Bus.Handler);
        Assert.Equal(1, _net.DisconnectSubscribers);
        Assert.True(RatLab.Advanced.Session.BeginMatch(true));
        Assert.NotEqual(0u, RatLab.Advanced.Session.Epoch);
        LobbySync.Close();
        Assert.NotNull(Bus.Handler);
    }
}
