using System;
using System.Linq;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private static KickRequest KickAttempt => new() { Previous = 2, Target = DoorActor, X = .36f, Y = -.48f, Z = .8f };
    private static KickCounts KickTotals => new() { Bell = 3, Computer = 1, Paper = 4 };
    private static byte[] SoundPacket(uint epoch, ulong target) =>
        [.. BitConverter.GetBytes(epoch), 25, .. BitConverter.GetBytes(target)];

    private static void RequestKick(KickRequest kick) =>
        Session.RequestKick(kick.Previous, kick.Target, new Vector3(kick.X, kick.Y, kick.Z));

    [Fact]
    public void EveryPreviousCountRequiresAUnitDirectionIncludingTheLocalPaperRack()
    {
        for (int previous = 0; previous <= byte.MaxValue; previous++)
        {
            Assert.True((KickAttempt with { Previous = (byte)previous }).Valid);
            Assert.False(new KickRequest { Previous = (byte)previous }.Valid);
        }
        var paper = new KickRequest { Z = 1f };
        Assert.True(paper.Valid);
        Assert.True((paper with { Z = .9996f }).Valid);
        Assert.True((paper with { Z = 1.0004f }).Valid);
        Assert.False((paper with { Z = .999f }).Valid);
        Assert.False((paper with { Z = 1.001f }).Valid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyCurrentPlayersCanRequestKicksWithOrWithoutRoles(bool roles)
    {
        ChangeState(GameState.InGame);
        RequestKick(KickAttempt);
        Assert.True(Session.BeginMatch(true, roles, TaskFeatures.TaskKick));
        uint epoch = Session.Epoch;
        byte[] packet = Encode(epoch, KickAttempt);
        Bus.Inject(0, packet);
        Bus.Inject(9, packet);
        Bus.Inject(7, packet, PreviousChannel);
        Bus.Inject(7, Encode(epoch ^ 1, KickAttempt));
        Bus.Inject(7, packet[..^1]);
        Bus.Inject(7, [.. packet, 0]);
        Bus.Inject(7, Encode(epoch, KickTotals));
        foreach (var invalid in new[]
        {
            KickAttempt with { X = float.NaN }, KickAttempt with { Y = float.PositiveInfinity },
            KickAttempt with { Z = 0 }, KickAttempt with { Z = 1 }, new KickRequest { Previous = 2 }
        })
        {
            RequestKick(invalid);
            Bus.Inject(7, Encode(epoch, invalid));
        }
        Assert.Empty(KickAction.Requests);
        Assert.Empty(TaskKick.Received);
        RequestKick(KickAttempt with { Previous = 0 });
        // 传输层保留此前成功次数，是否重放由房主按任务的实际次数判断。
        Bus.Inject(7, packet);
        Bus.Inject(7, packet);
        Bus.Inject(7, Encode(epoch, new KickRequest { Previous = byte.MaxValue, Z = 1f }));
        Session.EndHostMatch();
        Bus.Inject(7, packet);
        RequestKick(KickAttempt);
        var aim = new Vector3(.36f, -.48f, .8f);
        Assert.Equal(new[]
        {
            (0ul, (byte)0, DoorActor, aim), (7ul, (byte)2, DoorActor, aim),
            (7ul, (byte)2, DoorActor, aim), (7ul, byte.MaxValue, 0ul, new Vector3(0, 0, 1))
        }, KickAction.Requests);
        Assert.Empty(Bus.Sent);
        Assert.Empty(KickSound.Played);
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
        Bus.Inject(0, Encode(epoch, KickAttempt));
        Bus.Inject(9, counts.Bytes);
        Bus.Inject(0, counts.Bytes, PreviousChannel);
        Bus.Inject(0, Encode(epoch ^ 1, KickTotals));
        Bus.Inject(0, counts.Bytes[..^1]);
        Bus.Inject(0, [.. counts.Bytes, 0]);
        Assert.Empty(TaskKick.Received);
        Assert.Empty(KickAction.Requests);
        RequestKick(KickAttempt with { Z = 0 });
        RequestKick(KickAttempt);
        var request = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, request.Id);
        Assert.Equal(TestProtocol.Channel, request.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, request.Delivery);
        byte[] expectedRequest =
        [
            .. BitConverter.GetBytes(epoch), 22, 2, .. BitConverter.GetBytes(DoorActor),
            .. BitConverter.GetBytes(.36f), .. BitConverter.GetBytes(-.48f), .. BitConverter.GetBytes(.8f)
        ];
        Assert.Equal(expectedRequest, request.Bytes);
        Bus.Inject(0, counts.Bytes);
        Assert.Equal(((byte)3, (byte)1, (byte)4), Assert.Single(TaskKick.Received));
        Assert.Empty(KickSound.Played);
        ChangeState(GameState.GameEnd);
        Assert.Empty(TaskKick.Received);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyTheHostPlaysAndBroadcastsEachSuccessfulTaskSound(bool roles)
    {
        ChangeState(GameState.InGame);
        _net.ConnectedClients.Add(9, new object());
        Session.SabotageSound(DoorActor);
        Assert.True(Session.BeginMatch(true, roles, TaskFeatures.TaskKick));
        uint epoch = Session.Epoch;
        Bus.Inject(7, SoundPacket(epoch, DoorActor));
        Assert.Empty(KickSound.Played);
        Assert.Empty(Bus.Sent);

        // 纸架用 0，联网机关传完整编号。房主本机直接播，每名远端各收一份。
        Session.SabotageSound(0);
        Session.SabotageSound(DoorActor);
        Assert.Equal(new[] { 0ul, DoorActor }, KickSound.Played);
        Assert.Equal(new[] { 7ul, 7ul, 9ul, 9ul }, Bus.Sent.Select(sent => sent.Id).Order());
        foreach (ulong id in new[] { 7ul, 9ul })
            Assert.Collection(Bus.Sent.Where(sent => sent.Id == id),
                sent => Assert.Equal(SoundPacket(epoch, 0), sent.Bytes),
                sent => Assert.Equal(SoundPacket(epoch, DoorActor), sent.Bytes));
        Assert.All(Bus.Sent, sent =>
        {
            Assert.Equal(TestProtocol.Channel, sent.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, sent.Delivery);
        });

        var packets = Bus.Sent.Where(sent => sent.Id == 7).Select(sent => sent.Bytes).ToArray();
        ReconnectAsClient();
        Bus.Sent.Clear();
        KickSound.Played.Clear();
        Bus.Inject(0, packets[0]);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Snapshot(epoch, (roles ? Match : Tasks) with { Features = TaskFeatures.TaskKick }));
        Session.SabotageSound(DoorActor);
        Bus.Inject(9, packets[1]);
        Bus.Inject(0, packets[1], PreviousChannel);
        Bus.Inject(0, SoundPacket(epoch ^ 1, DoorActor));
        Bus.Inject(0, packets[1][..^1]);
        Bus.Inject(0, [.. packets[1], 0]);
        Assert.Empty(KickSound.Played);
        Bus.Inject(0, packets[0]);
        Bus.Inject(0, packets[1]);
        Assert.Empty(TaskKick.Received);
        ChangeState(GameState.GameEnd);
        Bus.Inject(0, packets[1]);
        Assert.Equal(new[] { 0ul, DoorActor }, KickSound.Played);
        Assert.Empty(KickAction.Requests);
        Assert.Empty(Bus.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OtherFeaturesCannotEnableKickTraffic(bool roles)
    {
        var features = (roles ? TaskFeatures.All : TaskOnlyFeatures) & ~TaskFeatures.TaskKick;
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, roles, features));
        RequestKick(KickAttempt);
        Bus.Inject(7, Encode(Session.Epoch, KickAttempt));
        Session.SendKickCounts(7, 3, 1, 4);
        Session.SabotageSound(DoorActor);
        Assert.Empty(KickAction.Requests);
        Assert.Empty(KickSound.Played);
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        Bus.Inject(0, Snapshot(81, (roles ? Match : Tasks) with { Features = features }));
        Assert.Equal(features, Session.Features);
        RequestKick(KickAttempt);
        Bus.Inject(0, Encode(81, KickTotals));
        Bus.Inject(0, SoundPacket(81, DoorActor));
        Assert.Empty(TaskKick.Received);
        Assert.Empty(KickSound.Played);
        Assert.Empty(Bus.Sent);
    }
}
