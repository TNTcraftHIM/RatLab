using System.IO;
using RatLab.MapLoader;

namespace RatLab.Rooms;

// 旧练习课可按名字打开副本 Layouts 里的图，不读联机房主配置。
internal static partial class RoomTemplates
{
    internal static bool TryLoad(int seed, string name, out RoomPlan plan, out string warning, string root)
    {
        plan = null;
        if (!RoomFile.IsValidName(name))
        {
            warning = "Invalid layout name.";
            return false;
        }
        if (!DirectoryReady(root, out var error) ||
            !RoomFile.TryLoadFile(Path.Combine(root, "Layouts", name + ".room"), out var layout, out error, name))
        {
            warning = error.Message;
            return false;
        }
        plan = RoomPlan.FromLayout(seed, layout);
        warning = string.Empty;
        return true;
    }
}
