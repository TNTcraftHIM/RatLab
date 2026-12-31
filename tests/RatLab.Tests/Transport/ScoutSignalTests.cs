using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private static ScoutSignal Sight => new()
    {
        Chef = 0,
        Rat = (1ul << 48) + 13,
        SampledAt = 39.875,
        Seen = 1
    };

    private void SetSightClock(double now) => _net.ServerTime.Offset = now - UnityEngine.Time.time;

    [Fact]
    public void SightAcceptsDistinctBodiesAndOnlyTheFreshBinaryStates()
    {
        var start = Sight with { SampledAt = 0 };
        Assert.True(start.Valid(0));
        Assert.True(start.Valid(.34999));
        Assert.False(start.Valid(.35));
        Assert.True((start with { SampledAt = .1, Chef = 7, Rat = 0, Seen = 0 }).Valid(0));
        Assert.False((start with { SampledAt = .10001 }).Valid(0));
        Assert.False((start with { Rat = 0 }).Valid(0));
        Assert.False((start with { Chef = start.Rat }).Valid(0));
        for (int value = 2; value <= byte.MaxValue; value++)
            Assert.False((start with { Seen = (byte)value }).Valid(0));
        foreach (double invalid in new[] { -.01, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.False(start.Valid(invalid));
            Assert.False((start with { SampledAt = invalid }).Valid(0));
        }
    }

    [Fact]
    public void TheChefSendsOnlyToTheServerAfterTheOpeningFrame()
    {
        SetClient();
        ChangeState(GameState.InGame);
        SetSightClock(40);
        Session.ReportSight(Sight.Chef, Sight.Rat, Sight.SampledAt, true);
        Assert.Empty(Bus.Sent);
        Bus.Inject(0, Encode(81, Match with { Actor = Sight.Chef, Job = Job.Chef }));
        Session.ReportSight(Sight.Chef, Sight.Chef, Sight.SampledAt, true);
        Session.ReportSight(Sight.Chef, Sight.Rat, double.NaN, true);
        Session.ReportSight(Sight.Chef, Sight.Rat, 39, false);
        Session.ReportSight(Sight.Chef, Sight.Rat, Sight.SampledAt, true);
        _net.Disconnect(0);
        Session.ReportSight(Sight.Chef, Sight.Rat, 40, false);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, packet.Id);
        Assert.Equal(TestProtocol.Channel, packet.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        Assert.Equal(Size<ScoutSignal>(), packet.Bytes.Length);
        Assert.Equal(81u, BitConverter.ToUInt32(packet.Bytes, 0));
        Assert.Equal(Sight.Chef, BitConverter.ToUInt64(packet.Bytes, At<ScoutSignal>(nameof(ScoutSignal.Chef))));
        Assert.Equal(Sight.Rat, BitConverter.ToUInt64(packet.Bytes, At<ScoutSignal>(nameof(ScoutSignal.Rat))));
        Assert.Equal(Sight.SampledAt, BitConverter.ToDouble(packet.Bytes, At<ScoutSignal>(nameof(ScoutSignal.SampledAt))));
        Assert.Equal(1, packet.Bytes[At<ScoutSignal>(nameof(ScoutSignal.Seen))]);
        Assert.Empty(ScoutAlert.Received);
    }

    [Fact]
    public void AGuestChefsFreshSightIsRelayedOnlyToTheSeatChosenByTheHost()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        _net.ConnectedClients.Add(9, new object());
        Jobs.ScoutRoute = (sender, chef, rat) =>
            sender == 7 && chef == Sight.Chef && rat == Sight.Rat ? 9ul : null;
        byte[] wire = Encode(epoch, Sight);
        Bus.Inject(0, wire);
        Bus.Inject(9, wire);
        Bus.Inject(11, wire);
        Bus.Inject(7, wire, PreviousChannel);
        Bus.Inject(7, Encode(epoch ^ 1, Sight));
        Bus.Inject(7, Encode(epoch, Sight with { Chef = 15 }));
        Bus.Inject(7, Encode(epoch, Sight with { Rat = 99 }));
        Bus.Inject(7, Encode(epoch, Sight with { Seen = 2 }));
        Bus.Inject(7, Encode(epoch, Sight with { SampledAt = 39.6 }));
        Bus.Inject(7, Encode(epoch, Sight with { SampledAt = 40.2 }));
        Assert.Empty(Bus.Sent);

        Bus.Inject(7, wire);
        Bus.Inject(7, wire);
        Bus.Inject(7, Encode(epoch, Sight with { SampledAt = 39.75, Seen = 0 }));
        var hidden = Encode(epoch, Sight with { SampledAt = 40, Seen = 0 });
        Bus.Inject(7, hidden);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Equal(wire, Bus.Sent[0].Bytes);
        Assert.Equal(hidden, Bus.Sent[1].Bytes);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(9ul, packet.Id);
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        });
        Assert.Empty(ScoutAlert.Received);
        _net.Disconnect(9);
        SetSightClock(40.25);
        Bus.Inject(7, Encode(epoch, Sight with { SampledAt = 40.25 }));
        Assert.Equal(2, Bus.Sent.Count);
    }

    [Fact]
    public void TasksOnlyNeverSendRelayOrReceiveSight()
    {
        ChangeState(GameState.InGame);
        SetSightClock(40);
        Jobs.ScoutRoute = (sender, _, _) => sender == 0 ? 7ul : 0ul;
        Assert.True(Session.BeginMatch(true, false));
        Session.ReportSight(Sight.Chef, Sight.Rat, Sight.SampledAt, true);
        Bus.Inject(7, Encode(Session.Epoch, Sight));
        Assert.Empty(Bus.Sent);
        Assert.Empty(ScoutAlert.Received);
        ReconnectAsClient();
        Bus.Inject(0, EncodeTasks(81, Tasks));
        Assert.Equal(Tasks, Assert.Single(LocalView.Received));
        Bus.Inject(0, Encode(81, Sight));
        Session.ReportSight(Sight.Chef, Sight.Rat, Sight.SampledAt, true);
        Assert.Empty(Bus.Sent);
        Assert.Empty(ScoutAlert.Received);
    }

    [Fact]
    public void SightSamplesAreIndependentForEachScoutAndClearedWhenTheirSeatDisconnects()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        _net.ConnectedClients.Add(9, new object());
        Jobs.ScoutRoute = (_, _, rat) => rat switch { 20 => 7ul, 21 => 9ul, _ => 0ul };
        Session.ReportSight(0, 20, 39.875, true);
        Session.ReportSight(0, 21, 39.875, false);
        Session.ReportSight(0, 20, 39.875, false);
        Session.ReportSight(0, 22, 40, true);
        Assert.Empty(ScoutAlert.Received);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Equal(7ul, Bus.Sent[0].Id);
        Assert.Equal(9ul, Bus.Sent[1].Id);
        Assert.Equal(Encode(epoch, Sight with { Rat = 20 }), Bus.Sent[0].Bytes);
        Assert.Equal(Encode(epoch, Sight with { Rat = 21, Seen = 0 }), Bus.Sent[1].Bytes);
        _net.Disconnect(7);
        _net.ConnectedClients.Add(7, new object());
        Bus.Sent.Clear();
        Session.ReportSight(0, 20, 39.875, true);
        Session.ReportSight(0, 21, 39.875, true);
        Assert.Equal(7ul, Assert.Single(Bus.Sent).Id);
    }

    [Fact]
    public void TheHostScoutReceivesDirectlyAndANewEpochDoesNotKeepThePreviousSample()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        Jobs.ScoutRoute = (sender, chef, rat) =>
            sender == 7 && chef == Sight.Chef && rat == Sight.Rat ? 0ul : null;
        var wire = Encode(epoch, Sight);
        Bus.Inject(7, wire);
        Bus.Inject(7, wire);
        Assert.Equal((Sight.Chef, Sight.Rat, Sight.SampledAt, true), Assert.Single(ScoutAlert.Received));
        Assert.True(Session.BeginMatch(true));
        Bus.Inject(7, wire);
        Assert.Single(ScoutAlert.Received);
        Bus.Inject(7, Encode(Session.Epoch, Sight with { Seen = 0 }));
        Assert.Equal((Sight.Chef, Sight.Rat, Sight.SampledAt, false), ScoutAlert.Received[1]);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void AHostChefAndGuestScoutUseTheSameSignalAndNoStaleOrForgedDownlinkIsPlayed()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        Jobs.ScoutRoute = (sender, chef, rat) =>
            sender == 0 && chef == Sight.Chef && rat == Sight.Rat ? 7ul : null;
        Session.ReportSight(Sight.Chef, Sight.Rat, Sight.SampledAt, true);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, packet.Id);
        Assert.Equal(Encode(epoch, Sight), packet.Bytes);
        Assert.Empty(ScoutAlert.Received);
        ReconnectAsClient();
        Bus.Inject(0, packet.Bytes);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match with { Actor = Sight.Rat, Job = Job.Scout }));
        Bus.Inject(9, packet.Bytes);
        Bus.Inject(0, packet.Bytes, PreviousChannel);
        Bus.Inject(0, Encode(epoch ^ 1, Sight));
        Bus.Inject(0, Encode(epoch, Sight with { Seen = 2 }));
        Bus.Inject(0, Encode(epoch, Sight with { SampledAt = 39 }));
        Bus.Inject(0, Encode(epoch, Sight with { SampledAt = 41 }));
        Assert.Empty(ScoutAlert.Received);
        Bus.Inject(0, packet.Bytes);
        Assert.Equal((Sight.Chef, Sight.Rat, Sight.SampledAt, true), Assert.Single(ScoutAlert.Received));
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Bus.Inject(0, packet.Bytes);
        Assert.Single(ScoutAlert.Received);
    }
}
