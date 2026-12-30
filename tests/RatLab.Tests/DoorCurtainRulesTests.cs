using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class DoorCurtainRulesTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void CrossingFiresOnceOnlyAfterTheWholeBodyClearsTheCurtain(int direction)
    {
        var passage = new DoorCurtainRules.Passage();
        bool Step(float depth) => passage.Sample(0, -1.3f, direction * depth, .1f, .1f);

        Assert.False(Step(-.45f));
        Assert.False(Step(0));
        Assert.False(Step(.10f));
        Assert.False(Step(.14f)); // 鼠身已过布面，仍在安全余量内。
        Assert.True(Step(.18f));
        Assert.False(Step(.45f));
    }

    [Fact]
    public void TurningBackBeforeClearingTheCurtainDoesNotSpendTheNextCrossing()
    {
        var passage = new DoorCurtainRules.Passage();
        bool Step(float depth) => passage.Sample(0, 0, depth, .3f, .9f);

        Assert.False(Step(-.6f));
        Assert.False(Step(.25f));
        Assert.False(Step(-.6f));
        Assert.False(Step(0));
        Assert.True(Step(.6f));
    }

    [Fact]
    public void SpawningInsideOrJumpingBetweenSidesDoesNotCountAsWalkingThrough()
    {
        var passage = new DoorCurtainRules.Passage();
        bool Step(float depth) => passage.Sample(0, 0, depth, .1f, .1f);

        Assert.False(Step(0));
        Assert.False(Step(-.4f));
        Assert.False(Step(.4f));
        Assert.False(Step(0));
        Assert.True(Step(-.4f));
    }

    [Theory]
    [InlineData(.66f, 0f)]
    [InlineData(-.66f, 0f)]
    [InlineData(0f, 1.5f)]
    public void ABodyBrushingTheFrameBlocksClosureButCannotFinishAPassage(float across, float vertical)
    {
        var passage = new DoorCurtainRules.Passage();
        Assert.False(passage.Sample(0, 0, -.4f, .1f, .1f));
        Assert.False(passage.Sample(0, 0, 0, .1f, .1f));
        Assert.True(DoorCurtainRules.Occupied(across, vertical, 0, .1f, .1f));
        Assert.False(passage.Sample(across, vertical, 0, .1f, .1f));
        Assert.False(passage.Sample(0, 0, .4f, .1f, .1f));
    }

    [Fact]
    public void TheCurtainChecksBodyExtentsOnEachAxis()
    {
        Assert.True(DoorCurtainRules.Occupied(.91f, 0, 0, .3f, .9f));
        Assert.False(DoorCurtainRules.Occupied(.93f, 0, 0, .3f, .9f));
        Assert.True(DoorCurtainRules.Occupied(0, 2.36f, 0, .3f, .9f));
        Assert.False(DoorCurtainRules.Occupied(0, 2.38f, 0, .3f, .9f));
        Assert.True(DoorCurtainRules.Occupied(0, 0, -.34f, .3f, .9f));
        Assert.False(DoorCurtainRules.Occupied(0, 0, -.36f, .3f, .9f));
    }

    [Fact]
    public void ASecondBodyCanStillBlockTheDoorWhenTheFirstOneFinishes()
    {
        var first = new DoorCurtainRules.Passage();
        var second = new DoorCurtainRules.Passage();
        Assert.False(first.Sample(0, -1.3f, -.45f, .1f, .1f));
        Assert.False(first.Sample(0, -1.3f, 0, .1f, .1f));
        Assert.False(second.Sample(.3f, 0, -.6f, .3f, .9f));
        Assert.True(first.Sample(0, -1.3f, .18f, .1f, .1f));
        Assert.False(DoorCurtainRules.Occupied(0, -1.3f, .18f, .1f, .1f));
        Assert.False(second.Sample(.3f, 0, -.25f, .3f, .9f));
        Assert.True(DoorCurtainRules.Occupied(.3f, 0, -.25f, .3f, .9f));
    }
}
