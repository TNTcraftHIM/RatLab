using System;
using UnityEngine;

namespace RatLab.API;

/// <summary>当前端实际使用的餐厅布局与原生任务落点。</summary>
internal interface IRestaurantLayout
{
    /// <summary>本端由此插件负责本局原版餐厅布局，包括扩建和隔断。客机回执后可先订阅事件，确认前仍按原图查询。</summary>
    bool Active { get; }

    /// <summary>原餐厅为 0。手选与随机均返回已选中的布局编号，区别于菜单序号和联机房型号。</summary>
    int ReorderLayout { get; }

    /// <summary>角色的碰撞范围是否碰到本局布局增加的水。原版水面和水槽由调用方另查。</summary>
    bool InWater(Bounds body);

    /// <summary>当前布局有相似房间时，给出原房间的本机显示名。其他地点返回 null，继续用原版名称。</summary>
    string RoomName(Location location);

    /// <summary>按本局房型和原任务的候选房间提供替代点与本地化房名。返回 null 时保留原点。
    /// 仅查询，不移动机关。任务模块负责选择目标、实际摆放和复位。</summary>
    string AlternateStation(GameGoal goal, Location room, out Vector3 point);

    /// <summary>本局已确认的扩建库房名，供房主抽签。无相应房型时返回 null。房名不代表微波炉已搬入。</summary>
    string AnnexOvenRoomName { get; }

    /// <summary>扩建库房在本机搭好后通知一次。房主抽签可能早于建房。</summary>
    event Action AnnexReady;

    /// <summary>核实承重面和原件后，将库房微波炉、插头和插座交给调用方统一搬动及复位。
    /// move 接收原件根、目标世界坐标、相对旋转。失败时不调用 move。goal 用于区分该任务的地点行。</summary>
    bool MoveAnnexOven(GameGoal goal, Action<Transform, Vector3, Quaternion> move);

    /// <summary>搬动或复位家具之前，先撤销依附在原件上的任务摆位。</summary>
    event Action Restoring;
}
