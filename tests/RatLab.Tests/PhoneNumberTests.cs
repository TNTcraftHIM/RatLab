using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class PhoneNumberTests
{
    private const string Original = "0306351801", Secret = "1800737678";

    [Fact]
    public void TheSameRoundKeepsTheStockKeyCountsAndAllTenDigits()
    {
        var numbers = new HashSet<string>();
        foreach (uint epoch in Enumerable.Range(1, 256).Select(i => (uint)i).Append(0x80000000u).Append(uint.MaxValue))
        {
            string number = PhoneNumber.Draw(Original, Secret, epoch);
            Assert.NotNull(number);
            Assert.Equal(10, number.Length);
            Assert.Equal(Original.Order(), number.Order());
            Assert.NotEqual(Original, number);
            Assert.NotEqual(Secret, number);
            for (int i = 1; i < number.Length; i++)
                Assert.NotEqual(number[i - 1], number[i]);
            Assert.Equal(number, PhoneNumber.Draw(Original, Secret, epoch));
            numbers.Add(number);
        }
        Assert.Contains(numbers, n => n[0] == '0');
        Assert.Contains(numbers, n => n[0] != '0');
    }

    [Fact]
    public void ASecretThatMatchesTheFirstDrawForcesAnotherChoice()
    {
        // The stock secret has different digits, so it cannot exercise this collision on its own.
        string first = PhoneNumber.Draw(Original, Secret, 17);
        string replacement = PhoneNumber.Draw(Original, first, 17);
        Assert.NotNull(replacement);
        Assert.NotEqual(first, replacement);
        Assert.NotEqual(Original, replacement);
        Assert.Equal(Original.Order(), replacement.Order());
    }

    [Theory]
    [InlineData(null, Secret)]
    [InlineData(Original, null)]
    [InlineData("", "")]
    [InlineData("12", "123")]
    [InlineData("１２３", "123")]
    [InlineData("123", "1-3")]
    [InlineData("01", "10")]
    [InlineData("00001", "23456")]
    public void AnInvalidOrImpossibleDrawKeepsTheOriginalPuzzle(string original, string secret)
    {
        Assert.Null(PhoneNumber.Draw(original, secret, 1));
    }

    [Fact]
    public void NoRoundHasNoRandomNumber() => Assert.Null(PhoneNumber.Draw(Original, Secret, 0));
}
