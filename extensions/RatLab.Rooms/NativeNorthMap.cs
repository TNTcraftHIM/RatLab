#if RATLAB_PRACTICE
using UnityEngine;

namespace RatLab.Rooms;

internal static class NativeNorthMap
{
    internal static void Draw(NativeFloorPlan plan)
    {
        var office = NativeNorth.Office;
        var front = NativeNorth.Front;
        var corner = NativeNorth.Corner;
        // 两处旧墙都画在 Quad 上。沿墙厚多裁一点，门的净宽和实体一致。
        plan.Cut(office, NativeNorth.OfficeWidth, 1.30f);
        plan.Cut(front, 1.30f, NativeNorth.FrontWidth);
        // 西侧原笔迹略向南偏。北边只画外墙，不画活动书柜背后的空间。
        plan.Line(new Vector3(corner.x, 0, office.z - .25f), corner);
        plan.Line(corner, new Vector3(front.x, 0, corner.z));

        // 原鼠道从办公室拐进前厅。两个口相距很近，合用一个鼠洞符号，木框将它与北廊隔开。
        const float hole = .2348f;
        var inner = new Vector3(-6.40f, 0, 3f);
        var outer = new Vector3(-6f, 0, 3.40f);
        plan.Cut(inner, hole, 1f);
        plan.Cut(outer, 1.1f, hole);
        var elbow = new Vector3(-6.78f, 0, front.z - NativeNorth.FrontWidth * .5f);
        plan.Line(new Vector3(elbow.x, 0, inner.z), elbow, .12f);
        plan.Line(elbow, new Vector3(front.x, 0, elbow.z), .12f);
        plan.RatHole(inner, Vector3.right, hole);
    }
}
#endif
