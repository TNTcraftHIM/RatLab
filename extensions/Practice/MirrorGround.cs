using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 练习房直接编译正式镜像源码。只绑定一次，两个试玩法沿用它的地面、台阶与连续扫掠判定。
internal static class MirrorGround
{
    internal delegate bool FindFloor(Vector3 origin, out RaycastHit hit);
    internal delegate bool TracePath(Vector3 start, Vector3 end, out Vector3 ground, float startLift = 0, float endLift = 0);

    internal static readonly FindFloor Floor = (FindFloor)AccessTools.Method(typeof(FieldEffects), "Floor")
        .CreateDelegate(typeof(FindFloor));
    internal static readonly TracePath Path = (TracePath)AccessTools.Method(typeof(FieldEffects), "Path")
        .CreateDelegate(typeof(TracePath));
}
