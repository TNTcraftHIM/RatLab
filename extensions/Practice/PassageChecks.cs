using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static void CheckPassagePieces(int index)
    {
        var root = GameObject.Find("RatLab · Annex");
        Check($"passage {index} has no extra spawns or live interactables", root &&
            !root.GetComponentInChildren<NetworkObject>(true) && !root.GetComponentInChildren<Interactable>(true) &&
            !root.GetComponentInChildren<ItemSpawn>(true) && !root.GetComponentInChildren<FoodSpawn>(true));
        if (index != 3 || !root)
            return;
        Physics.SyncTransforms();
        var cc = Exercises.Chef.CharacterController;
        foreach (var (shelf, z) in new[] { (2, -11.02f), (9, -13.42f) })
        {
            string name = $"RatLab · stellingkast ({shelf})";
            var point = new Vector3(-9, 0, z);
            var ray = Physics.RaycastAll(point + Vector3.up * .1f, Vector3.up, .30f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool Under(RaycastHit h) => h.collider.transform.root.gameObject == root && h.collider.name == name;
            bool under = ray.Any(h => Under(h) && Mathf.Abs(h.point.y - .3233f) < .01f);
            Check($"passage {index} shelf {shelf} at the measured height", under);
            foreach (int sign in new[] { -1, 1 })
            {
                var axis = Vector3.forward * sign;
                var start = point - axis * 1.18f;
                var hits = Physics.CapsuleCastAll(start + Vector3.up * (cc.radius + .02f),
                    start + Vector3.up * (cc.height - cc.radius + .02f), cc.radius, axis, 1.18f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                Check($"passage {index} shelf {shelf} blocks the chef from side {sign}", hits.Any(Under));
            }
        }
    }

    // 两侧和换道分别往返。人物起步后只发送方向输入，折返时沿另一条路线走回。
    private static Vector3[] PassageWalk(int index, Vector3 office, Vector3 store, bool chef, bool back, bool weave)
    {
        static Vector3 P(float x, float z) => new(x, 0, z);
        const float east = -7.98f, west = -11.65f, top = -9.45f, middle = -12.22f, bottom = -14.63f;
        return index switch
        {
            3 when !chef => new[] { office, P(-9, -16), store },
            3 when !weave && !back => new[] { office, P(-9, top), P(east, top), P(east, -16), store },
            3 when !weave => new[] { office, P(-9, top), P(west, top), P(west, bottom), P(east, bottom), P(east, -16), store },
            3 when !back => new[] { office, P(-9, top), P(west, top), P(west, middle), P(east, middle), P(east, -16), store },
            3 => new[] { office, P(-9, top), P(east, top), P(east, middle), P(west, middle),
                P(west, bottom), P(east, bottom), P(east, -16), store },
            4 => new[] { office, P(-9, -12.70f), P(-7.85f, -12.70f), P(-7.85f, -16), store },
            5 => new[] { office, P(-9, -10.55f), P(-10.90f, -10.55f), P(-10.90f, -15.75f),
                P(-9, -15.75f), P(-9, -16), store },
            _ => throw new System.ArgumentOutOfRangeException(nameof(index))
        };
    }
}
