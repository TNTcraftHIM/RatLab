using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private const ulong DoorActor = (1ul << 52) + 41;
    private static CageReport Unlock => new() { Actor = DoorActor, Door = 0, Result = 3 };
    private static byte[] SlipPacket(uint epoch, byte action) =>
        [.. BitConverter.GetBytes(epoch), (byte)Message.Slip, .. BitConverter.GetBytes(DoorActor), action];

    [Fact]
    public void CageSlipGoesOnlyToTheHostEvenWithCageChecksOff()
    {
        StartClientRound();
        Session.RequestSlip(DoorActor, SlipAction.Start);
        Session.RequestSlip(DoorActor, SlipAction.Try);
        Session.RequestSlip(DoorActor, SlipAction.Stop);
        Assert.Collection(Bus.Sent,
            sent => Assert.Equal(SlipPacket(81, 1), sent.Bytes),
            sent => Assert.Equal(SlipPacket(81, 2), sent.Bytes),
            sent => Assert.Equal(SlipPacket(81, 3), sent.Bytes));
        Assert.All(Bus.Sent, sent =>
        {
            Assert.Equal(NetworkManager.ServerClientId, sent.Id);
            Assert.Equal(NetworkDelivery.ReliableSequenced, sent.Delivery);
            Bus.Inject(0, sent.Bytes);
        });
        Assert.Empty(CageSlip.Requests);
        Assert.Empty(CageCheck.Reports);
    }

    [Fact]
    public void HostAcceptsOnlyCompleteCageSlipActionsFromTheCurrentRoleMatch()
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, false));
        Session.RequestSlip(DoorActor, SlipAction.Start);
        Bus.Inject(7, SlipPacket(Session.Epoch, 1));
        uint epoch = StartHostRound();
        byte[] packet = SlipPacket(epoch, 1);
        Bus.Inject(9, packet);
        Bus.Inject(7, SlipPacket(epoch ^ 1, 1));
        Bus.Inject(7, packet[..^1]);
        Bus.Inject(7, [.. packet, 0]);
        Bus.Inject(7, SlipPacket(epoch, 0));
        Bus.Inject(7, SlipPacket(epoch, 4));
        Assert.Empty(CageSlip.Requests);
        Session.RequestSlip(0, SlipAction.Start);
        Bus.Inject(7, packet);
        Bus.Inject(7, SlipPacket(epoch, 2));
        Bus.Inject(7, SlipPacket(epoch, 3));
        Assert.Equal(new[]
        {
            (0ul, 0ul, SlipAction.Start), (7ul, DoorActor, SlipAction.Start),
            (7ul, DoorActor, SlipAction.Try), (7ul, DoorActor, SlipAction.Stop)
        }, CageSlip.Requests);
        Assert.Empty(CageCheck.Reports);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void CageReportRequiresDistinctObjectsAndOneOfThreeResults()
    {
        Assert.False((Unlock with { Actor = 0 }).Valid);
        Assert.False((Unlock with { Door = DoorActor }).Valid);
        Assert.True((Unlock with { Actor = 0, Door = DoorActor }).Valid);
        for (int i = 0; i <= byte.MaxValue; i++)
            Assert.Equal(i is >= 1 and <= 3, (Unlock with { Result = (byte)i }).Valid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TaskFeaturesAloneCannotEnableCageChecks(bool roles)
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, roles, TaskOnlyFeatures));
        Session.RequestCage(DoorActor, 0, 1);
        Bus.Inject(7, Encode(Session.Epoch, Unlock));
        Assert.Empty(CageCheck.Reports);
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        var state = (roles ? Match : Tasks) with { Features = TaskOnlyFeatures };
        Bus.Inject(0, Snapshot(81, state));
        Assert.Equal(state, Assert.Single(LocalView.Received));
        Session.RequestCage(DoorActor, 0, 1);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void HostAcceptsCageReportsOnlyFromCurrentSeatsInAnEnabledRoleSession()
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, true, TaskFeatures.CageCheck));
        uint epoch = Session.Epoch;
        byte[] packet = Encode(epoch, Unlock);
        Bus.Inject(0, packet);
        Bus.Inject(9, packet);
        Bus.Inject(7, packet, PreviousChannel);
        Bus.Inject(7, Encode(epoch, Unlock with { Result = 4 }));
        Bus.Inject(7, Encode(epoch, Unlock with { Actor = 0 }));
        Session.RequestCage(0, 0, 2);
        Session.RequestCage(0, DoorActor, 0);
        Assert.Empty(CageCheck.Reports);
        Assert.Empty(Bus.Sent);
        Session.RequestCage(0, DoorActor, 1);
        Bus.Inject(7, packet);
        Assert.True(Session.BeginMatch(true, true, TaskFeatures.CageCheck));
        Bus.Inject(7, packet);
        Assert.Equal(new[] { (0ul, 0ul, DoorActor, (byte)1), (7ul, DoorActor, 0ul, (byte)3) }, CageCheck.Reports);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void ClientReportsOnlyToTheHostAndNeverTreatsAReportAsAResult()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Session.RequestCage(DoorActor, 0, 2);
        var state = Match with { Features = TaskFeatures.CageCheck };
        Bus.Inject(0, Encode(81, state));
        Session.RequestCage(0, 0, 2);
        Session.RequestCage(0, DoorActor, 4);
        Assert.Empty(Bus.Sent);
        Session.RequestCage(DoorActor, 0, 2);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, sent.Id);
        Assert.Equal(TestProtocol.Channel, sent.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, sent.Delivery);
        Assert.Equal(Size<CageReport>(), sent.Bytes.Length);
        Assert.Equal(81u, BitConverter.ToUInt32(sent.Bytes, 0));
        Assert.Equal(DoorActor, BitConverter.ToUInt64(sent.Bytes, At<CageReport>(nameof(CageReport.Actor))));
        Assert.Equal(0ul, BitConverter.ToUInt64(sent.Bytes, At<CageReport>(nameof(CageReport.Door))));
        Assert.Equal(2, sent.Bytes[At<CageReport>(nameof(CageReport.Result))]);
        Bus.Inject(0, sent.Bytes);
        Assert.Empty(CageCheck.Reports);
        Assert.Empty(FieldEffects.Events);
        Assert.Equal(state, Assert.Single(LocalView.Received));
        Bus.Inject(0, Encode(81, default(Frame)));
        Session.RequestCage(DoorActor, 0, 2);
        Assert.Single(Bus.Sent);
    }
}
