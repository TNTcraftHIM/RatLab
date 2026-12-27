using System;
using System.Linq;
using RatLab.QoL;
using Xunit;

namespace RatLab.Tests;

public class RotationTests
{
    private static readonly ulong[] Players = { 0, 11, 27, 54 };

    private static int NoDraw(int count) => throw new InvalidOperationException("Unexpected extra draw.");

    [Fact]
    public void AValidOriginalDrawDoesNotSpendAnotherRandomNumber()
    {
        var rotation = new Rotation();
        Assert.Equal(0UL, rotation.Choose(0, Players, NoDraw));
        rotation.Record(0);
        Assert.Equal(54UL, rotation.Choose(54, Players, NoDraw));
    }

    [Fact]
    public void OnlyTheChefWhoActuallyPlayedCountsTowardsTheNextDraw()
    {
        var rotation = new Rotation();
        rotation.Record(27);
        Assert.Equal(0UL, rotation.Choose(27, Players, _ => 0));
        rotation.Record(11);
        Assert.Equal(0UL, rotation.Choose(0, Players, NoDraw));
        Assert.Equal(54UL, rotation.Choose(11, Players, n => n - 1));
    }

    [Fact]
    public void TiesFavorSomeoneWhoSatOutThePreviousRound()
    {
        var rotation = new Rotation();
        foreach (ulong player in Players)
            rotation.Record(player);
        Assert.Equal(27UL, rotation.Choose(54, Players, n => n - 1));
        Assert.Equal(0UL, rotation.Choose(0, Players, NoDraw));
    }

    [Fact]
    public void FewestTurnsTakesPriorityOverAvoidingARepeat()
    {
        var rotation = new Rotation();
        rotation.Record(0);
        rotation.Record(0);
        rotation.Record(11);
        Assert.Equal(11UL, rotation.Choose(0, new ulong[] { 0, 11 }, NoDraw));
    }

    [Fact]
    public void NewPlayersStartAtZeroAndOnlyConnectedPlayersCanBePicked()
    {
        var rotation = new Rotation();
        rotation.Record(0);
        rotation.Record(27);
        var connected = new ulong[] { 0, 27, 90 };
        Assert.Equal(90UL, rotation.Choose(0, connected, NoDraw));
        Assert.Equal(90UL, rotation.Choose(54, connected, NoDraw));
    }

    [Fact]
    public void AnEmptyRosterOrNewRoomPreservesTheOriginalDraw()
    {
        var rotation = new Rotation();
        rotation.Record(0);
        Assert.Equal(0UL, rotation.Choose(0, Array.Empty<ulong>(), NoDraw));

        rotation.Clear();
        Assert.Equal(0UL, rotation.Choose(0, Players, NoDraw));
    }

    [Fact]
    public void EveryRoomSizeSharesTurnsEvenIfTheGameAlwaysDrawsTheHost()
    {
        for (int size = Teams.MinSeats; size <= Teams.MaxSeats; size++)
        {
            var players = Enumerable.Range(0, size).Select(n => (ulong)n).ToArray();
            var counts = new int[size];
            var rotation = new Rotation();
            ulong? previous = null;
            for (int round = 0; round < 3 * size; round++)
            {
                ulong chef = rotation.Choose(0, players, _ => 0);
                Assert.NotEqual(previous, chef);
                counts[chef]++;
                Assert.InRange(counts.Max() - counts.Min(), 0, 1);
                rotation.Record(chef);
                previous = chef;
            }
        }
    }
}
