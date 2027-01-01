using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private const ulong HeldTool = (1ul << 61) + 37;
    private static KitchenRequest Flour => new() { Action = 1, Actor = DoorActor, Target = 3, Held = HeldTool };
    private static KitchenRequest Napkin => new() { Action = 2, Actor = DoorActor, Target = (1ul << 56) + 9, Held = HeldTool };

    [Fact]
    public void KitchenActionsDistinguishBagIndicesFromNetworkIds()
    {
        for (int action = 0; action <= byte.MaxValue; action++)
            Assert.Equal(action is 1 or 2, (Flour with { Action = (byte)action }).Valid);
        for (ulong index = 0; index < 4; index++)
            Assert.True((Flour with { Target = index }).Valid);
        Assert.False((Flour with { Target = 4 }).Valid);
        Assert.False((Flour with { Target = 1ul << 32 }).Valid);
        Assert.True((Napkin with { Target = 0 }).Valid);
        Assert.True((Napkin with { Target = ulong.MaxValue }).Valid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KitchenRequestsReachOnlyTheActiveHostAndKeepTheRealSender(bool roles)
    {
        ChangeState(GameState.InGame);
        Session.RequestKitchen(1, 33, 0, 44);
        Assert.True(Session.BeginMatch(true, roles));
        uint epoch = Session.Epoch;
        foreach (var request in new[] { Flour, Napkin })
        {
            byte[] packet = Encode(epoch, request);
            Bus.Inject(0, packet);
            Bus.Inject(9, packet);
            Bus.Inject(7, packet, PreviousChannel);
            Bus.Inject(7, Encode(epoch ^ 1, request));
            Bus.Inject(7, packet[..^1]);
            Bus.Inject(7, [.. packet, 0]);
        }
        Bus.Inject(7, Encode(epoch, Flour with { Action = 3 }));
        Bus.Inject(7, Encode(epoch, Flour with { Target = 4 }));
        Bus.Inject(7, Encode(epoch, Flour with { Target = 1ul << 32 }));
        Session.RequestKitchen(1, 33, 4, 44);
        Assert.Empty(FlourTask.Requests);
        Assert.Empty(NapkinTask.Requests);

        Session.RequestKitchen(1, 33, 0, 44);
        Session.RequestKitchen(2, 33, 0, 44);
        Bus.Inject(7, Encode(epoch, Flour));
        Bus.Inject(7, Encode(epoch, Napkin));
        Session.EndHostMatch();
        Session.RequestKitchen(2, 33, 0, 44);
        Bus.Inject(7, Encode(epoch, Flour));
        Assert.Equal(new[] { (0ul, 33ul, 0, 44ul), (7ul, DoorActor, 3, HeldTool) }, FlourTask.Requests);
        Assert.Equal(new[] { (0ul, 33ul, 0ul, 44ul), (7ul, DoorActor, Napkin.Target, HeldTool) }, NapkinTask.Requests);
        Assert.Empty(Bus.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GuestsSendTheBodyTargetAndHeldObjectOnlyToTheHost(bool roles)
    {
        SetClient();
        ChangeState(GameState.InGame);
        Session.RequestKitchen(1, DoorActor, 3, HeldTool);
        Bus.Inject(0, Snapshot(81, roles ? Match : Tasks));
        Session.RequestKitchen(1, DoorActor, 4, HeldTool);
        Session.RequestKitchen(0, DoorActor, 0, HeldTool);
        Assert.Empty(Bus.Sent);
        foreach (var request in new[] { Flour, Napkin })
        {
            Session.RequestKitchen(request.Action, request.Actor, request.Target, request.Held);
            var sent = Assert.Single(Bus.Sent);
            Assert.Equal(NetworkManager.ServerClientId, sent.Id);
            Assert.Equal(TestProtocol.Channel, sent.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, sent.Delivery);
            byte[] expected =
            [
                .. BitConverter.GetBytes(81u), 24, request.Action, .. BitConverter.GetBytes(DoorActor),
                .. BitConverter.GetBytes(request.Target), .. BitConverter.GetBytes(HeldTool)
            ];
            Assert.Equal(expected, sent.Bytes);
            Bus.Inject(0, sent.Bytes);
            Bus.Sent.Clear();
        }
        Assert.Empty(FlourTask.Requests);
        Assert.Empty(NapkinTask.Requests);
    }
}
