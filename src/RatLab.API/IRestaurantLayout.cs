using System;

namespace RatLab.API;

/// <summary>当前端已搬动的原餐厅。1 为后场，2 为前厅，3 为两处；0 沿用原场景。</summary>
public interface IRestaurantLayout
{
    int ReorderLayout { get; }

    /// <summary>搬动或复位家具之前，先撤销依附在原件上的任务摆位。</summary>
    event Action Restoring;
}
