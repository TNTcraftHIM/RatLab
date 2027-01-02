using System.Collections;
using System.Linq;
using RatLab.API;
using RatLab.Rooms;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 每张图都可能抽到全部任务。实物要在场、脚下有地面、没被新墙埋住；能否走到由各图的走线检查负责。
    private static void ManualMapTasks()
    {
        var stations = Object.FindObjectsByType<NetworkBehaviour>(FindObjectsSortMode.None).OfType<IGameGoalObject>()
            .ToLookup(s => s.GameGoal, s => (NetworkBehaviour)s);
        var goals = GameManager.instance.GetPickableGoals();
        int placed = 0;
        foreach (var goal in goals)
        {
            bool ok = stations[goal].Any();
            foreach (var station in stations[goal])
            {
                // 吹蜡烛由一个不带碰撞的总管记分，只能核对总管在场。
                var shapes = station.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToArray();
                var center = shapes.Length == 0 ? station.transform.position : shapes[0].bounds.center;
                bool floor = shapes.Length == 0 || Physics.RaycastAll(center, Vector3.down, 6, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore).Any(h => !h.rigidbody && !h.transform.IsChildOf(station.transform));
                var wall = shapes.Length == 0 ? null : Physics.OverlapSphere(center, .01f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore).FirstOrDefault(c => !c.transform.IsChildOf(station.transform) &&
                        c.GetComponentsInParent<Transform>().Any(t => t.name.StartsWith("RatLab")));
                ok &= station.IsSpawned && station.gameObject.activeInHierarchy && floor && !wall;
                Room.Trace($"Task {goal} {station.name} at={center:F2} shapes={shapes.Length} spawned={station.IsSpawned} floor={floor} wall={wall?.name}");
            }
            if (ok)
                placed++;
        }
        Check($"map task points placed {placed}/{goals.Count}", goals.Count > 0 && placed == goals.Count);
    }

    // 补画的房名和原版房名一样大。原版房名之间也差一两成，落在它们的范围里就算一致；平面图标题不算房名。
    // 英文名更长，框窄了往往只有英文缩小，所以两种语言都量。
    private static IEnumerator ManualMapNames()
    {
        string language = TextTable.Language;
        var map = MinimapCamera.instance.transform.parent;
        try
        {
            foreach (var target in new[] { "English", "Chinese (Simplified)" })
            {
                if (TextTable.Language != target)
                    SokLoc.instance.SetLanguage(target);
                yield return null;
                yield return null;
                var native = map.GetComponentsInChildren<TextMeshPro>()
                    .Where(t => t.transform.parent == map && t.name != "Text (TMP) (6)").Select(Size).ToArray();
                var names = map.GetComponentsInChildren<TextMeshPro>().Where(t => t.name == "RatLab · Map label").ToArray();
                Check($"added room names fit the native sizes {native.Min():F2}..{native.Max():F2}, got " +
                    string.Join(", ", names.Select(t => $"{t.text} {Size(t):F2}")),
                    names.All(t => Size(t) > native.Min() * .99f && Size(t) < native.Max() * 1.01f));
            }
        }
        finally
        {
            if (TextTable.Language != language)
                SokLoc.instance.SetLanguage(language);
        }

        static float Size(TextMeshPro t) => t.fontSize * t.transform.lossyScale.y;
    }

    // 直达与选课共用实物检查。复位后连停用的场景根也不应残留。
    private static void ManualMapFixtures(int layout)
    {
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        var variants = roots.Where(o => o && o.name is NativeStormCycle.RootName
            or NativeMirrorHall.RootName or NativeFloodedBistro.RootName or NativeClosingTime.RootName
            or NativeUnfinishedDiner.RootName).ToArray();
        var table = GameObject.Find("ReadyTable (6)");
        var ink = GameObject.Find("Minimap/RatLab · Floor plan");
        if (layout == 0)
        {
            Check("restaurant variants release their roots and restore the window table",
                variants.Length == 0 && NativeMirrorFigures.Count == 0 && !ink && table && Near(table.transform.position, new Vector3(7.805f, 1.13f, 7.4f)));
            return;
        }

        var gift = roots.FirstOrDefault(o => o && o.name == "ActiveForHolidays")?.transform.Find("gift1 (4)");
        var theme = GameManager.instance.LevelThemeVar.Value;
        Check($"restaurant variant {layout} uses the {theme} scene", gift &&
            theme is LevelTheme.Regular or LevelTheme.Holidays && gift.gameObject.activeInHierarchy == (theme == LevelTheme.Holidays));
        var root = variants.Length == 1 ? variants[0] : null;
        var lesson = PracticeCatalog.Current;
        // 血月不动场地，平面图上什么也不画。
        Check($"restaurant variant {layout} has one local root and Tab lines without a title",
            root && root.activeInHierarchy && !root.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) &&
            !root.GetComponentInChildren<Rigidbody>(true) && lesson != null && (layout == NativeStormCycle.Layout ? !ink :
            ink && !ink.GetComponentsInChildren<TextMeshPro>().Any(t => t.text == lesson.Title)));
        if (!root)
            return;

        Transform Group(string name) => root.transform.Find(name);
        static bool Visible(Transform group) => group &&
            group.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && !r.forceRenderingOff);
        // 气氛靠窗外的月光。整屏的颜色离原样不超过 5%。
        void Moonlit()
        {
            var moons = root.GetComponentsInChildren<Light>().Where(l => l.isActiveAndEnabled && l.type == LightType.Directional).ToArray();
            var volume = root.GetComponentInChildren<Volume>();
            var tint = volume.sharedProfile.TryGet(out ColorAdjustments grade) ? grade.colorFilter.value : Color.white;
            Check($"one moon shines through the windows of variant {layout} without a colour sheet, filter={tint}", moons.Length == 1 &&
                moons[0].shadows != LightShadows.None && tint is { r: >= .95f and <= 1.05f, g: >= .95f and <= 1.05f, b: >= .95f and <= 1.05f });
        }
        static bool Solid(Transform group) => Visible(group) &&
            group.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger);
        switch (layout)
        {
            case 17:
                var candles = Group(NativeStormCycle.DarkGroupName + "/" + NativeStormCycle.CandlesGroupName);
                var lights = Group(NativeStormCycle.DarkGroupName + "/" + NativeStormCycle.LightsGroupName);
                Check("blood moon keeps 62 candles and 12 lights out of sight until thunder", NativeStormCycle.Active &&
                    candles && candles.childCount == 62 && !candles.gameObject.activeInHierarchy && !root.GetComponentInChildren<Collider>(true) &&
                    lights && lights.GetComponentsInChildren<Light>(true).Length == 12 && !lights.gameObject.activeInHierarchy);
                break;
            case 22:
                var above = Group(NativeMirrorRoom.GroupName);
                Check("mirror hall moves the window table and hangs a whole room above without collision", NativeMirrorHall.Active &&
                    Visible(above) && above.childCount >= 400 && !above.GetComponentInChildren<Collider>(true) &&
                    table && Near(table.transform.position, new Vector3(8.03f, 1.13f, 7.25f)));
                var street = Group(NativeMirrorStreet.GroupName);
                Check("mirror hall folds the street into the sky without collision or lights", Visible(street) &&
                    street.GetComponentsInChildren<MeshRenderer>().Length >= 40 && !street.GetComponentInChildren<Collider>(true) &&
                    !street.GetComponentInChildren<Light>(true));
                Moonlit();
                break;
            case 23:
                var water = Group(NativeFloodedBistro.WaterName);
                Check("sinking bistro has one water sheet and nothing solid", NativeFloodedBistro.Active &&
                    Visible(water) && !root.GetComponentInChildren<Collider>(true));
                Check("sinking bistro floats on a sea instead of the street", Visible(Group(NativeFloodSea.SeaName)) &&
                    Visible(Group(NativeFloodSea.SkyName)) && !GameObject.Find("gracht").GetComponent<Renderer>().enabled);
                Moonlit();
                break;
            case 16:
                Check("closing time combines the open kitchen and moving furniture",
                    NativeOpenKitchen.Active && NativeClosingTime.Active && Solid(Group(NativeClosingTime.TableGroupName)) &&
                    Solid(Group(NativeClosingTime.ChairGroupName)) && Solid(Group(NativeClosingTime.RampGroupName)));
                break;
            case 24:
                Check("unfinished diner draws its crack without collision and splits the furniture in two",
                    NativeUnfinishedDiner.Active && Visible(Group(NativeUnfinishedDiner.CrackName)) &&
                    !root.GetComponentInChildren<Collider>(true) && NativeUnfinishedDiner.Count(true) > 0 &&
                    NativeUnfinishedDiner.Count(false) > 0 &&
                    table && Near(table.transform.position, new Vector3(7.805f, 1.13f, 7.4f)));
                break;
        }
    }
}
