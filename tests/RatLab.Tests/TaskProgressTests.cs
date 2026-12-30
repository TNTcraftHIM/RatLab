using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public sealed class TaskProgressTests
{
    [Fact]
    public void AllValidTriplesRoundTripWithNoPour()
    {
        int count = 0;
        foreach (int ovens in new[] { 0, 1, 2, 3, 4, 9 })
            for (int toilets = 0; toilets <= 25; toilets++)
                for (int doors = 0; doors <= 90; doors++)
                {
                    if (doors is >= 4 and <= 7)
                        continue;
                    int packed = TaskProgress.Pack(ovens, toilets, doors);
                    Assert.Equal(ovens | toilets << 8 | doors << 16, packed);
                    Assert.True(TaskProgress.Valid(packed));
                    Assert.Equal(ovens, TaskProgress.Ovens(packed));
                    Assert.Equal(0, TaskProgress.Relight(packed));
                    Assert.Equal(toilets, TaskProgress.Toilets(packed));
                    Assert.Equal(doors, TaskProgress.Doors(packed));
                    Assert.Equal(0, TaskProgress.Pour(packed));
                    count++;
                }
        Assert.Equal(13572, count);
    }

    [Fact]
    public void DoorCountdownCoversEightSecondsWithAnotherTaskInProgress()
    {
        Assert.Equal(8, TaskProgress.DoorSeconds);
        Assert.Equal(90, TaskProgress.DoorMax);
        for (int tenths = 1; tenths <= 80; tenths++)
        {
            int packed = TaskProgress.Pack(9, 25, 10 + tenths, 85);
            Assert.Equal(tenths, TaskProgress.Doors(packed) - 10);
            Assert.Equal(85, TaskProgress.Pour(packed));
        }
    }

    [Fact]
    public void RevealedToiletsEncodeBothCountsWithoutAliasingHiddenOrFinished()
    {
        Assert.Equal(4, TaskProgress.PerToilet);
        Assert.Equal(25, TaskProgress.ToiletsDone);
        Assert.Equal(0, TaskProgress.Toilets(TaskProgress.Pack(9, 0, 90)));
        for (int female = 0; female <= 4; female++)
            for (int male = 0; male <= 4; male++)
            {
                int status = TaskProgress.ToiletCode(male, female);
                Assert.Equal(1 + male + 5 * female, status);
                Assert.Equal(male, TaskProgress.Male(status));
                Assert.Equal(female, TaskProgress.Female(status));
                Assert.Equal(male == 4 && female == 4, status == TaskProgress.ToiletsDone);
            }
    }

    [Fact]
    public void OvenAndRelightShareOnlyTheFirstByte()
    {
        for (int code = 0; code <= byte.MaxValue; code++)
        {
            int ovens = code & 15;
            int relight = code >> 4;
            int packed = code | 25 << 8 | 90 << 16 | 117 << 24;
            Assert.Equal(ovens, TaskProgress.Ovens(packed));
            Assert.Equal(relight, TaskProgress.Relight(packed));
            bool valid = (ovens <= 4 || ovens == 9) && relight <= 4;
            Assert.Equal(valid, TaskProgress.Valid(packed));
            if (valid)
            {
                Assert.Equal(packed, TaskProgress.Pack(ovens, 25, 90, 117, relight));
                Assert.Equal(25, TaskProgress.Toilets(packed));
                Assert.Equal(90, TaskProgress.Doors(packed));
                Assert.Equal(117, TaskProgress.Pour(packed));
            }
            if (code > 4)
                Assert.Throws<ArgumentOutOfRangeException>("relight", () => TaskProgress.Pack(9, 25, 90, 117, code));
            if (code > 4 && code != 9)
                Assert.Throws<ArgumentOutOfRangeException>("ovens", () => TaskProgress.Pack(code, 25, 90, 117, 4));
        }
    }

    [Fact]
    public void EachByteRejectsItsReservedCodesEvenWithOtherTasksActive()
    {
        for (int n = 0; n <= byte.MaxValue; n++)
        {
            Assert.Equal(n <= 25, TaskProgress.Valid(9 | n << 8 | 90 << 16));
            Assert.Equal(n <= 3 || n is >= 8 and <= 90, TaskProgress.Valid(9 | 25 << 8 | n << 16));
            int combined = 9 | 25 << 8 | 90 << 16 | n << 24;
            Assert.Equal(n <= 117, TaskProgress.Valid(combined));
            if (n <= 117)
            {
                Assert.Equal(combined, TaskProgress.Pack(9, 25, 90, n));
                Assert.Equal(n, TaskProgress.Pour(combined));
                Assert.Equal(90, TaskProgress.Doors(combined));
                Assert.Equal(25, TaskProgress.Toilets(combined));
                Assert.Equal(9, TaskProgress.Ovens(combined));
                Assert.Equal(0, TaskProgress.Relight(combined));
            }
            else
                Assert.Throws<ArgumentOutOfRangeException>("pour", () => TaskProgress.Pack(9, 25, 90, n));
            if (n > 25)
                Assert.Throws<ArgumentOutOfRangeException>("toilets", () => TaskProgress.Pack(9, n, 90));
            if (n is >= 4 and <= 7 or > 90)
                Assert.Throws<ArgumentOutOfRangeException>("doors", () => TaskProgress.Pack(9, 25, n));
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5)]
    [InlineData(255)]
    [InlineData(int.MaxValue)]
    public void OutOfRangeCountsCannotSpillIntoAnotherSide(int n)
    {
        Assert.Throws<ArgumentOutOfRangeException>("male", () => TaskProgress.ToiletCode(n, 0));
        Assert.Throws<ArgumentOutOfRangeException>("female", () => TaskProgress.ToiletCode(0, n));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(26)]
    [InlineData(255)]
    [InlineData(-1)]
    public void HiddenOrReservedStatusesNeverRevealProgress(int status)
    {
        Assert.Equal(0, TaskProgress.Male(status));
        Assert.Equal(0, TaskProgress.Female(status));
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
        Assert.Throws<ArgumentOutOfRangeException>("pour", () => TaskProgress.Pack(0, 0, 0, n));
        Assert.Throws<ArgumentOutOfRangeException>("relight", () => TaskProgress.Pack(0, 0, 0, relight: n));
    }
}
