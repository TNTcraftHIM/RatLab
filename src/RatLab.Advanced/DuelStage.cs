using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>各端各建一间静态房。出生点是脚底，角色与武器的回收由各自的调用方负责。</summary>
internal static class DuelStage
{
    private static GameObject _root;
    private static Vector3 Center => new(96, 1, 112);
    internal static Vector3 ChefSpawn => Center + new Vector3(0, 0, -3.35f);
    internal static Vector3 RatSpawn => Center + new Vector3(-2.86f, 0, 1.87f);
    internal static float ChefYaw => 0f;
    internal static float RatYaw => 0f;

    // 射击视点按固定边界核验，不依赖本机建场进度。
    internal static bool Contains(Vector3 point)
    {
        var p = point - Center;
        return Mathf.Abs(p.x) <= 4 && Mathf.Abs(p.z) <= 5 && p.y >= -.1f && p.y <= 4.4f;
    }

    internal static bool Ensure()
    {
        if (_root)
            return true;
        try
        {
            _root = new GameObject("RatLab · Duel");
            _root.SetActive(false);
            _root.transform.position = Center;
            DuelStageRoom.Build(_root.transform);
            _root.SetActive(true);
            Physics.SyncTransforms();
            return true;
        }
        catch (Exception error)
        {
            Clear();
            Debug.LogException(error);
            return false;
        }
    }

    internal static void Clear()
    {
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        _root = null;
    }
}
