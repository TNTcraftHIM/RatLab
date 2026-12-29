using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>每条原路径保留整线、断线、铜头和碰撞。提示与判题共用 Cable，整线和断线共用该色原材质。</summary>
internal static class WireShuffle
{
    // 按红、蓝、绿、紫读。每位是该色所在的原路径，路径编号取自开局前的 Cable。
    private static readonly string[] Paths =
    {
        "0123", "0132", "0213", "0231", "0312", "0321",
        "1023", "1032", "1203", "1230", "1302", "1320",
        "2013", "2031", "2103", "2130", "2301", "2310",
        "3012", "3021", "3102", "3120", "3201", "3210"
    };

    private static ElectricalBox _box;
    private static Wire[] _original;
    private static byte _order;

    internal static bool Apply(byte order)
    {
        if (order >= Paths.Length)
            return false;
        if (order == 0)
        {
            Reset();
            return true;
        }

        var net = NetworkManager.Singleton;
        var game = GameManager.instance;
        if (!net || !net.IsConnectedClient || net.ShutdownInProgress || !game ||
            !game.IsSpawned || game.NetworkManager != net || game.CurrentLevel.Id != LevelId.Restaurant)
        {
            Reset();
            return false;
        }
        if (!_box || !_box.IsSpawned || _box.NetworkManager != net)
        {
            Reset();
            var box = Object.FindAnyObjectByType<ElectricalBox>();
            if (!box || !box.IsSpawned || box.NetworkManager != net || !Capture(box, out var snapshot))
                return false;
            _box = box;
            _original = snapshot;
        }
        if (_order == order)
            return true;

        for (int color = 0; color < _original.Length; color++)
        {
            int slot = Paths[order][color] - '0';
            if (!_original[slot].Set((CableColor)color, _original[color].Paint))
            {
                Reset();
                return false;
            }
        }
        _order = order;
        return true;
    }

    internal static void Reset()
    {
        if (_original == null)
            return;
        for (int slot = 0; slot < _original.Length; slot++)
            _original[slot].Set((CableColor)slot, _original[slot].Paint);
        _original = null;
        _box = null;
        _order = 0;
    }

    // 客机可能先收到咬断事件。完整路径和断线都要查找，显隐始终由原版控制。
    private static bool Capture(ElectricalBox box, out Wire[] snapshot)
    {
        snapshot = new Wire[4];
        var cables = box.GetComponentsInChildren<CutCableInteractable>(true);
        if (cables.Length != snapshot.Length)
            return false;
        foreach (var cable in cables)
        {
            if (!cable || !cable.IsSpawned || cable.NetworkManager != box.NetworkManager || !cable.BrokenCable ||
                !cable.TryGetComponent<MeshRenderer>(out var whole) ||
                !cable.BrokenCable.TryGetComponent<MeshRenderer>(out var broken))
                return false;
            int color = (int)cable.Cable;
            var paint = whole.sharedMaterial;
            if (color is < 0 or > 3 || snapshot[color].Cable || !paint || broken.sharedMaterial != paint)
                return false;
            foreach (var saved in snapshot)
                if (saved.Paint == paint)
                    return false;
            snapshot[color] = new Wire(cable, whole, broken, paint);
        }
        return true;
    }

    private readonly struct Wire
    {
        public readonly CutCableInteractable Cable;
        public readonly Material Paint;
        private readonly MeshRenderer _whole, _broken;

        public Wire(CutCableInteractable cable, MeshRenderer whole, MeshRenderer broken, Material paint)
        {
            Cable = cable;
            _whole = whole;
            _broken = broken;
            Paint = paint;
        }

        public bool Set(CableColor color, Material paint)
        {
            if (Cable)
                Cable.Cable = color;
            if (_whole && paint && _whole.sharedMaterial != paint)
                _whole.sharedMaterial = paint;
            if (_broken && paint && _broken.sharedMaterial != paint)
                _broken.sharedMaterial = paint;
            return Cable && _whole && _broken && paint && _whole.sharedMaterial == paint && _broken.sharedMaterial == paint;
        }
    }
}
