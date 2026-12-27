using System;
using System.Linq;
using RatLab.Practice;
using Xunit;

namespace RatLab.Tests;

public class TrainingRulesTests
{
    [Fact]
    public void NewRatShortcutsPreserveExistingCourses()
    {
        var keys = TrainingRules.Shortcuts;
        Assert.Equal(Enum.GetValues<Course>().Length, keys.Length);
        Assert.Distinct(keys);
        Assert.Equal('9', keys[(int)Course.Flight - 1]);
        Assert.Equal('0', keys[(int)Course.Spirit - 1]);
        Assert.Equal('K', keys[(int)Course.TwinOvens - 1]);
        Assert.Equal('P', keys[(int)Course.PrepCounter - 1]);
        Assert.Equal('B', keys[(int)Course.Wildcard - 1]);
        Assert.Equal('U', keys[(int)Course.Bowl - 1]);
        Assert.Equal('I', keys[(int)Course.Spring - 1]);
        Assert.DoesNotContain('L', keys);
        foreach (var course in new[] { Course.Wildcard, Course.Bowl, Course.Spring })
        {
            Assert.False(TrainingRules.KitchenCourse(course));
            Assert.False(TrainingRules.ChefCourse(course));
            Assert.False(TrainingRules.InCage(course, 0));
        }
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
