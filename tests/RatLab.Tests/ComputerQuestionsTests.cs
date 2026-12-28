using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using Xunit;
using Kind = RatLab.Advanced.ComputerQuestions.Kind;

namespace RatLab.Tests;

public class ComputerQuestionsTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 6)]
    [InlineData(3, 18)]
    [InlineData(4, 24)]
    public void ShortRoundsIncludeMultiplicationInEveryPossibleOrder(int count, int orders)
    {
        var seen = new HashSet<string>();
        for (int a = 0; a < 3; a++)
            for (int b = 0; b < 2; b++)
                for (int c = 0; c < count; c++)
                {
                    var values = new Queue<int>(new[] { a, b, c });
                    var questions = ComputerQuestions.Draw(count, _ => values.Dequeue()).ToArray();
                    Assert.Equal(count, questions.Length);
                    Assert.Equal(count, questions.Distinct().Count());
                    Assert.Contains(Kind.Multiply, questions);
                    seen.Add(string.Join(",", questions));
                }
        Assert.Equal(orders, seen.Count);
    }

    [Fact]
    public void DifficultyKeepsItsQuestionCountEvenAcrossGroups()
    {
        var random = new Random(57);
        for (int count = 0; count <= 20; count++)
        {
            var questions = ComputerQuestions.Draw(count, random.Next).ToArray();
            Assert.Equal(count, questions.Length);
            foreach (var group in questions.Chunk(4))
                Assert.Equal(group.Length, group.Distinct().Count());
        }
    }

    [Fact]
    public void EverySingleDigitProductFitsTheNativeDisplayAndKeypad()
    {
        for (int a = 2; a <= 9; a++)
            for (int b = 2; b <= 9; b++)
            {
                var values = new Queue<int>(new[] { a, b });
                var question = ComputerQuestions.Make(Kind.Multiply, 98, 98, limit =>
                {
                    Assert.Equal(8, limit);
                    return values.Dequeue() - 2;
                });
                Assert.Equal((a, b, a * b, $"{a}x{b} = ?"), question);
            }
    }

    [Theory]
    [InlineData(1, 98, 99, 97)]
    [InlineData(98, 1, 99, 97)]
    [InlineData(98, 98, 196, 0)]
    [InlineData(17, 34, 51, 17)]
    public void NativeOperandsKeepShortPromptsAndNonnegativeAnswers(int a, int b, int sum, int difference)
    {
        int NoRoll(int _) => throw new InvalidOperationException();
        var plus = ComputerQuestions.Make(Kind.Add, a, b, NoRoll);
        var minus = ComputerQuestions.Make(Kind.Subtract, a, b, NoRoll);
        var missing = ComputerQuestions.Make(Kind.Missing, a, b, NoRoll);
        int high = Math.Max(a, b), low = Math.Min(a, b);
        Assert.Equal((a, b, sum, $"{a}+{b} = ?"), plus);
        Assert.Equal((high, low, difference, $"{high}-{low} = ?"), minus);
        Assert.Equal((high, low, difference, $"?+{low} = {high}"), missing);
        foreach (var question in new[] { plus, minus, missing })
        {
            Assert.InRange(question.Answer, 0, 999);
            Assert.True(question.Text.Length <= "98+98 = ?".Length);
        }
    }
}
