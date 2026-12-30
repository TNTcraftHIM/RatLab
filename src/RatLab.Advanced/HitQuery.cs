using UnityEngine;

namespace RatLab.Advanced;

internal static class HitQuery
{
    // 物理查询不保证命中顺序。满数组可能漏掉近处的墙，扩容重查后由调用方保留数组。
    internal static int Cast(Vector3 origin, Vector3 direction, ref RaycastHit[] hits, float distance, int mask,
        QueryTriggerInteraction triggers, float radius = 0f)
    {
        while (true)
        {
            int count = radius > 0f
                ? Physics.SphereCastNonAlloc(origin, radius, direction, hits, distance, mask, triggers)
                : Physics.RaycastNonAlloc(origin, direction, hits, distance, mask, triggers);
            if (count < hits.Length)
                return count;
            hits = new RaycastHit[hits.Length * 2];
        }
    }
}
