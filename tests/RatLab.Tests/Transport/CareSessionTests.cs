using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private const ulong CareActor = (1ul << 49) + 9;
    private const uint MaxPrompt = 16_777_215;
    private static CareRequest TeamCare => new() { Actor = CareActor, Target = 0, Start = 41.625, Action = 4, Detail = 1 };
    private static SnareRequest Answer => new() { Actor = 0, Turn = MaxPrompt, Direction = 4 };

    [Fact]
    public void CareAndDirectionFieldsHaveIndependentBoundaries()
    {
        for (int i = 0; i <= byte.MaxValue; i++)
        {
            byte code = (byte)i;
            var self = new CareRequest { Actor = 0, Target = 0, Action = code };
            Assert.Equal(i is >= 1 and <= 5, self.Valid);
            Assert.Equal(i is 4 or 5, (self with { Detail = 1 }).Valid);
            Assert.Equal(i is 4 or 5, (self with { Target = CareActor }).Valid);
            Assert.Equal(i <= 1, (TeamCare with { Detail = code }).Valid);
            Assert.Equal(i <= 1, (TeamCare with { Action = 5, Detail = code }).Valid);
            Assert.Equal(i is >= 1 and <= 4, (Answer with { Direction = code }).Valid);
        }
        Assert.True((Answer with { Turn = 1 }).Valid);
        Assert.False((Answer with { Turn = 0 }).Valid);
        Assert.False((Answer with { Turn = MaxPrompt + 1 }).Valid);
        Assert.False((Answer with { Turn = uint.MaxValue }).Valid);
        foreach (double time in new[] { -.01, double.NegativeInfinity, double.PositiveInfinity, double.NaN })
            Assert.False((TeamCare with { Start = time }).Valid);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void ClientKeepsTheOriginalCareTargetAndThePromptNumberAcrossTheWire(byte action)
    {
        StartClientRound();
        Session.RequestCare(0, CareActor, 0, 1, 0);
        Session.RequestCare(0, 0, 0, 4, 2);
        Session.RequestSnare(0, 0, 1);
        Session.RequestSnare(0, 1, 5);
        Assert.Empty(Bus.Sent);
        Session.RequestCare(CareActor, 0, TeamCare.Start, action, 1);
        Session.RequestSnare(0, MaxPrompt, 4);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
            Assert.Equal(81u, BitConverter.ToUInt32(packet.Bytes, 0));
        });
        var care = Bus.Sent[0].Bytes;
        Assert.Equal(Size<CareRequest>(), care.Length);
        Assert.Equal(CareActor, BitConverter.ToUInt64(care, At<CareRequest>(nameof(CareRequest.Actor))));
        Assert.Equal(0ul, BitConverter.ToUInt64(care, At<CareRequest>(nameof(CareRequest.Target))));
        Assert.Equal(41.625, BitConverter.ToDouble(care, At<CareRequest>(nameof(CareRequest.Start))));
        Assert.Equal(action, care[At<CareRequest>(nameof(CareRequest.Action))]);
        Assert.Equal(1, care[At<CareRequest>(nameof(CareRequest.Detail))]);
        var direction = Bus.Sent[1].Bytes;
        Assert.Equal(Size<SnareRequest>(), direction.Length);
        Assert.Equal(0ul, BitConverter.ToUInt64(direction, At<SnareRequest>(nameof(SnareRequest.Actor))));
        Assert.Equal(MaxPrompt, BitConverter.ToUInt32(direction, At<SnareRequest>(nameof(SnareRequest.Turn))));
        Assert.Equal(4, direction[At<SnareRequest>(nameof(SnareRequest.Direction))]);
        Bus.Inject(0, care);
        Bus.Inject(0, direction);
        Assert.Empty(TrapSnare.Requests);
        Assert.Empty(CaughtTrap.Answers);
    }

    [Fact]
    public void HostRejectsInvalidStaleAndNonPlayerCareOrDirectionRequests()
    {
        uint epoch = StartHostRound();
        var care = Encode(epoch, TeamCare);
        var direction = Encode(epoch, Answer);
        foreach (var packet in new[] { care, direction })
        {
            Bus.Inject(0, packet);
            Bus.Inject(9, packet);
            Bus.Inject(7, packet, PreviousChannel);
        }
        Bus.Inject(7, Encode(epoch, TeamCare with { Action = 1, Detail = 0 }));
        Bus.Inject(7, Encode(epoch, TeamCare with { Start = double.NaN }));
        Bus.Inject(7, Encode(epoch, TeamCare with { Detail = 2 }));
        Bus.Inject(7, Encode(epoch, Answer with { Turn = MaxPrompt + 1 }));
        Bus.Inject(7, Encode(epoch, Answer with { Direction = 0 }));
        Assert.Empty(TrapSnare.Requests);
        Assert.Empty(CaughtTrap.Answers);
        for (byte action = 1; action <= 5; action++)
            Session.RequestCare(0, 0, 0, action, 0);
        Session.RequestSnare(CareActor, 1, 1);
        Bus.Inject(7, care);
        Bus.Inject(7, Encode(epoch, TeamCare with { Action = 5, Detail = 0 }));
        Bus.Inject(7, direction);
        _net.Disconnect(7);
        Bus.Inject(7, care);
        Bus.Inject(7, direction);
        _net.ConnectedClients.Add(7, new object());
        Session.BeginMatch(true);
        Bus.Inject(7, care);
        Bus.Inject(7, direction);
        Assert.Equal(7, TrapSnare.Requests.Count);
        for (byte action = 1; action <= 5; action++)
            Assert.Equal((0ul, new CareRequest { Action = action }), TrapSnare.Requests[action - 1]);
        Assert.Equal((7ul, TeamCare), TrapSnare.Requests[^2]);
        Assert.Equal((7ul, TeamCare with { Action = 5, Detail = 0 }), TrapSnare.Requests[^1]);
        Assert.Equal(new[] { (0ul, CareActor, 1u, (byte)1), (7ul, 0ul, MaxPrompt, (byte)4) }, CaughtTrap.Answers);
    }

    [Fact]
    public void TaskOnlyRoomsNeverExchangeCareOrSnareMessages()
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, false, TaskOnlyFeatures));
        Session.RequestCare(0, 0, 0, 1, 0);
        Session.RequestSnare(0, 1, 1);
        Bus.Inject(7, Encode(Session.Epoch, TeamCare));
        Bus.Inject(7, Encode(Session.Epoch, Answer));
        Assert.Empty(TrapSnare.Requests);
        Assert.Empty(CaughtTrap.Answers);
        ReconnectAsClient();
        Bus.Inject(0, EncodeTasks(81, Tasks with { Features = TaskOnlyFeatures }));
        Session.RequestCare(0, 0, 0, 1, 0);
        Session.RequestSnare(0, 1, 1);
        Assert.Empty(Bus.Sent);
    }
}
