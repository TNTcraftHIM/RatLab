using System;
using System.Linq;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private static PaperRequest Pull => new() { Actor = DoorActor };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGuestCanPullPaperWithOrWithoutRoles(bool roles)
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, roles, TaskFeatures.Paper));
        byte[] packet = Encode(Session.Epoch, Pull);
        Bus.Inject(0, packet);
        Bus.Inject(9, packet);
        Bus.Inject(7, packet[..Head]);
        Bus.Inject(7, packet[..^1]);
        Bus.Inject(7, [.. packet, 0]);
        Assert.Empty(PaperTask.Pulls);
        Session.RequestPaper(33);
        Bus.Inject(7, packet);
        Assert.Equal(new[] { (0ul, 33ul), (7ul, DoorActor) }, PaperTask.Pulls);
        Session.EndHostMatch();
        Session.RequestPaper(33);
        Bus.Inject(7, packet);
        Assert.Equal(2, PaperTask.Pulls.Count);
        Assert.DoesNotContain(Bus.Sent, sent => sent.Bytes[4] == (byte)Message.Paper);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGuestAsksOnlyTheHostForPaper(bool roles)
    {
        SetClient();
        ChangeState(GameState.InGame);
        Session.RequestPaper(33);
        Assert.Empty(Bus.Sent);
        Bus.Inject(0, Snapshot(81, (roles ? Match : Tasks) with { Features = TaskFeatures.Paper }));
        Session.RequestPaper(33);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, sent.Id);
        Assert.Equal((byte)Message.Paper, sent.Bytes[4]);
        Assert.Equal(Head + sizeof(ulong), sent.Bytes.Length);
        Assert.Equal(33ul, BitConverter.ToUInt64(sent.Bytes, At<PaperRequest>(nameof(PaperRequest.Actor))));
        Assert.Empty(PaperTask.Pulls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyTheHostCanNotifyGuestsOfAPullWithoutProgressOrAnItem(bool roles)
    {
        ChangeState(GameState.InGame);
        _net.ConnectedClients.Add(9, new object());
        Assert.True(Session.BeginMatch(true, roles, TaskFeatures.Paper));
        uint epoch = Session.Epoch;
        byte[] effect = [.. BitConverter.GetBytes(epoch), (byte)Message.Paper];
        Session.PaperPulled();
        Assert.Equal(new[] { 7ul, 9ul }, Bus.Sent.Select(sent => sent.Id).Order());
        Assert.All(Bus.Sent, sent =>
        {
            Assert.Equal(TestProtocol.Channel, sent.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, sent.Delivery);
            Assert.Equal(effect, sent.Bytes);
        });
        // 房主的纸架自己播过了，通知不再回显。
        Assert.Equal(0, PaperTask.Effects);
        ReconnectAsClient();
        Bus.Sent.Clear();
        Bus.Inject(0, effect);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Snapshot(epoch, (roles ? Match : Tasks) with { Features = TaskFeatures.Paper }));
        Session.PaperPulled();
        Bus.Inject(9, effect);
        Bus.Inject(0, effect, PreviousChannel);
        Bus.Inject(0, [.. BitConverter.GetBytes(epoch ^ 1), (byte)Message.Paper]);
        Bus.Inject(0, [.. effect, 0]);
        Bus.Inject(0, Encode(epoch, Pull));
        Assert.Equal(0, PaperTask.Effects);
        Bus.Inject(0, effect);
        ChangeState(GameState.GameEnd);
        Bus.Inject(0, effect);
        Assert.False(Session.PaperEnabled);
        Assert.Equal(1, PaperTask.Effects);
        Assert.Empty(PaperTask.Pulls);
        Assert.Empty(Bus.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OtherFeaturesCannotEnableTheDispenser(bool roles)
    {
        var features = (roles ? TaskFeatures.All : TaskOnlyFeatures) & ~TaskFeatures.Paper;
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, roles, features));
        uint epoch = Session.Epoch;
        Session.RequestPaper(33);
        Session.PaperPulled();
        Bus.Inject(7, Encode(epoch, Pull));
        Assert.Empty(PaperTask.Pulls);
        ReconnectAsClient();
        Bus.Inject(0, Snapshot(epoch, (roles ? Match : Tasks) with { Features = features }));
        Assert.Equal(epoch, Session.Epoch);
        Session.RequestPaper(33);
        Bus.Inject(0, [.. BitConverter.GetBytes(epoch), (byte)Message.Paper]);
        Assert.Empty(Bus.Sent);
        Assert.Equal(0, PaperTask.Effects);
    }
}
