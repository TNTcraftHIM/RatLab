using BepInEx;

namespace RatLab.Practice;

// 与单人练习共用本地房间，但启动标记、入口和检查参数互不通用。
[BepInPlugin(Id, "Rat Lab Test Room", BuildInfo.Version)]
public sealed partial class Room
{
    private const string Id = "ratlab.testroom";
    private const string LaunchFlag = "-ratlab-test-room", Marker = ".ratlab-test-room";
    private const string CheckFlag = "-ratlab-test-room-check";
    internal static bool Hub => true;

    private void OpenTestRoom()
    {
        TestCatalog.Enter(0, 0);
        PracticeHub.Show();
        if (!_checking || _checksStarted)
            return;
        _checksStarted = true;
        StartCoroutine(TestRoomChecks.Run());
    }
}
