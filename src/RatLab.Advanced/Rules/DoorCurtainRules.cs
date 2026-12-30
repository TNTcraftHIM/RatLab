using System;

namespace RatLab.Advanced;

// 以门洞中心为原点，横向沿门框、竖向朝上，深度有正负两侧。单位均为米。
internal static class DoorCurtainRules
{
    internal const float Width = 1.2f, Height = 2.9f, Thickness = .06f;
    private const float Margin = .02f;

    internal static int Side(float depth, float radius) =>
        Math.Abs(depth) <= Thickness / 2 + Margin + radius ? 0 : depth > 0 ? 1 : -1;

    internal static bool Occupied(float across, float vertical, float depth, float radius, float halfHeight) =>
        Math.Abs(across) <= Width / 2 + Margin + radius &&
        Math.Abs(vertical) <= Height / 2 + Margin + halfHeight &&
        Side(depth, radius) == 0;

    internal struct Passage
    {
        private int _side;
        private bool _inside;

        // 挂帘时就在门中的人没有来向。先完整离开一侧再折返才算，不能隔墙换位触发。
        internal bool Sample(float across, float vertical, float depth, float radius, float halfHeight)
        {
            if (!(Math.Abs(across) <= Width / 2 + Margin && Math.Abs(vertical) <= Height / 2 + Margin &&
                radius > 0 && halfHeight > 0 && Math.Abs(depth) < float.PositiveInfinity))
            {
                this = default;
                return false;
            }
            int side = Side(depth, radius);
            if (side == 0)
            {
                _inside = true;
                return false;
            }
            bool passed = _inside && _side == -side;
            _inside = false;
            _side = side;
            return passed;
        }
    }
}
