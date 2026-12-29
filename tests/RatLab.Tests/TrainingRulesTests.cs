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
    public void RetiredTasksOnlyRunInTheirDedicatedChecks(string flag, string name)
    {
        var expected = Enum.Parse<TaskLesson>(name);
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { "-ratlab-practice", flag }));
        Assert.Equal(expected, TrainingRules.SelectTask(new[] { flag + "-check", "-ratlab-verify" }));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { flag + "-check", "-ratlab-verify", "-ratlab-hub-check" }));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { flag + "-check", "-ratlab-verify", "-ratlab-template", "Practice" }));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { "-ratlab-verify", flag }));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { flag + "-check" }));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { "-ratlab-template", "TwinLocks", flag }));
    }

    [Fact]
    public void ConflictingFlagsCannotRegisterTwoTaskLessons()
    {
        string[] flags = { "-ratlab-last-call", "-ratlab-coffee-return", "-ratlab-candles" };
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(flags));
        var checks = flags.Select(flag => flag + "-check").Prepend("-ratlab-verify").ToArray();
        Assert.Equal(TaskLesson.Candles, TrainingRules.SelectTask(checks));
        Assert.Equal(TaskLesson.Candles, TrainingRules.SelectTask(checks.Reverse().ToArray()));
        Assert.Equal(TaskLesson.CoffeeReturn, TrainingRules.SelectTask(checks[..3]));
        Assert.Equal(TaskLesson.None, TrainingRules.SelectTask(new[] { "-ratlab-practice", "-ratlab-coffee-check" }));
    }

    [Fact]
    public void PortalTrialIsReservedForLegacyChecks()
    {
        Assert.Equal(ChefTrial.None, TrainingRules.SelectTrial(new[] { "-ratlab-practice", "-ratlab-portals" }));
        Assert.Equal(ChefTrial.None, TrainingRules.SelectTrial(new[] { "-ratlab-practice", "-ratlab-portals-check" }));
        Assert.Equal(ChefTrial.None, TrainingRules.SelectTrial(new[] { "-ratlab-verify", "-ratlab-portals-check", "-ratlab-hub-check" }));
        Assert.Equal(ChefTrial.Portals, TrainingRules.SelectTrial(new[] { "-ratlab-verify", "-ratlab-portals-check" }));
        Assert.Equal(ChefTrial.Duel, TrainingRules.SelectTrial(new[] { "-ratlab-practice", "-ratlab-portals", "-ratlab-duel" }));
        Assert.Equal(ChefTrial.Exile, TrainingRules.SelectTrial(new[] { "-ratlab-practice", "-ratlab-candles", "-ratlab-exile" }));
        Assert.Equal(ChefTrial.Orders, TrainingRules.SelectTrial(new[] { "-ratlab-practice", "-ratlab-orders" }));
    }

    [Fact]
    public void HubCheckRequiresPracticeAndVerification()
    {
        Assert.True(TrainingRules.SelectHub(new[] { "-ratlab-practice", "-ratlab-hub" }));
        Assert.True(TrainingRules.SelectHub(new[] { "-ratlab-verify", "-ratlab-hub-check", "-ratlab-practice" }));
        Assert.False(TrainingRules.SelectHub(new[] { "-ratlab-verify", "-ratlab-practice", "-ratlab-hub" }));
        Assert.False(TrainingRules.SelectHub(new[] { "-ratlab-practice", "-ratlab-hub-check" }));
        Assert.False(TrainingRules.SelectHub(new[] { "-ratlab-practice" }));
        Assert.False(TrainingRules.SelectHub(new[] { "-ratlab-hub" }));
    }

    [Fact]
    public void OnlyTheRingLessonUsesTwoVacantCountersOnExactPlans()
    {
        int bar = Seating.Compose(0, 1), kitchen = Seating.Compose(0, 5);
        Assert.Equal(9, Seating.Site(bar, 3));
        Assert.Equal(12, Seating.Site(kitchen, 3));
        Assert.False(Seating.Uses(bar, 10));
        Assert.False(Seating.Uses(kitchen, 7));
        int last = Seating.SetOven(Seating.Compose(Seating.Altars, Seating.Plans), true);
        for (int layout = 0; layout <= last; layout++)
        {
            if (!Seating.Valid(layout))
                continue;
            int original = Seating.Site(layout, 3);
            Assert.Equal(original, TrainingRules.RingSite(Course.Layout, layout));
            int expected = layout == bar ? 10 : layout == kitchen ? 7 : original;
            Assert.Equal(expected, TrainingRules.RingSite(Course.Ring, layout));
        }
    }

    [Fact]
    public void OldShortcutsStopAtRemixAndWispUsesTheLessonMenu()
    {
        var keys = TrainingRules.Shortcuts;
        Assert.Equal((int)Course.Remix, keys.Length);
        Assert.True((int)Course.Wisp > keys.Length);
        Assert.False(TrainingRules.InCage(Course.Wisp, 0));
        Assert.True(TrainingRules.InCage(Course.Wisp, 1));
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
        Assert.Equal('O', keys[(int)Course.Struggle - 1]);
        Assert.Equal('M', keys[(int)Course.Traps - 1]);
        Assert.Equal(',', keys[(int)Course.Computer - 1]);
        Assert.Equal('.', keys[(int)Course.Toilets - 1]);
        Assert.Equal('/', keys[(int)Course.Branch - 1]);
        Assert.Equal('[', keys[(int)Course.Tubes - 1]);
        Assert.Equal(']', keys[(int)Course.Annex - 1]);
        Assert.Empty(keys.Intersect("WASDFEQCZVHGRTY"));
        foreach (var course in new[] { Course.Struggle, Course.Traps, Course.Computer, Course.Toilets, Course.Branch, Course.Tubes, Course.Annex })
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
                     ChefStyle.Hunter, ChefStyle.Listen })
        {
            style = TrainingRules.NextStyle(style);
            Assert.Equal(next, style);
        }
    }

    [Fact]
    public void HunterAssistsAreOnlyActiveForShepherdAndHunter()
    {
        foreach (var style in Enum.GetValues<ChefStyle>())
        {
            var courses = Enum.GetValues<Course>().Where(course => TrainingRules.HunterCourse(course, style)).ToArray();
            if (style is ChefStyle.Shepherd or ChefStyle.Hunter)
                Assert.Equal(new[] { Course.Listening }, courses);
            else
                Assert.Empty(courses);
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
