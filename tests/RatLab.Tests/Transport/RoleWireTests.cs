using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport;

// 职业底子用的消息，以及所有消息共用的头部、方向和开局门槛。
public partial class SessionTests
{
    private const ulong Pepper = 0xfedc_ba98_7654_3210;

    // 按到达顺序记下联机层交出来的东西。Views 是当时已经显示过几份状态。
    private sealed class Inbox : IRoleInbox
    {
        internal readonly List<object> Heard = new();
        internal int Views = -1;
        public void OnPress(ulong sender, in RolePress press) => Heard.Add(("press", sender, press));
        public void OnSend(ulong sender, ulong role, byte code, byte[] data) =>
            Heard.Add(("send", sender, role, code, Convert.ToHexString(data)));
        public void OnSignal(ulong role, ulong owner, byte code, byte[] data) =>
            Heard.Add(("signal", role, owner, code, Convert.ToHexString(data)));
        public void OnSay(ulong role, string key) => Heard.Add(("say", role, key));
        public void OnRefuse(ulong role, string key) => Heard.Add(("refuse", role, key));
        public void OnAway(ulong body, bool away) => Heard.Add(("away", body, away));
        public void OnNumbers(IReadOnlyList<RoleValues> roles)
        {
            Views = LocalView.Received.Count;
            foreach (var role in roles)
                Heard.Add(("numbers", role.Role, string.Join(",", role.Values)));
        }
    }

    private static Inbox Listen()
    {
        var inbox = new Inbox();
        Session.Inbox = inbox;
        return inbox;
    }

    private static RolePress PepperPress => new(Pepper, 40, new Vector3(1.5f, .25f, -3), new Vector3(.6f, 0, .8f), 92);

    [Fact]
    public void BuiltInRolesTravelAsTheHashTheyWillKeepAfterMoving()
    {
        var keys = new HashSet<ulong>();
        foreach (var job in Enum.GetValues<Job>().Except([Job.None, Job.Chef, Job.Ghost, Job.Wildcard]))
        {
            Assert.Equal(Role.Hash("ratlab.advanced." + job.ToString().ToLowerInvariant()), RoleKeys.Of(job));
            Assert.Equal(job, RoleKeys.Job(RoleKeys.Of(job)));
            Assert.True(keys.Add(RoleKeys.Of(job)));
        }
        foreach (var style in Enum.GetValues<ChefStyle>().Except([ChefStyle.None]))
        {
            Assert.Equal(Role.Hash("ratlab.advanced." + style.ToString().ToLowerInvariant()), RoleKeys.Of(style));
            Assert.Equal(style, RoleKeys.Style(RoleKeys.Of(style)));
            Assert.True(keys.Add(RoleKeys.Of(style)));
        }
        Assert.DoesNotContain(0ul, keys);
        Assert.All([Job.None, Job.Chef, Job.Ghost, Job.Wildcard], job => Assert.Equal(0ul, RoleKeys.Of(job)));
        Assert.Equal(0ul, RoleKeys.Of(ChefStyle.None));
    }

    [Theory]
    [InlineData((int)Job.Scout, (int)ChefStyle.None)]
    [InlineData((int)Job.Chef, (int)ChefStyle.Listen)]
    [InlineData((int)Job.Ghost, (int)ChefStyle.None)]
    public void AnUnknownRoleShowsAsNoRoleAndTheRestOfTheStateStays(int job, int style)
    {
        SetClient();
        ChangeState(GameState.InGame);
        var known = Match with { Job = (Job)job, Style = (ChefStyle)style, TrapMeters = 12, Layout = 3078, CueUntil = 41.5 };
        byte[] wire = Encode(81, known);
        BitConverter.GetBytes(Pepper).CopyTo(wire, RoleAt);
        Bus.Inject(0, wire);
        Bus.Inject(0, Encode(81, known));
        var unknown = known with { Job = known.Job is Job.Chef or Job.Ghost ? known.Job : Job.None, Style = ChefStyle.None };
        Assert.Equal(new[] { unknown, known }, LocalView.Received);
    }

