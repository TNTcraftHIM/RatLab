namespace RatLab.API;

/// <summary>保留原版任务的餐厅改图。房主在提议和确认地图时分别查询，客机不裁决。</summary>
public interface IRestaurantRules
{
    /// <summary>按当前预设和本次连接的上报判断能否改图。查询不修改预设，也不启动对局。</summary>
    bool AllowsLayoutChanges { get; }
}
