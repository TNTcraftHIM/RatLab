using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 以原路径为固定下标，独立枚举每种颜色所占的路径。整线和断线换色，铜头和碰撞体不动。
    private static IEnumerator CheckShuffledWires()
    {
        var game = GameManager.instance;
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active || !game.InTestModeVar.Value ||
            game.CurrentLevel.Id != LevelId.Restaurant || !box || !box.IsSpawned || box.CurrentCableIndexVar.Value != 0)
        {
            Check("fresh local cable practice", false);
            yield break;
        }
        WireShuffle.Reset();
        var wire = box.GetComponentsInChildren<CutCableInteractable>(true).OrderBy(c => c.Cable).ToArray();
        if (wire.Length != 4 || wire.Select(c => c.Cable).Distinct().Count() != 4 ||
            wire.Any(c => !c.BrokenCable || c.BrokenCable.transform.childCount != 2))
        {
            Check("four wire paths and broken ends", false);
            yield break;
        }
        var puzzle = box.CurrentPuzzle;
        var paper = puzzle.PostItImage;
        var sequence = puzzle.Sequence.ToArray();
        var ids = wire.Select(c => c.NetworkObjectId).ToArray();
        var paths = Enumerable.Range(0, 4).ToArray();
        var permutations = (from r in paths
                            from b in paths
                            from g in paths
                            from p in paths
                            where r != b && r != g && r != p && b != g && b != p && g != p
                            select new[] { r, b, g, p }).ToArray();
        var shapes = wire.SelectMany(c => new[]
        {
            c.transform, c.BrokenCable.transform,
            c.BrokenCable.transform.GetChild(0), c.BrokenCable.transform.GetChild(1)
        }).Select(t => (T: t, Pose: new Pose(t.localPosition, t.localRotation), Scale: t.localScale,
            Filter: t.GetComponent<MeshFilter>(), Collider: t.GetComponent<MeshCollider>(),
            Mesh: t.GetComponent<MeshFilter>().sharedMesh, Material: t.GetComponent<MeshRenderer>().sharedMaterial)).ToArray();
        var used = new HashSet<string>();
        bool Fits(int order)
        {
            for (int color = 0; color < 4; color++)
            {
                int slot = permutations[order][color];
                var cable = wire[slot];
                if ((int)cable.Cable != color || !cable.IsSpawned || cable.NetworkObjectId != ids[slot] ||
                    cable.BrokenCable.transform != shapes[slot * 4 + 1].T)
                    return false;
                for (int part = 0; part < 4; part++)
                {
                    var a = shapes[slot * 4 + part];
                    var material = part < 2 ? shapes[color * 4 + part].Material : a.Material;
                    if (a.Filter.sharedMesh != a.Mesh || a.Collider.sharedMesh != a.Mesh ||
                        a.T.GetComponent<MeshRenderer>().sharedMaterial != material ||
                        Vector3.Distance(a.T.localPosition, a.Pose.position) > .000001f ||
                        Vector3.Distance(a.T.localScale, a.Scale) > .000001f ||
                        Quaternion.Angle(a.T.localRotation, a.Pose.rotation) > .1f)
                    {
                        Room.Trace($"WIRE order={order} slot={slot} part={part} color={color} " +
                            $"mesh={a.Filter.sharedMesh == a.Mesh} collider={a.Collider.sharedMesh == a.Mesh} " +
                            $"material={a.T.GetComponent<MeshRenderer>().sharedMaterial == material}");
                        return false;
                    }
                }
            }
            return true;
        }
        try
        {
            Plugin.Features = TaskFeatures.Cables;
            Check("wire feature applies the epoch colors to original paths", Session.Epoch != 0 && LocalView.ApplyWires() &&
                Fits(1 + (int)(Session.Epoch % 23)));
            Plugin.Features = TaskFeatures.None;
            WireShuffle.Reset();
            for (byte order = 0; order < 24; order++)
            {
                if (!WireShuffle.Apply(order) || !WireShuffle.Apply(order))
                {
                    Check($"wire permutation {order} applied", false);
                    yield break;
                }
                yield return null;
                var slots = paths.OrderBy(i => wire[i].Cable).ToArray();
                Check($"wire permutation {order} colors match whole and broken wires, shapes and tips stay put",
                    Fits(order) && used.Add(string.Concat(slots)) && wire.All(c => c.isActiveAndEnabled &&
                        !c.BrokenCable.activeSelf && c.GetComponent<MeshCollider>().bounds.size.y > .45f));
                Check($"wire permutation {order} retains native clue and untouched score", box.CurrentPuzzle == puzzle &&
                    box.PostItMaterial.mainTexture == paper && puzzle.Sequence.SequenceEqual(sequence) &&
                    !box.IsCompleted && box.CurrentCableIndexVar.Value == 0);
                if (order is 0 or 23)
                    Room.Trace($"WIRE order={order} slots={string.Concat(slots)} sheet={paper.name} index={box.PuzzleIndexVar.Value}");
            }
            Check("wire invalid order is inert", !WireShuffle.Apply(24) && Fits(23));
            yield return CheckCrossRoomCables(site =>
                Check($"wire {site} broken colors and original colliders after bites", Fits(23) &&
                    wire.All(c => !c.gameObject.activeSelf && c.BrokenCable.activeInHierarchy)));
            Check("wire row survives station resets", Fits(23));
        }
        finally
        {
            Plugin.Features = TaskFeatures.None;
            WireShuffle.Reset();
        }
        yield return null;
        Check("original wire row restored exactly", used.Count == 24 && Fits(0) && box.CurrentPuzzle == puzzle &&
            box.PuzzleIndexVar.Value >= 0 && puzzle.Sequence.SequenceEqual(sequence));
    }
}
