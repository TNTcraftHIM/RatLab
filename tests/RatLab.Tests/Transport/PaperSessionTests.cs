using System;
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
        Assert.True(Session.BeginMatch(true, roles));
        byte[] packet = Encode(Session.Epoch, Pull);
        Bus.Inject(0, packet);
        Bus.Inject(9, packet);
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
        Bus.Inject(0, Snapshot(81, roles ? Match : Tasks));
        Session.RequestPaper(33);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, sent.Id);
        Assert.Equal((byte)Message.Paper, sent.Bytes[4]);
        Assert.Equal(33ul, BitConverter.ToUInt64(sent.Bytes, At<PaperRequest>(nameof(PaperRequest.Actor))));
        Assert.Empty(PaperTask.Pulls);
    }
}
