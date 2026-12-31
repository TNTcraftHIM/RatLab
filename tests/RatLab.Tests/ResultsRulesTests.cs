using RatLab.QoL;
using Xunit;

namespace RatLab.Tests;

public class ResultsRulesTests
{
    // The native canvas is 1296 units tall at 16:9 with the default interface size.
    private const float Canvas = 1296;

    [Theory]
    [InlineData(420, 1)]
    [InlineData(1296 / 2f - ResultsRules.Margin, 1)]
    [InlineData(2 * (1296 / 2f - ResultsRules.Margin), .5f)]
    public void AColumnOnlyShrinksOnceItIsTallerThanTheScreen(float reach, float scale) =>
        Assert.Equal(scale, ResultsRules.Scale(reach, Canvas), 4);

    [Theory]
    [InlineData(1296)]
    [InlineData(926)]
    [InlineData(1620)]
    public void RatsSplitIntoTwoTablesBeforeTheTextDropsBelowEighteenPixels(float canvas)
    {
        float Pixels(float reach) => ResultsRules.TextSize * ResultsRules.Scale(reach, canvas) * 1080 / canvas;
        float reach = canvas * .3f;
        while (!ResultsRules.Split(reach, canvas))
        {
            // A smaller interface size is the player's own choice. It never splits a table that fits.
            Assert.True(ResultsRules.Scale(reach, canvas) == 1 || Pixels(reach) >= 18);
            reach++;
        }
        Assert.True(ResultsRules.Scale(reach, canvas) < 1 && Pixels(reach) < 18);
    }

    [Theory]
    [InlineData("WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW", "WWWWWWWWWWWWWWWW\nWWWWWWWWWWWWWWWW")]
    [InlineData("半夜三点还在偷奶酪的小老鼠阿橘和小麦呀", "半夜三点还在偷奶酪的\n小老鼠阿橘和小麦呀")]
    [InlineData("🐭🐭🐭🧀", "🐭🐭\n🐭🧀")]
    [InlineData("The Great Cheese Hunter", "The Great\nCheese Hunter")]
    [InlineData("A verylongnamewithoutanotherspace", "A verylongnamewit\nhoutanotherspace")]
    public void ALongNameFoldsNearItsMiddleWithoutLosingACharacter(string name, string folded) =>
        Assert.Equal(folded, ResultsRules.Fold(name));
}
