using Unity.Netcode;
using UnityEngine;

namespace RatLab.API;

/// <summary>一次按键。内容由按的人报来，房主只核对过格式，距离和视线由 <c>OnUse</c> 自己判断。</summary>
public readonly struct RoleUse
{
    internal RoleUse(Vector3 eye, Vector3 aim, NetworkObject target, int presses)
    {
        Eye = eye;
        Aim = aim;
        Target = target;
        Presses = presses;
    }

    /// <summary>按下时镜头在哪。</summary>
    public Vector3 Eye { get; }

    /// <summary>按下时朝哪看，长度是 1。</summary>
    public Vector3 Aim { get; }

    /// <summary>按下时 <c>RoleView.Target</c> 选中的对象。没选中或已经不在场时是 null。</summary>
    public NetworkObject Target { get; }

    /// <summary>被厨师抱着时，这是这一抱的第几下，从 1 数起。没被抱着是 0。</summary>
    public int Presses { get; }
}
