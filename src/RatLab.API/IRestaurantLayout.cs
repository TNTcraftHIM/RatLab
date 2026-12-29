using System;

namespace RatLab.API;

/// <summary>当前端实际使用的餐厅布局。0 为原场景，1 换后场，2 排前厅，3 两处都换，4 换后场并将长桌居中。随机时返回抽中的布局。</summary>
public interface IRestaurantLayout
{
    int ReorderLayout { get; }

    /// <summary>当前布局有相似房间时，给出原房间的本机显示名。其他地点返回 null，继续用原版名称。</summary>
    string RoomName(Location location);

    /// <summary>搬动或复位家具之前，先撤销依附在原件上的任务摆位。</summary>
    event Action Restoring;
}
