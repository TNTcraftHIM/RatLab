using System;

namespace RatLab.Advanced;

internal static class PhoneNumber
{
    // 原版按目标号码的长度开始判题。只打乱字符，保留前导零和每个键的使用次数。
    internal static string Draw(string original, string secret, uint epoch)
    {
        if (epoch == 0 || string.IsNullOrEmpty(original) || original.Length != secret?.Length)
            return null;
        for (int i = 0; i < original.Length; i++)
            if (original[i] is < '0' or > '9' || secret[i] is < '0' or > '9')
                return null;

        var random = new Random(unchecked((int)epoch));
        var digits = original.ToCharArray();
        // 原号没有相邻同键。若场景数据已变到无法排开，有限次尝试后保留原题。
        for (int attempt = 0; attempt < 128; attempt++)
        {
            for (int i = digits.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (digits[i], digits[j]) = (digits[j], digits[i]);
            }
            if (Repeats(digits))
                continue;
            var number = new string(digits);
            if (number != original && number != secret)
                return number;
        }
        return null;
    }

    private static bool Repeats(char[] digits)
    {
        for (int i = 1; i < digits.Length; i++)
            if (digits[i] == digits[i - 1])
                return true;
        return false;
    }
}
