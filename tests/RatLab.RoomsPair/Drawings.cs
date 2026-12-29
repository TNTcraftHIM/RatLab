using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static LevelTheme DrawingTheme => _round == 2 ? LevelTheme.Holidays : LevelTheme.Regular;
    private static int DrawingNumber => MixDrawing || MissingDrawingOffer ? 1 : _round;

    private static void VerifyDrawingOffer()
    {
        var sync = Rooms("RoomsPlugin", "_sync");
        Require(sync != null && (int)Rooms("RoomSync", "Size") == 6 && (byte)Read(sync, "_shortcut") == 0 &&
            (bool)Read(sync, "Offered") && (int)Read(sync, "OfferBytes") == 6 &&
            (int)Read(sync, "Seed") == 1_000_000 + DrawingNumber && (int)Rooms("RoomsPlugin", "DrawingChoice") == DrawingNumber,
            "host offered a six-byte built-in drawing");
        Log($"DRAWING OFFER mode=0 bytes=6 code={Read(sync, "Seed")}");
    }

    private static void VerifyDrawing(object plan, IEnumerable<object> edges)
    {
        var sync = Rooms("RoomsPlugin", "_sync");
        string name = (string)Read(plan, "LayoutName");
        int code = (int)Read(plan, "Seed"), local = (int)Rooms("RoomsPlugin", "DrawingChoice");
        int count = (int)Read(sync, "BuiltCount");
        Require(local == (Host ? DrawingNumber : 0) && code == 1_000_000 + DrawingNumber &&
            name == new[] { "Quayside", "TwinLocks", "Switchback" }[DrawingNumber - 1] &&
            Rooms("BranchRound", "Remix") == null && (bool)Read(sync, "Released") && !Canvas.ShowLoadingScreen &&
            count == (Host ? 2 : 1), "host-only choice, both drawings released");
        Log($"DRAWING LIVE name={name} code={code} local={local} built={count} mask={Canvas.ShowLoadingScreen}");
        DrawingGeometry(edges, DrawingNumber == 2 ? 4 : 5, DrawingNumber == 1 ? 21 : 22);
    }

    private static void DrawingGeometry(IEnumerable<object> edges, int bellCell, int sinkCell)
    {
        // 独立用世界坐标验证两端的原生机关、地板和实际控制器净空。此处不代替实走证据。
        static Vector3 Cell(int i) => new(39f + 3.6f * (i % 6), 1f, 53.4f - 3.6f * (i / 6));
        Vector3 bell = Cell(bellCell), sink = Cell(sinkCell);
        Require(Vector3.Distance(_bell.transform.position, bell + new Vector3(0, .511f, 1.025f)) < .025f &&
            Vector3.Distance(_sink.transform.position, sink + new Vector3(.47f, .2332f, -1.405f)) < .025f &&
            Vector3.Distance(Game.RatCage.transform.position, Cell(17) + Vector3.right * .84f) < .05f,
            "drawing stations and cage match cell offsets");
        var root = (GameObject)Rooms("RoomsGeometry", "Root");
        bool Structure(RaycastHit hit) => hit.collider.transform.IsChildOf(root.transform);
        bool Floor(int i) => Physics.RaycastAll(Cell(i) + Vector3.up * .3f, Vector3.down, .4f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            .Any(h => Structure(h) && h.normal.y > .99f && Mathf.Abs(h.point.y - 1f) < .005f);
        int floors = Enumerable.Range(0, 24).Count(Floor), tests = 0;
        foreach (var edge in edges)
        {
            int from = (int)Read(edge, "A"), to = (int)Read(edge, "B"), kind = Convert.ToInt32(Read(edge, "Kind"));
            var a = Cell(from);
            var b = Cell(to);
            var heading = (b - a).normalized;
            bool Wall(float height) => Physics.RaycastAll((a + b) * .5f - heading * .35f + Vector3.up * height, heading,
                .7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(Structure);
            int measured = Wall(.20f) ? 3 : Wall(1.25f) ? 2 : Wall(2.8f) ? 1 : 0;
            bool Clear(CharacterController cc)
            {
                // 远端身体的控制器可能禁用，使用相同的胶囊尺寸和世界缩放。
                var scale = cc.transform.lossyScale;
                float radius = cc.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                float height = cc.height * Mathf.Abs(scale.y);
                if (radius < .01f || height < .05f)
                    throw new InvalidOperationException("Inactive drawing controller has no shape");
                var bottom = a + Vector3.up * (radius + .02f);
                var top = bottom + Vector3.up * Mathf.Max(0, height - 2 * radius);
                return !Physics.CapsuleCastAll(bottom, top, radius, heading, 3.6f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore).Any(h => Structure(h) ||
                        h.collider.transform.IsChildOf(_sink.transform) || h.collider.transform.IsChildOf(_bell.transform) ||
                        h.collider.transform.root.name == "RatLab · Station furniture");
            }
            bool rat = Clear(Rat.CharacterController), chef = Clear(Chef.CharacterController);
            if (measured != kind || rat != (kind != 3) || chef != (kind < 2))
                throw new InvalidOperationException($"Drawing {from}-{to}: plan={kind} ray={measured} rat={rat} chef={chef}");
            tests++;
        }
        Require(floors == 24 && tests == 38, "drawing floors and controller clearances");
        Log($"DRAWING SHAPE floors={floors} edges={tests} mismatch=0");
    }
}
