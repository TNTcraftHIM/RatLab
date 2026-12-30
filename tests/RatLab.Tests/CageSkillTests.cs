using System;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class CageSkillTests
{
    [Fact]
    public void OnlyMediumMagicianAndTarotCanUseTheirSkillsInTheCage() =>
        Assert.Equal(new[] { Job.Medium, Job.Magician, Job.Tarot }, Enum.GetValues<Job>().Where(SkillRules.CanUseInCage));

    [Theory]
    [InlineData((int)Job.Medium, true)]
    [InlineData((int)Job.Magician, true)]
    [InlineData((int)Job.Puppeteer, false)]
    [InlineData((int)Job.Tarot, true)]
    [InlineData((int)Job.Fighter, false)]
    public void WildcardFollowsTheCurrentSkillAcrossEmptyTurns(int code, bool allowed)
    {
        var deck = new RotationDeck(new[] { Job.Wildcard, Job.None }, skill => skill == (Job)code, _ => 0);
        Assert.Equal(allowed, SkillRules.CanUseInCage(deck.Next()));
        Assert.False(SkillRules.CanUseInCage(deck.Next()));
        Assert.Equal(allowed, SkillRules.CanUseInCage(deck.Next()));
    }
}
