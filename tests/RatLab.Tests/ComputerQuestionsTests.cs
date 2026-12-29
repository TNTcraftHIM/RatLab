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
    [InlineData(2, 2)]
    [InlineData(3, 18)]
    [InlineData(4, 72)]
    [InlineData(5, 120)]
    public void EveryEligibleOrderIsEquallyLikely(int count, int orders)
    {
        var seen = new Dictionary<string, int>();
        // 每次调用 pick 的上限只由组长决定。按这些进制枚举抽签分支，避免依赖特定随机种子。
        int paths = 1;
        for (int path = 0; path < paths; path++)
        {
            int rest = path;
            int Pick(int limit)
            {
                if (path == 0)
                    paths *= limit;
                int roll = rest % limit;
                rest /= limit;
                return roll;
            }
            var questions = ComputerQuestions.Draw(count, Pick).ToArray();
            Assert.Equal(count, questions.Length);
            Assert.Equal(count, questions.Distinct().Count());
            Assert.Contains(Kind.Multiply, questions);
            if (count >= 2)
                Assert.Contains(Kind.Divide, questions);
            string key = string.Join(",", questions);
            seen[key] = seen.GetValueOrDefault(key) + 1;
        }
        Assert.Equal(orders, seen.Count);
        Assert.All(seen.Values, frequency => Assert.Equal(paths / orders, frequency));
    }

    [Fact]
    public void DifficultyKeepsItsQuestionCountEvenAcrossGroups()
    {
        var random = new Random(57);
        for (int count = 0; count <= 20; count++)
        {
            var questions = ComputerQuestions.Draw(count, random.Next).ToArray();
            Assert.Equal(count, questions.Length);
            foreach (var group in questions.Chunk(5))
            {
                Assert.Equal(group.Length, group.Distinct().Count());
                Assert.Contains(Kind.Multiply, group);
                if (group.Length >= 2)
                    Assert.Contains(Kind.Divide, group);
            }
        }
    }

    [Fact]
    public void EveryDivisionIsExactAndAnswerableWithOneDigit()
    {
        for (int quotient = 2; quotient <= 9; quotient++)
            for (int divisor = 2; divisor <= 9; divisor++)
            {
                var values = new Queue<int>(new[] { quotient, divisor });
                var question = ComputerQuestions.Make(Kind.Divide, 98, 1, limit =>
                {
                    Assert.Equal(8, limit);
                    return values.Dequeue() - 2;
                });
                Assert.Equal((quotient * divisor, divisor, quotient, $"{quotient * divisor}/{divisor} = ?"), question);
                Assert.Equal(0, question.A % question.B);
                Assert.Equal(question.A / question.B, question.Answer);
                Assert.InRange(question.Answer, 2, 9);
                Assert.True(question.Text.Length <= "98+98 = ?".Length);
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
