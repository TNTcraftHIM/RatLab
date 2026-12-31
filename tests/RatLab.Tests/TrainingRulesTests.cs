using System;
using System.Linq;
using RatLab.Advanced;
using RatLab.Practice;
using Xunit;

namespace RatLab.Tests;

public class TrainingRulesTests
{
    [Theory]
    [InlineData("exile")]
    [InlineData("duel")]
    [InlineData("orders")]
    public void TrialShortcutsAndVerificationUseSeparateFlags(string id)
    {
        var trial = Enum.Parse<ChefTrial>(id, ignoreCase: true);
        string flag = "-ratlab-" + id;
        Assert.Equal(trial, TrainingRules.SelectTrial(new[] { "-ratlab-practice", flag }));
        Assert.Equal(trial, TrainingRules.SelectTrial(new[] { "-ratlab-verify", flag + "-check" }));
        Assert.Equal(ChefTrial.None, TrainingRules.SelectTrial(new[] { "-ratlab-practice", flag + "-check" }));
        Assert.Equal(ChefTrial.None, TrainingRules.SelectTrial(new[] { "-ratlab-verify", flag }));
        Assert.Equal(ChefTrial.None, TrainingRules.SelectTrial(new[] { "-ratlab-template", "Practice", flag }));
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

    [Theory]
    [InlineData("-ratlab-hub-drunk-run")]
    [InlineData("-ratlab-hub-vault-snack")]
    public void TaskChecksUseThePracticeHubWithoutTriggeringOtherShortcuts(string flag)
    {
        var args = new[] { "-ratlab-practice", "-ratlab-verify", "-ratlab-hub-check", flag };
        Assert.True(TrainingRules.SelectHub(args));
        Assert.False(TrainingRules.SelectHub(new[] { "-ratlab-practice", "-ratlab-verify", flag }));
        Assert.False(TrainingRules.SelectPhoneRelay(args));
        Assert.False(TrainingRules.SelectDive(args));
        Assert.Equal(ChefTrial.None, TrainingRules.SelectTrial(args));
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
    public void WispStartsOutsideWithTwoCagedTeammates()
    {
        Assert.False(TrainingRules.InCage(Course.Wisp, 0));
        Assert.True(TrainingRules.InCage(Course.Wisp, 1));
        Assert.True(TrainingRules.InCage(Course.Wisp, 2));
        Assert.False(TrainingRules.InCage(Course.Wisp, 3));
    }

    [Fact]
    public void WildcardStartsAsAFreeRat()
    {
        Assert.False(TrainingRules.KitchenCourse(Course.Wildcard));
        Assert.False(TrainingRules.ChefCourse(Course.Wildcard));
        Assert.False(TrainingRules.InCage(Course.Wildcard, 0));
    }

    [Fact]
    public void FieldExercisesStartWithAllRatsOutsideTheCage()
    {
        foreach (var course in new[] { Course.Struggle, Course.Traps, Course.Computer, Course.Toilets,
                     Course.Branch, Course.Tubes, Course.Annex, Course.Tarot, Course.DrunkRun, Course.VaultSnack })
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
        Assert.Equal(new[] { Course.PuppetAlly, Course.PuppetCorpse, Course.PuppetProp }, courses);
        foreach (var course in courses)
        {
            Assert.False(TrainingRules.KitchenCourse(course));
            Assert.False(TrainingRules.ChefCourse(course));
            Assert.False(TrainingRules.InCage(course, 0));
            Assert.False(TrainingRules.InCage(course, 1));
        }
    }

    [Fact]
    public void CloakObserverStartsAsAFreeRatAndTheChefCyclesThroughSixFieldStyles()
    {
        Assert.False(TrainingRules.ChefCourse(Course.Cloak));
        Assert.False(TrainingRules.InCage(Course.Cloak, 0));
        Assert.True(TrainingRules.ChefCourse(Course.Listening));
        var style = ChefStyle.Listen;
        foreach (var next in new[] { ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Shepherd,
                     ChefStyle.Hunter, ChefStyle.Gambler, ChefStyle.Listen })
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
    public void OnlyThePrepCounterKitchenExerciseStartsAsChef()
    {
        var kitchen = Enum.GetValues<Course>().Where(TrainingRules.KitchenCourse).ToArray();
        Assert.Equal(new[] { Course.TwinOvens, Course.PrepCounter }, kitchen);
        Assert.False(TrainingRules.ChefCourse(Course.TwinOvens));
        Assert.True(TrainingRules.ChefCourse(Course.PrepCounter));
    }
}
