using System.Collections.Generic;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class TicketTests
{
    [Fact]
    public void ObjectsAlreadyOnThePaperMustLeaveAndComeBack()
    {
        var ticket = new TicketRules();
        Assert.True(ticket.Place(7, 20, 20));
        var touching = new HashSet<ulong> { 1, 2 };
        ticket.Seed(touching);
        Assert.False(ticket.NewContact(touching, 20.1));
        touching.Remove(1);
        Assert.False(ticket.NewContact(touching, 21));
        touching.Add(1);
        Assert.True(ticket.NewContact(touching, 22));
        Assert.True(ticket.End(7, 20));
        Assert.False(ticket.NewContact(touching, 23));
        Assert.False(ticket.End(7, 20));
        Assert.False(ticket.Place(7, 20, 23));
    }

    [Fact]
    public void OneNewObjectCanReplaceAnotherWithoutChangingTheCount()
    {
        var ticket = new TicketRules();
        Assert.True(ticket.Place(0, 0, 0));
        ticket.Seed(new HashSet<ulong> { 14, 16 });
        Assert.True(ticket.NewContact(new HashSet<ulong> { 14, 17 }, 9.999));
        Assert.False(ticket.End(1, 0));
        Assert.False(ticket.End(0, 1));
        Assert.True(ticket.End(0, 0));
    }

    [Fact]
    public void DeadlineIsExclusiveAndAnEarlierTearCannotRemoveTheNextTicket()
    {
        var ticket = new TicketRules();
        Assert.False(ticket.Place(2, -1, 0));
        Assert.False(ticket.Place(2, 5, 15));
        Assert.True(ticket.Place(2, 6, 6));
        Assert.False(ticket.NewContact(new HashSet<ulong> { 3 }, 16));
        Assert.True(ticket.Expired(16));
        Assert.True(ticket.Place(2, 36, 36));
        Assert.False(ticket.End(2, 6));
        Assert.False(ticket.Place(2, 6, 36));
        Assert.True(ticket.Open);
        Assert.True(new TicketRules().Place(2, 1, 1));
    }

    [Theory]
    [InlineData(0f, 0f, 0f, true)]
    [InlineData(.83f, 0f, .12f, true)]
    [InlineData(.86f, 0f, .15f, false)]
    [InlineData(-.9f, 0f, 0f, false)]
    [InlineData(0f, .15f, 0f, false)]
    [InlineData(0f, -.15f, 0f, false)]
    [InlineData(0f, 0f, -.2f, false)]
    [InlineData(0f, 0f, .2f, false)]
    public void OnlyGroundLevelFootprintsOverlappingThePaperCount(float x, float y, float z, bool expected) =>
        Assert.Equal(expected, TicketRules.Foot(x, y, z, .075f));
}
