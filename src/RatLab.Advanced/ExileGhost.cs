using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>各端只在放逐起点留一帧原鼠的外观。厨师仍在餐厅，仅读取其灯光材质。</summary>
internal static class ExileGhost
{
    private static readonly Dictionary<(Material Source, bool Skin), Material> Copies = new();
    private static GameObject _rat;
    private static StandIn _pose;
    private static double _until;
    private static ulong _actor;

    internal static void Show(ExileState state)
    {
        if (state.Kind == ExileKind.None)
        {
            Clear();
            return;
        }
        if (_rat && _until == state.Until && _actor == state.Rat)
            return;
        if (_until != 0)
            Clear();

        try
        {
            // 角色模型可能晚于放逐帧到达。下帧补烘焙时仍要使用房主记录的餐厅坐标。
            if (!DuelGhost.FindActors(state.Chef, state.Rat, out var chef, out var rat))
                return;
            _until = state.Until;
            _actor = state.Rat;
            _rat = new GameObject("RatLab · Exile Rat Ghost");
            var anchor = _rat.transform;
            anchor.SetPositionAndRotation(new Vector3(state.RatX, state.RatY, state.RatZ),
                Quaternion.Euler(0, state.RatYaw, 0));
            _pose = StandIn.Mirror(anchor, rat);
            anchor.localScale = rat.AllVisuals.lossyScale;
            if (!DuelGhost.Fade(_rat, chef.FlashlightLightOff, Copies))
                Clear();
        }
        catch (System.Exception error)
        {
            // 本机留影失败不能中断拥有端的传送或回程。
            Clear();
            Debug.LogException(error);
        }
    }

    internal static void Clear()
    {
        DuelGhost.ClearRat(ref _rat, ref _pose, Copies);
        _actor = 0;
        _until = 0;
    }
}
