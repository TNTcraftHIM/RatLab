using System;
using System.Linq;
using RatLab.Practice;
using Xunit;

namespace RatLab.Tests;

public class TrainingRulesTests
{
    [Fact]
    public void WildcardAppendsBWithoutMovingFlightSpiritOrKitchen()
    {
        var keys = TrainingRules.Shortcuts;
        Assert.Equal(Enum.GetValues<Course>().Length, keys.Length);
        Assert.Distinct(keys);
        Assert.Equal('9', keys[(int)Course.Flight - 1]);
        Assert.Equal('0', keys[(int)Course.Spirit - 1]);
        Assert.Equal('K', keys[(int)Course.TwinOvens - 1]);
        Assert.Equal('P', keys[(int)Course.PrepCounter - 1]);
        Assert.Equal('B', keys[(int)Course.Wildcard - 1]);
        Assert.DoesNotContain('L', keys);
        Assert.False(TrainingRules.KitchenCourse(Course.Wildcard));
        Assert.False(TrainingRules.ChefCourse(Course.Wildcard));
        Assert.False(TrainingRules.InCage(Course.Wildcard, 0));
    }

    [Fact]
    public void KitchenMenuKeepsTheTwoOvenAndCounterShortcutsAdjacent()
    {
        var kitchen = Enum.GetValues<Course>().Where(TrainingRules.KitchenCourse).ToArray();
        Assert.Equal(new[] { Course.TwinOvens, Course.PrepCounter }, kitchen);
        Assert.Equal((int)Course.TwinOvens + 1, (int)Course.PrepCounter);
        Assert.False(TrainingRules.ChefCourse(Course.TwinOvens));
        Assert.True(TrainingRules.ChefCourse(Course.PrepCounter));
    }
}
