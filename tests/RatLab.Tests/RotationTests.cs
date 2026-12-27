using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.QoL;
using Xunit;

namespace RatLab.Tests;

public class RotationTests
{
    private static readonly ulong[] Players = { 0, 11, 27, 54 };

    [Fact]
    public void AValidOriginalDrawDoesNotSpendAnotherRandomNumber()
    {
        var rotation = new Rotation();
        rotation.Record(new ulong[] { 0, 27 });
        var chefs = new List<ulong> { 54, 11 };
        rotation.Apply(chefs, Players, true, _ => throw new InvalidOperationException());
        Assert.Equal(new ulong[] { 54, 11 }, chefs);
    }

    [Fact]
    public void ManualSelectionIsUntouchedAndActualChefsCountTowardsLaterDraws()
    {
        var rotation = new Rotation();
        var chefs = new List<ulong> { 27, 0 };
        rotation.Record(chefs);
        rotation.Apply(chefs, Players, false, _ => throw new InvalidOperationException());
        Assert.Equal(new ulong[] { 27, 0 }, chefs);
        rotation.Record(chefs);
        rotation.Apply(chefs, Players, true, _ => 0);
        Assert.Equal(new ulong[] { 11, 54 }, chefs);
    }

    [Fact]
    public void TiesFavorSomeoneWhoSatOutThePreviousRound()
    {
        var rotation = new Rotation();
        rotation.Record(new ulong[] { 11, 54 });
        rotation.Record(new ulong[] { 0, 27 });
        var chefs = new List<ulong> { 0, 27 };
        rotation.Apply(chefs, Players, true, n => n - 1);
        Assert.Equal(new ulong[] { 54, 11 }, chefs);
    }

    [Fact]
    public void FewestTurnsTakesPriorityOverAvoidingARepeat()
    {
        var rotation = new Rotation();
        rotation.Record(new ulong[] { 0 });
        rotation.Record(new ulong[] { 0 });
        rotation.Record(new ulong[] { 11 });
        var chefs = new List<ulong> { 0 };
        rotation.Apply(chefs, new ulong[] { 0, 11 }, true, _ => 0);
        Assert.Equal(11UL, Assert.Single(chefs));
    }

    [Fact]
    public void NewPlayersStartAtZeroAndOnlyConnectedPlayersCanBePicked()
    {
        var rotation = new Rotation();
        rotation.Record(new ulong[] { 0, 27 });
        var chefs = new List<ulong> { 0, 27 };
        rotation.Apply(chefs, new ulong[] { 0, 27, 90 }, true, _ => 0);
        Assert.Equal(new ulong[] { 90, 27 }, chefs);
    }

    [Fact]
    public void EmptyDrawAndRoomResetDoNotCreateOrReplaceSeats()
    {
        var rotation = new Rotation();
        rotation.Record(new ulong[] { 0 });
        var chefs = new List<ulong>();
        rotation.Apply(chefs, Players, true, _ => 0);
        Assert.Empty(chefs);

        rotation.Clear();
        chefs.Add(0);
        rotation.Apply(chefs, Players, true, _ => throw new InvalidOperationException());
        Assert.Equal(0UL, Assert.Single(chefs));
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(7, 4)]
    [InlineData(16, 15)]
    public void AFixedRosterSharesEverySeatEvenIfTheGameRepeatsItsDraw(int size, int seats)
    {
        var players = Enumerable.Range(0, size).Select(n => (ulong)n).ToArray();
        var counts = new int[size];
        var rotation = new Rotation();
        for (int round = 0; round < 3 * size; round++)
        {
            var chefs = players.Take(seats).ToList();
            rotation.Apply(chefs, players, true, _ => 0);
            Assert.Equal(seats, chefs.Count);
            Assert.Equal(seats, chefs.Distinct().Count());
            foreach (ulong chef in chefs)
                counts[chef]++;
            Assert.InRange(counts.Max() - counts.Min(), 0, 1);
            rotation.Record(chefs);
        }
    }
}
