using System;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private static KickRequest KickStart => new() { Action = 1, Target = DoorActor, X = .36f, Y = -.48f, Z = .8f };
    private static KickCounts KickTotals => new() { Bell = 3, Computer = 1, Paper = 4 };

    private static void RequestKick(KickRequest kick) =>
        Session.RequestKick(kick.Action, kick.Target, new Vector3(kick.X, kick.Y, kick.Z));

    [Fact]
    public void StartingAndFinishingNeedAimButCancellingCarriesNeitherAimNorTarget()
    {
        for (int action = 0; action <= byte.MaxValue; action++)
        {
            Assert.Equal(action is 1 or 3, (KickStart with { Action = (byte)action }).Valid);
            Assert.Equal(action == 2, new KickRequest { Action = (byte)action }.Valid);
        }
        foreach (byte action in new byte[] { 1, 3 })
        {
            // The local paper rack uses target zero but still needs a unit direction.
            var paper = new KickRequest { Action = action, Z = 1f };
            Assert.True(paper.Valid);
            Assert.True((paper with { Z = .9996f }).Valid);
            Assert.True((paper with { Z = 1.0004f }).Valid);
            Assert.False((paper with { Z = .999f }).Valid);
            Assert.False((paper with { Z = 1.001f }).Valid);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyCurrentPlayersCanRequestKicksWithOrWithoutRoles(bool roles)
    {
        ChangeState(GameState.InGame);
        RequestKick(KickStart);
        Assert.True(Session.BeginMatch(true, roles, TaskFeatures.TaskKick));
        uint epoch = Session.Epoch;
        byte[] start = Encode(epoch, KickStart);
        Bus.Inject(0, start);
        Bus.Inject(9, start);
        Bus.Inject(7, start, PreviousChannel);
        Bus.Inject(7, Encode(epoch ^ 1, KickStart));
        Bus.Inject(7, start[..^1]);
        Bus.Inject(7, [.. start, 0]);
        Bus.Inject(7, Encode(epoch, KickTotals));
        foreach (var invalid in new[]
        {
            KickStart with { Action = 4 }, KickStart with { X = float.NaN }, KickStart with { Y = float.PositiveInfinity },
            KickStart with { Action = 3, Z = 0 }, new KickRequest { Action = 2, Target = DoorActor },
            new KickRequest { Action = 2, Z = 1 }
        })
        {
            RequestKick(invalid);
            Bus.Inject(7, Encode(epoch, invalid));
        }
        Assert.Empty(KickAction.Requests);
        Assert.Empty(TaskKick.Received);
        RequestKick(KickStart);
        Bus.Inject(7, start);
        Bus.Inject(7, Encode(epoch, new KickRequest { Action = 2 }));
        Bus.Inject(7, Encode(epoch, new KickRequest { Action = 3, Z = 1f }));
        Session.EndHostMatch();
        Bus.Inject(7, start);
        RequestKick(KickStart);
        var aim = new Vector3(.36f, -.48f, .8f);
        Assert.Equal(new[]
        {
            (0ul, (byte)1, DoorActor, aim), (7ul, (byte)1, DoorActor, aim),
            (7ul, (byte)2, 0ul, default(Vector3)), (7ul, (byte)3, 0ul, new Vector3(0, 0, 1))
        }, KickAction.Requests);
        Assert.Empty(Bus.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KickCountsTravelOnlyToTheSelectedGuestAndExpireWithTheRound(bool roles)
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, roles, TaskFeatures.TaskKick));
        uint epoch = Session.Epoch;
        Session.SendKickCounts(0, 3, 1, 4);
        Session.SendKickCounts(9, 3, 1, 4);
        Session.SendKickCounts(7, 3, 1, 4);
        var counts = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, counts.Id);
        Assert.Equal(TestProtocol.Channel, counts.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, counts.Delivery);
        byte[] expectedCounts = [.. BitConverter.GetBytes(epoch), 23, 3, 1, 4];
        Assert.Equal(expectedCounts, counts.Bytes);
        Assert.Empty(TaskKick.Received);

        ReconnectAsClient();
        Bus.Sent.Clear();
        Bus.Inject(0, counts.Bytes);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Snapshot(epoch, (roles ? Match : Tasks) with { Features = TaskFeatures.TaskKick }));
        Session.SendKickCounts(0, 3, 1, 4);
        Session.SendKickCounts(7, 3, 1, 4);
        Bus.Inject(0, Encode(epoch, KickStart));
        Bus.Inject(9, counts.Bytes);
        Bus.Inject(0, counts.Bytes, PreviousChannel);
        Bus.Inject(0, Encode(epoch ^ 1, KickTotals));
        Bus.Inject(0, counts.Bytes[..^1]);
        Bus.Inject(0, [.. counts.Bytes, 0]);
        Assert.Empty(TaskKick.Received);
        Assert.Empty(KickAction.Requests);
        RequestKick(KickStart with { Z = 0 });
        RequestKick(KickStart);
        var request = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, request.Id);
        Assert.Equal(TestProtocol.Channel, request.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, request.Delivery);
        byte[] expectedRequest =
        [
            .. BitConverter.GetBytes(epoch), 22, 1, .. BitConverter.GetBytes(DoorActor),
            .. BitConverter.GetBytes(.36f), .. BitConverter.GetBytes(-.48f), .. BitConverter.GetBytes(.8f)
        ];
        Assert.Equal(expectedRequest, request.Bytes);
        Bus.Inject(0, counts.Bytes);
        Assert.Equal(((byte)3, (byte)1, (byte)4), Assert.Single(TaskKick.Received));
        ChangeState(GameState.GameEnd);
        Assert.Empty(TaskKick.Received);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OtherFeaturesCannotEnableKickTraffic(bool roles)
    {
        var features = (roles ? TaskFeatures.All : TaskOnlyFeatures) & ~TaskFeatures.TaskKick;
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, roles, features));
        RequestKick(KickStart);
        Bus.Inject(7, Encode(Session.Epoch, KickStart));
        Session.SendKickCounts(7, 3, 1, 4);
        Assert.Empty(KickAction.Requests);
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        Bus.Inject(0, Snapshot(81, (roles ? Match : Tasks) with { Features = features }));
        Assert.Equal(features, Session.Features);
        RequestKick(KickStart);
        Bus.Inject(0, Encode(81, KickTotals));
        Assert.Empty(TaskKick.Received);
        Assert.Empty(Bus.Sent);
    }
}
