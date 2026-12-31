using System.Runtime.CompilerServices;

// 原餐厅的房型和任务落点在随包模块间协作，不属于外部地图文件接口。
[assembly: InternalsVisibleTo("RatLab.Advanced")]
[assembly: InternalsVisibleTo("RatLab.Config")]
[assembly: InternalsVisibleTo("RatLab.QoL")]
[assembly: InternalsVisibleTo("RatLab.Rooms")]
[assembly: InternalsVisibleTo("RatLab.Smoke")]
