using System.Linq;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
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
        Check($"restaurant variant {layout} has one local root and a matching Tab label",
            root && root.activeInHierarchy && !root.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) &&
            !root.GetComponentInChildren<Rigidbody>(true) && ink && lesson != null &&
            ink.GetComponentsInChildren<TextMeshPro>().Any(t => t.isActiveAndEnabled && t.text == lesson.Title));
        if (!root)
            return;

        Transform Group(string name) => root.transform.Find(name);
        static bool Visible(Transform group) => group &&
            group.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && !r.forceRenderingOff);
        static bool Solid(Transform group) => Visible(group) &&
            group.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger);
        switch (layout)
        {
            case 17:
                var candles = Group(NativeStormCycle.CandlesGroupName);
                var lights = Group(NativeStormCycle.LightsGroupName);
                Check("blood moon illuminates 52 floating candles without collision", NativeStormCycle.Active &&
                    Visible(candles) && candles.childCount == 52 && !root.GetComponentInChildren<Collider>(true) &&
                    lights && lights.GetComponentsInChildren<Light>(true).Length == 8);
                break;
            case 22:
                var ceiling = Group(NativeMirrorHall.CeilingGroupName);
                Check("mirror hall moves the window table and leaves ceiling copies intangible", NativeMirrorHall.Active &&
                    Visible(ceiling) && ceiling.childCount >= 30 && !ceiling.GetComponentInChildren<Collider>(true) &&
                    table && Near(table.transform.position, new Vector3(8.03f, 1.13f, 7.25f)));
                break;
            case 23:
                var water = Group(NativeFloodedBistro.WaterGroupName);
                var stones = Group(NativeFloodedBistro.StonesGroupName);
                Check("flooded bistro has shallow water and six solid decks", NativeFloodedBistro.Active &&
                    Visible(water) && water.childCount == 4 && !water.GetComponentInChildren<Collider>(true) &&
                    Visible(stones) && stones.GetComponentsInChildren<BoxCollider>().Count(c =>
                        c.enabled && !c.isTrigger && Mathf.Abs(c.bounds.max.y - .36f) < .005f) == 6);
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
