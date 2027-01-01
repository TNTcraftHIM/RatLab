using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class EscapeLuckTests
{
    [Fact]
    public void OneInAThousandTugsReleasesTheRat() => CheckTickets(1000, EscapeLuck.Hand);

    [Fact]
    public void OneInTwoThousandCageChecksReleasesTheRat() => CheckTickets(2000, EscapeLuck.Cage);

    private static void CheckTickets(int count, Func<Func<int, int, int>, bool> draw)
    {
        int wins = 0;
        for (int ticket = 0; ticket < count; ticket++)
        {
            int calls = 0;
            if (draw((low, high) =>
            {
                Assert.Equal(0, low);
                Assert.Equal(count, high);
                calls++;
                return ticket;
            }))
                wins++;
            Assert.Equal(1, calls);
        }
        Assert.Equal(1, wins);
    }
}
