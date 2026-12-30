using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private const ulong DoorActor = (1ul << 52) + 41;
    private static CageReport Unlock => new() { Actor = DoorActor, Door = 0, Result = 3 };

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
    public void TheFourTaskFeaturesCannotEnableCageChecks(bool roles)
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
        byte[] retired = [.. BitConverter.GetBytes(epoch), .. BitConverter.GetBytes(4ul), .. BitConverter.GetBytes(5ul), 1];
        Bus.Inject(7, retired, PreviousChannel);
        Bus.Inject(0, packet);
        Bus.Inject(9, packet);
        Bus.Inject(7, packet, PreviousChannel);
        Bus.Inject(7, packet[..^1]);
        Bus.Inject(7, [.. packet, 0]);
        Bus.Inject(7, [.. packet, 0, 0]);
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
    public void ClientReportsOnlyToTheHostAndNeverTreatsAReportOrTwelveBytePacketAsAResult()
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
        Assert.Equal(21, sent.Bytes.Length);
        Assert.Equal(81u, BitConverter.ToUInt32(sent.Bytes, 0));
        Assert.Equal(DoorActor, BitConverter.ToUInt64(sent.Bytes, 4));
        Assert.Equal(0ul, BitConverter.ToUInt64(sent.Bytes, 12));
        Assert.Equal(2, sent.Bytes[20]);
        Bus.Inject(0, sent.Bytes);
        Bus.Inject(0, sent.Bytes[..12]);
        Assert.Empty(CageCheck.Reports);
        Assert.Empty(FieldEffects.Events);
        Assert.Equal(state, Assert.Single(LocalView.Received));
        Bus.Inject(0, Encode(81, default(Frame)));
        Session.RequestCage(DoorActor, 0, 2);
        Assert.Single(Bus.Sent);
    }
}