    [Fact]
    public void ASkillThatRunsUntilStoppedMayUseInfiniteTimes()
    {
        StartHostRound();
        var endless = Match with { Job = Job.Scout, BoostUntil = double.PositiveInfinity, Wait = float.PositiveInfinity };
        Session.Send(0, endless);
        Session.Send(7, endless);
        Assert.Equal(endless, Assert.Single(LocalView.Received));
        LocalView.Received.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Assert.Single(Bus.Sent).Bytes);
        Assert.Equal(endless, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void EveryKindOnlyTravelsItsOwnWay()
    {
        Message[] player = [Message.Press, Message.Send, Message.Choice, Message.Report, Message.Exile, Message.Ready,
            Message.Care, Message.Snare, Message.Cage, Message.Paper, Message.Sight, Message.Kick, Message.Kitchen, Message.Slip];
        Message[] host = [Message.State, Message.Tasks, Message.Numbers, Message.Effect, Message.Signal, Message.Say,
            Message.Refuse, Message.Away, Message.Gamble, Message.Card, Message.Paper, Message.Sight, Message.KickCounts, Message.SabotageSound];
        Assert.Equal(Enum.GetValues<Message>(), player.Union(host).Order());
        var inbox = Listen();
        void Flood(ulong from, uint epoch, Message[] skip)
        {
            for (int kind = 0; kind <= byte.MaxValue; kind++)
                if (!skip.Contains((Message)kind))
                    Bus.Inject(from, [.. BitConverter.GetBytes(epoch), (byte)kind, .. new byte[FrameBytes]]);
        }

        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, true, TaskFeatures.CageCheck));
        Flood(7, Session.Epoch, player);
        Assert.Empty(LocalView.Received);
        ReconnectAsClient();
        Bus.Inject(0, Encode(81, Match));
        Flood(0, 81, host);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
        Assert.Empty(inbox.Heard);
        Assert.Empty(FieldEffects.Events);
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(FlourTask.Requests);
        Assert.Empty(NapkinTask.Requests);
        Assert.Empty(Plugin.ReportRequests);
        Assert.Empty(Plugin.ExileRequests);
        Assert.Empty(Plugin.GambleReadyRequests);
        Assert.Empty(TrapSnare.Requests);
        Assert.Empty(CageCheck.Reports);
        Assert.Empty(CageSlip.Requests);
        Assert.Empty(KickAction.Requests);
        Assert.Empty(TaskKick.Received);
        Assert.Empty(KickSound.Played);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void ACutOffStateRaisesAnErrorAndLeavesTheMatchClosed()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Bus.Inject(0, Encode(81, Tuning.Defaults));
        Assert.Throws<EndOfStreamException>(() => Bus.Inject(0, Encode(81, Match)[..^1]));
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClientEntersOnlyWithBothTheFirstStateAndTheNumbers(bool numbersFirst)
    {
        StartHostRound();
        uint epoch = Session.Epoch;
        Tuning.Current = Tuning.Defaults with { ChefCd = 42 };
        var skills = Tuning.Current;
        Session.Send(7, Match);
        // 让外部职业的数值超过单包的 1296 字节，后面再跟一个空表。
        int[] values = Enumerable.Range(-3, 400).ToArray();
        Session.Wire.Numbers([new RoleValues(Pepper, values), new RoleValues(RoleKeys.Of(Job.Scout), [])]);
        Session.Wire.Signal(7, Pepper, 33, 4, []);
        byte[] state = Bus.Sent[0].Bytes, numbers = Bus.Sent[1].Bytes, signal = Bus.Sent[2].Bytes;
        Assert.Equal(NetworkDelivery.ReliableFragmentedSequenced, Bus.Sent[1].Delivery);

        ReconnectAsClient();
        Bus.Injecting = null;
        var inbox = Listen();
        // 只差一样时，迟来的另一局、通知和特效都不能把它推进局。
        Bus.Inject(0, numbersFirst ? numbers : state);
        Bus.Inject(0, signal);
        Bus.Inject(0, Encode(epoch, new Cast { Kind = EffectKind.Rat }));
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, numbersFirst ? state : numbers);
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(skills, Tuning.Current);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
        Assert.Equal(1, inbox.Views);
        Assert.Equal(new object[] { ("numbers", Pepper, string.Join(",", values)), ("numbers", RoleKeys.Of(Job.Scout), "") }, inbox.Heard);
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, signal);
        Assert.Equal(("signal", Pepper, 33ul, (byte)4, ""), inbox.Heard[^1]);
    }

    [Fact]
    public void IncompleteNumbersNeverPublishAPartialMatch()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Bus.Injecting = null;
        var inbox = Listen();
        Bus.Inject(0, Encode(81, Match));
        var skills = Tuning.Defaults with { ChefCd = 42 };
        byte[] settings = Encode(81, skills);
        byte[] full = [.. settings, .. BitConverter.GetBytes(Pepper), .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(-3)];

        // 刚好读完共享设置就是合法的空表，其余截断都不能开局。
        for (int end = Head; end < full.Length; end++)
            if (end != settings.Length)
                Bus.Inject(0, full[..end]);
        Bus.Inject(0, [.. full, 1]);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(Tuning.Defaults, Tuning.Current);
        Assert.Empty(LocalView.Received);
        Assert.Empty(inbox.Heard);

        Bus.Inject(0, full);
        Assert.Equal(81u, Session.Epoch);
        Assert.Equal(skills, Tuning.Current);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
        Assert.Equal(("numbers", Pepper, "-3"), Assert.Single(inbox.Heard));
    }

    [Fact]
    public void InvalidRoleCountsCannotDiscardPendingNumbersFromAnotherRound()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Bus.Injecting = null;
        var skills = Tuning.Defaults with { ChefCd = 42 };
        Bus.Inject(0, Encode(81, skills));
        foreach (int count in new[] { -1, 2, int.MaxValue })
            Bus.Inject(0, [.. Encode(82, Tuning.Defaults), .. BitConverter.GetBytes(Pepper),
                .. BitConverter.GetBytes(count), .. BitConverter.GetBytes(1)]);

        Bus.Inject(0, Encode(81, Match));
        Assert.Equal(81u, Session.Epoch);
        Assert.Equal(skills, Tuning.Current);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void NumbersFromAnotherMatchDoNotCount()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Bus.Injecting = null;
        Bus.Inject(0, Encode(81, Tuning.Defaults));
        Bus.Inject(0, Encode(82, Match));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(82, Tuning.Defaults));
        Assert.Equal(82u, Session.Epoch);
        ChangeState(GameState.InLobby);
        ChangeState(GameState.InGame);
        // 上一局的数值留不到下一局。
        Bus.Inject(0, Encode(83, Match));
        Assert.Equal(0u, Session.Epoch);
    }

    [Fact]
    public void PacketsThatArriveWhileLoadingAreHandledInOrderAfterwards()
    {
        SetClient();
        ChangeState(GameState.InitializingGame);
        Bus.Injecting = null;
        var inbox = Listen();
        var cast = new Cast { Kind = EffectKind.Rat, Start = 3 };
        byte[] signal = [.. BitConverter.GetBytes(81u), (byte)Message.Signal, .. BitConverter.GetBytes(Pepper), .. BitConverter.GetBytes(33ul), 1, 9];
        Bus.Inject(0, Encode(81, Match));
        Bus.Inject(0, Encode(81, Tuning.Defaults));
        Bus.Inject(0, signal);
        Bus.Inject(9, Encode(81, cast));
        Session.Poll();
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
        // 进局后先来的是新包，收着的仍要排在它前面。
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Bus.Inject(0, Encode(81, cast));
        Assert.Equal(81u, Session.Epoch);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
        Assert.Equal(("signal", Pepper, 33ul, (byte)1, "09"), Assert.Single(inbox.Heard));
        Assert.Equal(cast, Assert.Single(FieldEffects.Events));
        Session.Poll();
        Assert.Single(LocalView.Received);
    }

    [Fact]
    public void PollAloneOpensAMatchThatFullyArrivedWhileLoading()
    {
        SetClient();
        ChangeState(GameState.InitializingGame);
        Bus.Injecting = null;
        Bus.Inject(0, Encode(81, Tuning.Defaults));
        Bus.Inject(0, Encode(81, Match));
        ChangeState(GameState.InGame);
        Assert.Equal(81u, Session.Epoch);
        Assert.Equal(1, GameManager.instance.CurrentGameState.Subscribers);
        ChangeState(GameState.InLobby);
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
    }

    [Theory]
    [InlineData(true, (int)Phase.Off)]
    [InlineData(true, (int)Phase.Match)]
    [InlineData(true, (int)Phase.Tasks)]
    [InlineData(false, (int)Phase.Off)]
    [InlineData(false, (int)Phase.Match)]
    [InlineData(false, (int)Phase.Tasks)]
    public void RestartDuringLoadingDiscardsTheOldOpeningEvenWithoutALobbyPoll(bool roles, int next)
    {
        SetClient();
        Bus.Injecting = null;
        ChangeState(GameState.InitializingGame);
        if (roles)
        {
            Bus.Inject(0, Encode(81, Match));
            Bus.Inject(0, Encode(81, Tuning.Defaults));
            Bus.Inject(0, Encode(81, new Cast { Kind = EffectKind.Rat }));
        }
        else
            Bus.Inject(0, EncodeTasks(81, Tasks));

        var state = GameManager.instance.CurrentGameState;
        state.Value = GameState.InLobby;
        state.Value = GameState.InitializingGame;
        if ((Phase)next == Phase.Match)
        {
            Bus.Inject(0, Encode(82, Tuning.Defaults));
            Bus.Inject(0, Encode(82, Match));
        }
        else if ((Phase)next == Phase.Tasks)
            Bus.Inject(0, EncodeTasks(82, Tasks));
        ChangeState(GameState.InGame);

        bool stock = (Phase)next == Phase.Off;
        Assert.Equal(stock ? 0u : 82u, Session.Epoch);
        Assert.Equal(stock ? 0 : 1, state.Subscribers);
        Assert.Empty(FieldEffects.Events);
        if (stock)
            Assert.Empty(LocalView.Received);
        else
            Assert.Equal((Phase)next, Assert.Single(LocalView.Received).Phase);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AHalfReceivedOpeningEndsWithItsRound(bool numbersFirst, bool whileLoading)
    {
        SetClient();
        Bus.Injecting = null;
        var state = GameManager.instance.CurrentGameState;
        ChangeState(whileLoading ? GameState.InitializingGame : GameState.InGame);
        byte[] numbers = Encode(81, Tuning.Defaults), frame = Encode(81, Match);
        Bus.Inject(0, numbersFirst ? numbers : frame);
        ChangeState(GameState.InGame);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(1, state.Subscribers);

        state.Value = GameState.InitializingGame;
        state.Value = GameState.InGame;
        Assert.Equal(0, state.Subscribers);
        Bus.Inject(0, numbersFirst ? frame : numbers);
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
        // 旧局的迟到帧也不能冲掉新局只发一次的数值。
        Bus.Inject(0, Encode(82, Tuning.Defaults));
        Bus.Inject(0, numbersFirst ? frame : numbers);
        Bus.Inject(0, Encode(82, Match));
        Assert.Equal(82u, Session.Epoch);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
        Assert.Equal(1, state.Subscribers);
    }

    [Fact]
    public void AReplacementWorldDropsTheOldLoadingQueueBeforeItsFirstPoll()
    {
        SetClient();
        ChangeState(GameState.InitializingGame);
        Bus.Inject(0, EncodeTasks(81, Tasks));
        var previous = GameManager.instance;
        GameManager.instance = new GameManager();
        GameManager.instance.CurrentGameState.Value = GameState.InitializingGame;
        Bus.Inject(0, EncodeTasks(82, Tasks));
        ChangeState(GameState.InGame);
        Assert.Equal(82u, Session.Epoch);
        Assert.Equal(0, previous.CurrentGameState.Subscribers);
        Assert.Equal(Tasks, Assert.Single(LocalView.Received));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewWorldCanCancelItsOpeningBeforeTheFirstPoll(bool disconnect)
    {
        StartClientRound();
        var previous = GameManager.instance;
        GameManager.instance = new GameManager();
        var state = GameManager.instance.CurrentGameState;
        state.Value = GameState.InitializingGame;
        Bus.Inject(0, EncodeTasks(82, Tasks));
        if (disconnect)
        {
            _net.Disconnect(_net.LocalClientId);
            _net.IsConnectedClient = true;
        }
        else
            state.Value = GameState.InLobby;
        ChangeState(GameState.InGame);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(0, previous.CurrentGameState.Subscribers);
        Assert.Equal(0, state.Subscribers);
        Assert.Equal(new[] { Match, default }, LocalView.Received);
    }

    [Fact]
    public void ALostConnectionDropsWhatWasKeptWhileLoading()
    {
        SetClient();
        ChangeState(GameState.InitializingGame);
        Bus.Inject(0, Encode(81, Tuning.Defaults));
        Bus.Inject(0, Encode(81, Match));
        _net.ShutdownInProgress = true;
        Session.Poll();
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
        _net.ShutdownInProgress = false;
        ChangeState(GameState.InGame);
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
    }

    [Fact]
    public void APressCarriesTheRoleTimeEyeAimAndTarget()
    {
        StartClientRound();
        Session.Wire.Press(PepperPress);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, packet.Id);
        Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        byte[] expected =
        [
            .. BitConverter.GetBytes(81u), (byte)Message.Press, .. BitConverter.GetBytes(Pepper), .. BitConverter.GetBytes(40d),
            .. BitConverter.GetBytes(1.5f), .. BitConverter.GetBytes(.25f), .. BitConverter.GetBytes(-3f),
            .. BitConverter.GetBytes(.6f), .. BitConverter.GetBytes(0f), .. BitConverter.GetBytes(.8f), .. BitConverter.GetBytes(92ul)
        ];
        Assert.Equal(expected, packet.Bytes);
    }

    [Fact]
    public void TheHostHandsOnOnlyFreshPressesWithARealAim()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        var inbox = Listen();
        RolePress Aim(float x, float y, float z) => new(Pepper, 40, default, new Vector3(x, y, z), 0);
        RolePress At(double at) => new(Pepper, at, default, new Vector3(0, 0, 1), 0);
        RolePress[] invalid =
        [
            Aim(0, 0, 0), Aim(2, 0, 0), Aim(.9f, 0, 0), Aim(float.NaN, 0, 1), Aim(float.PositiveInfinity, 0, 0),
            At(39), At(40.2), At(double.NaN), At(double.PositiveInfinity), At(double.NegativeInfinity),
            new(Pepper, 40, new Vector3(float.NaN, 0, 0), new Vector3(0, 0, 1), 0)
        ];
        foreach (var press in invalid)
            Bus.Inject(7, Encode(epoch, press));
        Bus.Inject(0, Encode(epoch, PepperPress));
        Bus.Inject(9, Encode(epoch, PepperPress));
        Bus.Inject(7, Encode(epoch ^ 1, PepperPress));
        Assert.Empty(inbox.Heard);
        Bus.Inject(7, Encode(epoch, PepperPress));
        Bus.Inject(7, Encode(epoch, At(39.01)));
        Session.Wire.Press(PepperPress);
        Assert.Equal(new object[] { ("press", 7ul, PepperPress), ("press", 7ul, At(39.01)), ("press", 0ul, PepperPress) }, inbox.Heard);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void AClientsOwnDataReachesTheHostUnderItsSender()
    {
        StartClientRound();
        byte[] full = RoleData.Pack(new Full { First = 9 });
        Assert.Equal(RoleData.MaxBytes, full.Length);
        Session.Wire.Send(Pepper, 2, full);
        Session.Wire.Send(Pepper, 3, []);
        byte[] first = Bus.Sent[0].Bytes, second = Bus.Sent[1].Bytes;
        _net.ShutdownInProgress = true;
        Session.Poll();
        _net.ShutdownInProgress = false;
        _net.IsHost = true;
        _net.LocalClientId = 0;
        uint epoch = StartHostRound();
        var inbox = Listen();
        BitConverter.GetBytes(epoch).CopyTo(first, 0);
        BitConverter.GetBytes(epoch).CopyTo(second, 0);
        Bus.Inject(7, first);
        Bus.Inject(7, second);
        Session.Wire.Send(Pepper, 4, [1]);
        Assert.Equal(new object[]
        {
            ("send", 7ul, Pepper, (byte)2, Convert.ToHexString(full)), ("send", 7ul, Pepper, (byte)3, ""),
            ("send", 0ul, Pepper, (byte)4, "01")
        }, inbox.Heard);
        Assert.Throws<ArgumentException>(() => RoleData.Pack(new Over()));
    }

    [StructLayout(LayoutKind.Sequential, Size = RoleData.MaxBytes)]
    private struct Full { public byte First; }

    [StructLayout(LayoutKind.Sequential, Size = RoleData.MaxBytes + 1)]
    private struct Over { public byte First; }

    [Fact]
    public void PrivateNoticesReachOnlyTheirReaderAndTheHostHearsItsOwnDirectly()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var host = Listen();
        Session.Wire.Signal(0, Pepper, 33, 1, [7]);
        Session.Wire.Say(0, Pepper, "pepper.use");
        Session.Wire.Refuse(0, Pepper, "pepper.nobody");
        Assert.Equal(new object[] { ("signal", Pepper, 33ul, (byte)1, "07"), ("say", Pepper, "pepper.use"),
            ("refuse", Pepper, "pepper.nobody") }, host.Heard);
        Assert.Empty(Bus.Sent);
        // 刚掉线的人收不到，也不该报错。
        Session.Wire.Signal(5, Pepper, 33, 1, [7]);
        Session.Wire.Say(5, Pepper, "pepper.use");
        Session.Wire.Refuse(5, Pepper, "pepper.nobody");
        Assert.Empty(Bus.Sent);
        Session.Wire.Signal(9, Pepper, 33, 2, [8, 0, 255]);
        Session.Wire.Say(9, Pepper, "pepper.use");
        Session.Wire.Refuse(9, Pepper, "pepper.nobody");
        Assert.All(Bus.Sent, packet => Assert.Equal((9ul, NetworkDelivery.ReliableSequenced), (packet.Id, packet.Delivery)));
        Assert.Equal(3, host.Heard.Count);

        ReconnectAsClient();
        var guest = Listen();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new object[] { ("signal", Pepper, 33ul, (byte)2, "0800FF"), ("say", Pepper, "pepper.use"),
            ("refuse", Pepper, "pepper.nobody") }, guest.Heard);
    }

    [Fact]
    public void PublicNoticesReachEveryoneOnceIncludingTheHost()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var host = Listen();
        Session.Wire.SignalAll(Pepper, 33, 3, [5]);
        Session.Wire.Away(33, true);
        Session.Wire.Away(33, false);
        object[] all = [("signal", Pepper, 33ul, (byte)3, "05"), ("away", 33ul, true), ("away", 33ul, false)];
        Assert.Equal(all, host.Heard);
        Assert.Equal(new ulong[] { 7, 9, 7, 9, 7, 9 }, Bus.Sent.Select(packet => packet.Id));
        var mine = Bus.Sent.FindAll(packet => packet.Id == 9);
        ReconnectAsClient();
        var guest = Listen();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var packet in mine)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(all, guest.Heard);
        // 客机不能替房主宣布。
        Bus.Sent.Clear();
        Session.Wire.SignalAll(Pepper, 33, 3, [5]);
        Session.Wire.Away(33, true);
        Session.Wire.Numbers([]);
        Session.Wire.Signal(7, Pepper, 33, 3, [5]);
        Assert.Empty(Bus.Sent);
        Assert.Equal(all.Length, guest.Heard.Count);
    }

    [Fact]
    public void ATasksOnlyMatchCarriesNoRoleMessages()
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, roles: false));
        SetSightClock(40);
        var inbox = Listen();
        Session.Wire.Press(PepperPress);
        Session.Wire.Send(Pepper, 1, []);
        Session.Wire.Signal(7, Pepper, 33, 1, []);
        Session.Wire.SignalAll(Pepper, 33, 1, []);
        Session.Wire.Say(7, Pepper, "pepper.use");
        Session.Wire.Refuse(7, Pepper, "pepper.nobody");
        Session.Wire.Numbers([]);
        Session.Wire.Away(33, true);
        Bus.Inject(7, Encode(Session.Epoch, PepperPress));
        Assert.Empty(inbox.Heard);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void MovedAimedRolesReachTheRoleBaseUnchanged()
    {
        StartClientRound();
        SetSightClock(40);
        // 放逐者按下时没有目标，只带准星方向。
        var ring = new RolePress(RoleKeys.Of(ChefStyle.Exile), Heading(90).At, default, Heading(90).Aim, 0);
        Session.Wire.Press(Heading(90));
        Session.Wire.Press(Challenge(Aim));
        Session.Wire.Press(ring);
        Assert.All(Bus.Sent, packet => Assert.Equal((byte)Message.Press, packet.Bytes[4]));
        Assert.Equal(new[] { RoleKeys.Of(Job.Trickster), RoleKeys.Of(ChefStyle.Gunslinger), RoleKeys.Of(ChefStyle.Exile) },
            Bus.Sent.Select(packet => BitConverter.ToUInt64(packet.Bytes, Head)));
        _net.ShutdownInProgress = true;
        Session.Poll();
        _net.ShutdownInProgress = false;
        _net.IsHost = true;
        _net.LocalClientId = 0;
        uint epoch = StartHostRound();
        var inbox = Listen();
        foreach (var packet in Bus.Sent.ToArray())
        {
            BitConverter.GetBytes(epoch).CopyTo(packet.Bytes, 0);
            Bus.Inject(7, packet.Bytes);
        }
        Assert.Equal(new object[] { ("press", 7ul, Heading(90)), ("press", 7ul, Challenge(Aim)), ("press", 7ul, ring) }, inbox.Heard);
    }
}
