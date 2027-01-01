using System;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // 每局验收房型时查一次。浮箱有转角，直接从台板局部坐标取顶面中心和四角。
    private static void CheckGravityReach(Transform floatGroup)
    {
        var decks = floatGroup.GetComponentsInChildren<BoxCollider>();
        int clear = 0;
        foreach (var deck in decks)
        {
            var half = deck.size * .5f;
            var top = deck.center + Vector3.up * half.y;
            void CheckPoint(int x, int z)
            {
                var point = deck.transform.TransformPoint(top + new Vector3(x * half.x, 0, z * half.z));
                // 与练习房 GravityChefReach 一样瞄准站在台面的鼠身。
                if (!GravityCanGrab(point + Vector3.up * .14f))
                    throw new InvalidOperationException(
                        $"No standing chef can reach {deck.name} sample=({x},{z}) top={point:F3} theme={Game.LevelThemeVar.Value}");
                clear++;
            }

            CheckPoint(0, 0);
            CheckPoint(-1, -1);
            CheckPoint(-1, 1);
            CheckPoint(1, -1);
            CheckPoint(1, 1);
        }
        Log($"GRAVITY_REACH decks={decks.Length} samples={decks.Length * 5} clear={clear}");
    }

    private static bool GravityCanGrab(Vector3 target)
    {
        // 站立厨师的实测尺寸。每个台面采样点允许从不同方向伸手。
        const float radius = .40f, height = 2.36f, eyeHeight = 2.04f, reach = 2.25f;
        const int layers = Physics.DefaultRaycastLayers;
        const QueryTriggerInteraction triggers = QueryTriggerInteraction.Ignore;
        static bool Ground(Vector3 at, out RaycastHit hit) =>
            Physics.Raycast(at + Vector3.up * .12f, Vector3.down, out hit, .24f, layers, triggers) &&
            !hit.rigidbody && hit.normal.y > .95f && Mathf.Abs(hit.point.y) < .095f &&
            hit.transform.root.name != GravityRootName && !hit.collider.GetComponentInParent<PlayerController>();

        // 沿用练习房的 12 圈、每圈 24 个方向。距离按地面命中点上方的眼位算。
        for (int ring = 1; ring <= 12; ring++)
        {
            float distance = reach * ring / 12f;
            for (int yaw = 0; yaw < 360; yaw += 15)
            {
                var at = Flat(target) + Quaternion.Euler(0, yaw, 0) * Vector3.back * distance;
                if (!Ground(at, out var floor))
                    continue;
                var feet = floor.point;
                var eye = feet + Vector3.up * eyeHeight;
                if ((target - eye).sqrMagnitude > reach * reach ||
                    Physics.Linecast(eye, target, layers, triggers))
                    continue;

                // 同 ShepherdLanding，脚底只留 2 毫米接触缝，脚下四周也要有地面。
                if (!Physics.CheckCapsule(feet + Vector3.up * (radius + .002f),
                        feet + Vector3.up * (height - radius), radius, layers, triggers) &&
                    Ground(feet + Vector3.right * radius, out _) && Ground(feet - Vector3.right * radius, out _) &&
                    Ground(feet + Vector3.forward * radius, out _) && Ground(feet - Vector3.forward * radius, out _))
                    return true;
            }
        }
        return false;
    }
}
