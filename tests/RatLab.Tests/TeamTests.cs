using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.Multiplayer;
using Xunit;

namespace RatLab.Tests;

public class TeamTests
{
    [Fact]
    public void DefaultsGiveTheHostOneChefAndSixteenSeats()
    {
        Assert.Equal(16, Teams.DefaultSeats);
        Assert.Equal(1, Teams.DefaultChefs);
    }

    [Theory]
    [InlineData(8, 7, 8)]
    [InlineData(4, 9, 9)]
    [InlineData(0, 0, 2)]
    public void ShrinkingRespectsBothCounts(int direct, int lobby, int expected)
    {
        Assert.Equal(expected, Teams.MinimumSeats(direct, lobby));
    }

    [Fact]
    public void AnEmptyBaseSelectionStaysEmpty()
    {
        var chefs = new List<ulong>();
        Teams.Fill(chefs, new ulong[] { 0, 1, 2 }, 2, _ => throw new InvalidOperationException());
        Assert.Empty(chefs);
    }

    [Fact]
    public void EveryRoomSizeRetainsTheFirstChefAndAtLeastOneRat()
    {
        var random = new Random(42);
        for (int size = 2; size <= Teams.MaxSeats; size++)
        {
            ulong[] players = Enumerable.Range(0, size).Select(i => (ulong)i * 7).ToArray();
            foreach (ulong first in players)
            {
                for (int requested = 1; requested < Teams.MaxSeats; requested++)
                {
                    var selected = new List<ulong> { first };
                    Teams.Fill(selected, players, requested, random.Next);
                    Assert.Equal(first, selected[0]);
                    Assert.Equal(Math.Min(requested, size - 1), selected.Count);
                    Assert.Equal(selected.Count, selected.Distinct().Count());
                    Assert.Empty(selected.Except(players));
                }
            }
        }
    }
}
