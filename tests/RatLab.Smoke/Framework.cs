// 游戏自带的运行库有、模拟用的 .NET Framework 4.8 没有的两样东西。
namespace System
{
    internal readonly struct Index
    {
        private readonly int _value;
        private readonly bool _fromEnd;
        public Index(int value, bool fromEnd = false) => (_value, _fromEnd) = (value, fromEnd);
        public int GetOffset(int length) => _fromEnd ? length - _value : _value;
    }
}

namespace System.Collections.Generic
{
    internal static class DictionaryRemoval
    {
        internal static bool Remove<TKey, TValue>(this Dictionary<TKey, TValue> map, TKey key, out TValue value) =>
            map.TryGetValue(key, out value) && map.Remove(key);
    }
}
