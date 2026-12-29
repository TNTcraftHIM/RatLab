using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Observe positions before the production shuffle. No use of WireShuffle's paths or cached parts.
    private sealed class CablePart
    {
        private readonly MeshFilter _filter;
        private readonly MeshCollider _hit;
        private readonly MeshRenderer _render;
        private readonly Transform _parent;
        internal readonly Material Paint;
        private readonly Mesh _mesh;
        private readonly Vector3 _position, _scale;
        private readonly Quaternion _rotation;

        public CablePart(Transform item)
        {
            _filter = item.GetComponent<MeshFilter>();
            _hit = item.GetComponent<MeshCollider>();
            _render = item.GetComponent<MeshRenderer>();
            _parent = item.parent;
            Paint = _render.sharedMaterial;
            _mesh = _filter.sharedMesh;
            _position = item.localPosition;
            _scale = item.localScale;
            _rotation = item.localRotation;
        }

        internal bool Matches(Material paint)
        {
            if (!_filter || !_render || !_hit || !_mesh || !paint)
                return false;
            var t = _filter.transform;
            return t.parent == _parent && _filter.sharedMesh == _mesh && _hit.sharedMesh == _mesh &&
                _render.sharedMaterial == paint && _hit.enabled &&
                Vector3.Distance(t.localPosition, _position) < .000001f &&
                Vector3.Distance(t.localScale, _scale) < .000001f && Quaternion.Angle(t.localRotation, _rotation) < .1f;
        }
        internal string Signature => _filter.sharedMesh.name + "/" + _render.sharedMaterial.name + "@" +
            _filter.transform.localPosition.ToString("F6", CultureInfo.InvariantCulture);
    }

    private static CablePart[] _parts;
    private static CutCableInteractable[] _wires;
    private static CableColor[] _answer;
    private static int _card;
    private static string _baselineParts, _paths;
    private static bool _watchReset, _restoreFailed;
    private static int _restoredParts, _cuts, _resetMask;

    private static void ResetWires()
    {
        _watchReset = _restoreFailed = false;
        _restoredParts = _cuts = _resetMask = 0;
        _parts = null;
        _wires = null;
        _answer = null;
    }

    private static void BeforeShuffle()
    {
        if (_parts != null)
            return;
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        if (!box || !box.IsSpawned)
            return;
        var wires = box.GetComponentsInChildren<CutCableInteractable>(true).OrderBy(c => c.Cable).ToArray();
        if (wires.Length != 4 || wires.Any(c => !c.IsSpawned))
            return;
        _wires = wires;
        _parts = wires.SelectMany(c =>
        {
            var broken = c.BrokenCable.transform;
            return new[] { c.transform, broken, broken.GetChild(0), broken.GetChild(1) };
        }).Select(t => new CablePart(t)).ToArray();
        string baseline = string.Join(";", _parts.Select(p => p.Signature));
        _baselineParts ??= baseline;
        if (baseline != _baselineParts || _parts.Where((_, i) => i % 4 == 0).Select(part => part.Paint).Distinct().Count() != 4 ||
            !MatchesWires("0123"))
            _restoreFailed = true;
    }

    // _wires is indexed by original physical path, even after the game's Cable values change.
    private static bool MatchesWires(string paths)
    {
        for (int color = 0; color < 4; color++)
        {
            int slot = paths[color] - '0';
            var wire = _wires[slot];
            if (!wire || (int)wire.Cable != color || !wire.BrokenCable || wire.gameObject.activeSelf == wire.BrokenCable.activeSelf)
                return false;
            for (int part = 0; part < 4; part++)
            {
                var original = _parts[slot * 4 + part];
                if (!original.Matches(part < 2 ? _parts[color * 4].Paint : original.Paint))
                    return false;
            }
        }
        return true;
    }

    private static int BrokenMask() => _wires.Select((w, i) => w.BrokenCable.activeSelf ? 1 << i : 0).Sum();

    private static void BeforeRestore()
    {
        if (!_watchReset)
            return;
        _resetMask = BrokenMask();
        _restoreFailed |= !MatchesWires(_paths);
    }

    private static void AfterRestore()
    {
        if (!_watchReset)
            return;
        _restoreFailed |= !MatchesWires("0123") || BrokenMask() != _resetMask;
        _restoredParts = _restoreFailed ? 0 : _parts.Length;
        _watchReset = false;
    }

    // The fourth cut can end the game and reset colors before the next probe Update.
    // Inspect the native transition once, including when a host RPC invokes the method twice.
    [HarmonyPostfix, HarmonyPatch(typeof(CutCableInteractable), nameof(CutCableInteractable.BitThroughClientRpc))]
    private static void ObserveCut(CutCableInteractable __instance)
    {
        if (!Native || _wires == null || __instance.gameObject.activeSelf || !__instance.BrokenCable.activeSelf)
            return;
        int slot = Array.IndexOf(_wires, __instance);
        if (slot < 0 || (_cuts & (1 << slot)) != 0)
            return;
        _cuts |= 1 << slot;
        _restoreFailed |= !MatchesWires(_watchReset ? _paths : "0123") || BrokenMask() != _cuts;
    }

    // Factoradic index into lexicographic permutations, derived independently of the plugin's string table.
    private static string CablePermutation(int order)
    {
        var free = new List<int> { 0, 1, 2, 3 };
        string result = "";
        foreach (int divisor in new[] { 6, 2, 1, 1 })
        {
            int index = order / divisor;
            order %= divisor;
            result += free[index].ToString();
            free.RemoveAt(index);
        }
        return result;
    }

    private static bool SameWireCard()
    {
        var card = _box.CurrentPuzzle;
        return _box.PuzzleIndexVar.Value == _card && card.Sequence.SequenceEqual(_answer) &&
            card.PostItImage.name == "puzzle" + (_card + 1) && _box.PostItMaterial.mainTexture == card.PostItImage;
    }

    private static IEnumerable<Func<bool>> CheckWires(bool enhanced)
    {
        if (!enhanced)
            BeforeShuffle();
        int order = enhanced ? 1 + (int)(Epoch % 23) : 0;
        _paths = CablePermutation(order);
        Require(_parts?.Length == 16 && !_restoreFailed && (byte)Read(_shuffle, "_order") == order &&
            Vector3.Distance(_box.transform.position, new Vector3(-4.949f, 1.747f, -14.099f)) < .025f,
            "original wiring site and complete pre-shuffle capture");
        Require(MatchesWires(_paths), "four cable colors, intact and broken materials, sixteen original meshes and colliders");
        _card = _box.PuzzleIndexVar.Value;
        _answer = _box.CurrentPuzzle.Sequence.ToArray();
        string sequence = string.Concat(_answer.Select(c => (int)c));
        Require(sequence == new[] { "2103", "2013", "3201", "0321", "1032" }[_card] && SameWireCard() &&
            _wires.All(wire => wire.gameObject.activeSelf && !wire.BrokenCable.activeSelf),
            "native card, colors and physical wires");
        _watchReset = enhanced;
        string colors = string.Concat(_wires.Select(c => (int)c.Cable));
        string details = $"order={order} paths={_paths} card={_card} sequence={sequence} parts=16 colors={colors} " +
            string.Join(";", _wires.Select(c => $"{c.NetworkObjectId}:{c.NetworkBehaviourId}@" +
                c.transform.position.ToString("F3", CultureInfo.InvariantCulture))) + " geometry=" + string.Join(";", _parts.Select(p => p.Signature));
        foreach (var wait in MatchNative("wires", details))
            yield return wait;
    }

    private static IEnumerable<Func<bool>> BiteWires()
    {
        foreach (var wait in Stand(new Vector3(-5.60f, 1.3417f, -14.099f), new Vector3(-1, .52f, 0)))
            yield return wait;
        int mask = 0;
        for (int i = 0; i < 4; i++)
        {
            int color = (int)_answer[i];
            int slot = _paths[color] - '0';
            var cable = _wires[slot];
            Require(_watchReset && MatchesWires(_paths) && SameWireCard() && _cuts == mask && BrokenMask() == mask &&
                cable.Cable == _answer[i], "original path carries expected color before bite " + i);
            foreach (var wait in Aim(cable))
                yield return wait;
            yield return Gate("bite-" + i);
            if (!IsChef)
                Use(cable, Rat);
            yield return Until("native cable progress " + i, () => _box.CurrentCableIndexVar.Value == i + 1 &&
                !cable.gameObject.activeSelf && cable.BrokenCable.activeSelf, 8);
            mask |= 1 << slot;
            Require(SameWireCard() && _box.IsCompleted == (i == 3) && !_restoreFailed &&
                _cuts == mask && BrokenMask() == mask && (_watchReset || i == 3) &&
                MatchesWires(_watchReset ? _paths : "0123") && !Rat.IsStunnedOrDead() &&
                (!Host || _box.CompletedBy == Rat), "physical bite matches puzzle " + i);
            foreach (var wait in MatchNative("bite-" + i, $"color={color} cut={i + 1} path={slot} broken={_cuts}"))
                yield return wait;
        }
    }
}
