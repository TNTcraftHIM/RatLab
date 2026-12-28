using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public sealed class TaskProgressTests
{
    [Fact]
    public void AllValidTriplesRoundTripWithoutTouchingTheReservedByte()
    {
        int count = 0;
        foreach (int ovens in new[] { 0, 1, 2, 3, 4, 9 })
            foreach (int toilets in new[] { 0, 5, 6, 7, 8 })
                for (int doors = 0; doors <= 30; doors++)
                {
                    if (doors is >= 4 and <= 7)
                        continue;
                    int packed = TaskProgress.Pack(ovens, toilets, doors);
                    Assert.Equal(ovens | toilets << 8 | doors << 16, packed);
                    Assert.True(TaskProgress.Valid(packed));
                    Assert.Equal(ovens, TaskProgress.Ovens(packed));
                    Assert.Equal(toilets, TaskProgress.Toilets(packed));
                    Assert.Equal(doors, TaskProgress.Doors(packed));
                    count++;
                }
        Assert.Equal(810, count);
    }

    [Fact]
    public void EachByteRejectsItsReservedCodesEvenWithOtherTasksActive()
    {
        for (int n = 0; n <= byte.MaxValue; n++)
        {
            Assert.Equal(n <= 4 || n == 9, TaskProgress.Valid(n | 8 << 8 | 30 << 16));
            Assert.Equal(n == 0 || n is >= 5 and <= 8, TaskProgress.Valid(9 | n << 8 | 30 << 16));
            Assert.Equal(n <= 3 || n is >= 8 and <= 30, TaskProgress.Valid(9 | 8 << 8 | n << 16));
            Assert.Equal(n == 0, TaskProgress.Valid(9 | 8 << 8 | 30 << 16 | n << 24));
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void AnInvalidInputCannotCarryIntoAnotherTask(int n)
    {
        Assert.Throws<ArgumentOutOfRangeException>("ovens", () => TaskProgress.Pack(n, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>("toilets", () => TaskProgress.Pack(0, n, 0));
        Assert.Throws<ArgumentOutOfRangeException>("doors", () => TaskProgress.Pack(0, 0, n));
    }
}
