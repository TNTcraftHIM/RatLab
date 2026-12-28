using System;
using System.Linq;
using RatLab.Advanced;
using RatLab.Practice;
using Xunit;

namespace RatLab.Tests;

public class TrainingRulesTests
{
    [Theory]
    [InlineData("-ratlab-candles", "Candles")]
    [InlineData("-ratlab-coffee-return", "CoffeeReturn")]
    [InlineData("-ratlab-last-call", "LastCall")]
    public void DedicatedTaskAndVerificationFlagsStaySeparate(string flag, string name)
    {
        var expected = Enum.Parse<TaskLesson>(name);
        Assert.Equal(expected, TrainingRules.SelectTask(new[] { "-ratlab-practice", flag }));
        Assert.Equal(expected, TrainingRules.SelectTask(new[] { flag + "-check", "-ratlab-verify" }));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { "-ratlab-verify", flag }));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { flag + "-check" }));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { "-ratlab-template", "TwinLocks", flag }));
    }

    [Fact]
    public void ConflictingFlagsCannotRegisterTwoTaskLessons()
    {
        string[] flags = { "-ratlab-last-call", "-ratlab-coffee-return", "-ratlab-candles" };
        Assert.Equal(TaskLesson.Candles, TrainingRules.SelectTask(flags));
        Assert.Equal(TaskLesson.Candles, TrainingRules.SelectTask(flags.Reverse().ToArray()));
        Assert.Equal(TaskLesson.CoffeeReturn, TrainingRules.SelectTask(flags[..2]));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { "-ratlab-practice", "-ratlab-coffee-check" }));
    }

    [Fact]
    public void NewRatShortcutsPreserveExistingCourses()
    {
        var keys = TrainingRules.Shortcuts;
        Assert.Equal(Enum.GetValues<Course>().Length, keys.Length);
        Assert.Distinct(keys);
        Assert.StartsWith("1234567890-=XJKPBUIN", keys);
        Assert.Equal('6', keys[(int)Course.Listening - 1]);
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
    public void NewLessonsLeaveNativeActionsAndPracticeControlsAvailable()
    {
        var keys = TrainingRules.Shortcuts;
        Assert.Equal('O', keys[(int)Course.Strongman - 1]);
        Assert.Equal('M', keys[(int)Course.Traps - 1]);
        Assert.Equal(',', keys[(int)Course.Computer - 1]);
        Assert.Equal('.', keys[(int)Course.Toilets - 1]);
        Assert.Equal('/', keys[(int)Course.Branch - 1]);
        Assert.Equal('[', keys[(int)Course.Tubes - 1]);
        Assert.Equal(']', keys[(int)Course.Annex - 1]);
        Assert.Empty(keys.Intersect("WASDFEQCZVHGRTY"));
        foreach (var course in new[] { Course.Strongman, Course.Traps, Course.Computer, Course.Toilets, Course.Branch, Course.Tubes, Course.Annex })
        {
            Assert.Equal(course == Course.Traps, TrainingRules.ChefCourse(course));
            Assert.False(TrainingRules.KitchenCourse(course));
            Assert.False(TrainingRules.PuppetCourse(course));
            for (int index = 0; index < 4; index++)
                Assert.False(TrainingRules.InCage(course, index));
        }
    }

    [Fact]
    public void PuppetCoursesStartWithTwoFreeRatsBeforePreparingTheTarget()
    {
        var courses = Enum.GetValues<Course>().Where(TrainingRules.PuppetCourse).ToArray();
        Assert.Equal(new[] { Course.PuppetAlly, Course.PuppetCorpse }, courses);
        Assert.Equal('U', TrainingRules.Shortcuts[(int)Course.PuppetAlly - 1]);
        Assert.Equal('I', TrainingRules.Shortcuts[(int)Course.PuppetCorpse - 1]);
        foreach (var course in courses)
        {
            Assert.False(TrainingRules.KitchenCourse(course));
            Assert.False(TrainingRules.ChefCourse(course));
            Assert.False(TrainingRules.InCage(course, 0));
            Assert.False(TrainingRules.InCage(course, 1));
        }
    }

    [Fact]
    public void CloakObserverStartsAsAFreeRatAndTheChefCanCycleThroughAllStyles()
    {
        Assert.Equal('N', TrainingRules.Shortcuts[(int)Course.Cloak - 1]);
        Assert.False(TrainingRules.ChefCourse(Course.Cloak));
        Assert.False(TrainingRules.InCage(Course.Cloak, 0));
        Assert.True(TrainingRules.ChefCourse(Course.Listening));
        var style = ChefStyle.Listen;
        foreach (var next in new[] { ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Shepherd,
                     ChefStyle.Bowler, ChefStyle.Hunter, ChefStyle.Listen })
        {
            style = TrainingRules.NextStyle(style);
            Assert.Equal(next, style);
        }
    }

    [Fact]
    public void HunterAssistsAreOnlyActiveInTheThreeChefDrills()
    {
        foreach (var style in Enum.GetValues<ChefStyle>())
        {
            var courses = Enum.GetValues<Course>().Where(course => TrainingRules.HunterCourse(course, style)).ToArray();
            if (style is ChefStyle.Bowler or ChefStyle.Shepherd or ChefStyle.Hunter)
                Assert.Equal(new[] { Course.Listening }, courses);
            else
                Assert.Empty(courses);
        }
        Assert.Equal(PracticeBall.Corpse, TrainingRules.NextBall(PracticeBall.Live));
        Assert.Equal(PracticeBall.Poison, TrainingRules.NextBall(PracticeBall.Corpse));
        Assert.Equal(PracticeBall.Gun, TrainingRules.NextBall(PracticeBall.Poison));
        Assert.Equal(PracticeBall.Cheese, TrainingRules.NextBall(PracticeBall.Gun));
        Assert.Equal(PracticeBall.Live, TrainingRules.NextBall(PracticeBall.Cheese));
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
