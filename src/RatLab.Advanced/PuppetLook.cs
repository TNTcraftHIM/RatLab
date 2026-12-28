using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>傀儡师只借皮肤和帽子。动作、表情、眼睛和视角都跟随自己的原生模型。</summary>
[HarmonyPatch]
internal static class PuppetLook
{
    private static readonly List<Renderer> Hidden = new();
    private static RatController _actor, _shell;
    private static int _skin;
    private static Renderer[] _hat;

    // PlayerController.Update 每帧传入本人的帽子。只换这次调用的编号，
    // 原版负责去重、耳朵和第一人称显隐，解除后仍按本人的帽子更新。
    [HarmonyPrefix, HarmonyPatch(typeof(HatHolder), nameof(HatHolder.SetIndex))]
    private static void Hat(HatHolder __instance, ref int id)
    {
        if (Puppet.Active && Puppet.Actor.HatHolder == __instance)
            id = Puppet.Shell.HatIndexVar.Value;
    }

    public static void Tick()
    {
        var actor = Puppet.Actor;
        var shell = Puppet.Shell;
        if (!Puppet.Active || actor == shell ||
            !actor.RatAnimation || !shell.RatAnimation || !shell.AllVisuals)
        {
            Reset();
            return;
        }

        var model = actor.RatAnimation;
        if (_actor != actor || _shell != shell)
        {
            Reset();
            _actor = actor;
            _shell = shell;
            _skin = model.RatMaterials.IndexOf(model.GetRatMaterial());
            Hide(shell.AllVisuals.GetComponentsInChildren<Renderer>(true));
        }

        // 帽子可能晚于配对到达。新帽是独立生成的渲染器。
        var hat = shell.HatHolder ? shell.HatHolder.HatRenderers : null;
        if (_hat != hat)
        {
            _hat = hat;
            if (hat != null)
                Hide(hat);
        }
        var material = shell.RatAnimation.GetRatMaterial();
        if (model.GetRatMaterial() != material)
        {
            int skin = model.RatMaterials.IndexOf(material);
            if (skin >= 0)
                model.SetSkin(skin);
        }
    }

    private static void Hide(Renderer[] parts)
    {
        foreach (var part in parts)
            if (part && !part.forceRenderingOff)
            {
                part.forceRenderingOff = true;
                Hidden.Add(part);
            }
    }

    public static void Reset()
    {
        if (ReferenceEquals(_actor, null))
            return;
        if (_actor && _actor.RatAnimation && _skin >= 0)
            _actor.RatAnimation.SetSkin(_skin);
        foreach (var part in Hidden)
            if (part)
                part.forceRenderingOff = false;
        Hidden.Clear();
        _actor = _shell = null;
        _hat = null;
    }
}
