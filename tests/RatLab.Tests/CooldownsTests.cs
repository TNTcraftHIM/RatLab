using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class CooldownsTests
{
    [Theory]
    [InlineData((int)Job.Bowl, 18)]
    [InlineData((int)Job.Spring, 25)]
    public void OnlySuccessfulUsesStartAPersonalCooldownThatSurvivesRevival(int number, int seconds)
    {
        var job = (Job)number;
        var timers = new Cooldowns();
        int activations = 0;
        bool Activate() => ++activations > 0;
        Assert.False(timers.TryUse(job, 1, 10, 5, () => false));
        Assert.Equal(0f, timers.Wait(job, 1, 5));
        Assert.True(timers.TryUse(job, 1, 10, 5, Activate));
        Assert.Equal((float)seconds, timers.Wait(job, 1, 5));
        Assert.False(timers.TryUse(job, 1, 11, 5 + seconds - .01, Activate));
        Assert.Equal(1, activations);
        Assert.Equal(0f, timers.Wait(job, 2, 5));
        Assert.Equal(0f, new Cooldowns().Wait(job, 1, 5));
        Assert.True(timers.TryUse(job, 1, 11, 5 + seconds, Activate));
        Assert.Equal(2, activations);
    }

    [Fact]
    public void WildcardKeepsSeparateBowlAndSpringCooldownsWithHostSettings()
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.BowlCd = 12;
            Tuning.Current.SpringCd = 33;
            var timers = new Cooldowns();
            Assert.True(timers.TryUse(Job.Bowl, 7, 17, 2, () => true));
            Assert.True(timers.TryUse(Job.Spring, 7, 17, 3, () => true));
            Assert.Equal(10f, timers.Wait(Job.Bowl, 7, 4));
            Assert.Equal(32f, timers.Wait(Job.Spring, 7, 4));
        }
        finally
        {
            Tuning.Current = previous;
        }
    }
}
