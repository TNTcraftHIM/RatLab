using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string SplitModule = "NativeUnfinishedDiner";
    private static Collider[] SplitTwins() => Object.FindObjectsByType<Collider>(FindObjectsInactive.Include,
        FindObjectsSortMode.None).Where(c => c.name == "RatLab · Ghost twin").ToArray();
    private static int SplitHalf => (int)Rooms(SplitModule, "Half");
    private static double SplitClock => Net.ServerTime.Time;
    private static Vector3 SplitFeet => Rat.CharacterController.bounds.center -
        Vector3.up * Rat.CharacterController.bounds.extents.y;

    private static IEnumerable<Func<bool>> RunSplitDiner()
    {
        var west = GameObject.Find("/kruk_round").GetComponentInChildren<MeshRenderer>();
        var east = GameObject.Find("/stoel_thick (14)").transform.Find("Cube.591").GetComponent<MeshRenderer>();
        static bool White(MeshRenderer mesh) => mesh.sharedMaterial.GetFloat("_SurfaceType") == 1f;
        var twins = SplitTwins();
        if (!Active)
        {
            Require(SplitHalf == -1 && !White(west) && !White(east) && twins.Length == 0 &&
                !GameObject.Find("RatLab · Crack") && Rooms(SplitModule, "_driver") == null &&
                Rooms(SplitModule, "_perch") == null && Rooms(SplitModule, "_percher") == null &&
                !((bool)Rooms(SplitModule, "Warned")) && !(bool)Rooms(SplitModule, "Rumbling") &&
                GameObject.Find("/new_bar").GetComponentsInChildren<Collider>().All(c => c.enabled),
                "split geometry and collision overrides cleared on stock replay");
            yield break;
        }

        // Use the same independent clock rule as the scheduled storms. Watch the actual furniture
        // edges instead of advancing the clock, setting a half or issuing a map command.
        var unit = AccessTools.Method(_rooms.GetType("RatLab.Rooms.StormClock", true), "Unit");
        double Due(int n) => 25d * n + 18d + 7d * (double)unit.Invoke(null, new object[] { (long)n });
        bool Matches(int n) => SplitHalf == n && White(east) == (n % 2 == 0) && White(west) != White(east);
        bool RealFixture(MeshRenderer paint)
        {
            bool blank = White(paint);
            var material = paint.sharedMaterial;
            var copies = twins.Where(c => c.transform.root == paint.transform.root).ToArray();
            return material.shader.name == "HDRP/Lit" && material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") == blank &&
                (!blank || Mathf.Abs(material.GetColor("_BaseColor").a - .38f) < .001f) &&
                copies.Length > 0 && copies.All(c => c.enabled && c.gameObject.activeInHierarchy == blank &&
                    c.transform.parent.GetComponent<Collider>().enabled != blank);
        }
        (double Ngo, double Wall) Observe(string phase, int n, double due)
        {
            double time = SplitClock, wall = (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
            bool warned = (bool)Rooms(SplitModule, "Warned");
            Log(FormattableString.Invariant($"SPLIT_STATE phase={phase} half={SplitHalf} east={White(east)} west={White(west)} warned={warned} ngo={time:F4} due={due:F4} wall={wall:F4} twins={twins.Count(c => c.gameObject.activeInHierarchy)}/{twins.Length}"));
            Require(Matches(n) && RealFixture(west) && RealFixture(east) && warned == (phase == "warning") &&
                (phase is "first" or "second" ? Math.Abs(time - due) < .25 : time < due),
                "observed split material, warning and live colliders " + phase);
            return (time, wall);
        }

        int initial = SplitHalf;
        if (Due(initial) < SplitClock + 4)
            initial++;
        yield return Gate("split-half", initial.ToString(CultureInfo.InvariantCulture));
        if (!Host)
            initial = int.Parse(PeerData("split-half"), CultureInfo.InvariantCulture);
        double due = Due(initial);
        yield return Until("initial split geometry", () => Matches(initial) && !(bool)Rooms(SplitModule, "Warned"), 8);
        Observe("initial", initial, due);
        yield return Until("two second warning before actual edge", () => SplitClock >= due - 1.5 && (bool)Rooms(SplitModule, "Warned"), 35);
        Observe("warning", initial, due);
        yield return Until("first real furniture swap", () => Matches(initial + 1), 5);
        var first = Observe("first", initial + 1, due);
        foreach (var wait in SplitContact(initial + 1))
            yield return wait;
        yield return Until("second real furniture swap", () => Matches(initial + 2), 35);
        var second = Observe("second", initial + 2, Due(initial + 1));
        foreach (var wait in SplitContact(initial + 2))
            yield return wait;
        yield return Gate("split-times", FormattableString.Invariant($"{first.Ngo:R}|{first.Wall:R}|{second.Ngo:R}|{second.Wall:R}"));
        var peer = PeerData("split-times").Split('|').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        double server = Math.Max(Math.Abs(first.Ngo - peer[0]), Math.Abs(second.Ngo - peer[2]));
        double wallDiff = Math.Max(Math.Abs(first.Wall - peer[1]), Math.Abs(second.Wall - peer[3]));
        double interval = second.Ngo - first.Ngo;
        Log(FormattableString.Invariant($"SPLIT_PAIR interval={interval:F4} serverMs={server * 1000:F2} wallMs={wallDiff * 1000:F2}"));
        Require(interval is >= 18 and <= 32 && Math.Abs(interval - (Due(initial + 1) - due)) < .25 &&
            server < .25 && wallDiff < .25, "two observed real swaps match the server schedule and peer");
    }

    private static IEnumerable<Func<bool>> SplitContact(int half)
    {
        var body = Rat.CharacterController;
        if (half % 2 == 0)
        {
            var at = new Vector3(12.45f, 0, -6.3f);
            bool found = Physics.Raycast(at + Vector3.up * 2.4f, Vector3.down, out var hit,
                2.4f, 1 << 2, QueryTriggerInteraction.Ignore);
            Require(found && hit.collider.name == "RatLab · Ghost twin" && hit.point.y is > 1.10f and < 1.20f,
                "active twin supports the eastern tabletop");
            if (!IsChef)
                Rat.TeleportTo(hit.point + Vector3.up * .65f, Quaternion.identity);
            bool Standing() => Free && SplitHalf == half && hit.collider.gameObject.activeInHierarchy &&
                FlatDistance(SplitFeet, at) < .15f && Mathf.Abs(SplitFeet.y - hit.point.y) < .06f &&
                (IsChef || body.isGrounded && ReferenceEquals(Rooms(SplitModule, "_perch"), hit.collider));
            yield return Until("replicated mouse lands on white table", Standing, 6);
            var landed = SplitFeet;
            yield return Delay(.65f);
            bool settled = Standing() && Vector3.Distance(SplitFeet, landed) < .05f;
            Log($"SPLIT_TOP half={SplitHalf} owner={!IsChef} at={Position(SplitFeet)} top={Mm(hit.point.y)} settled={settled}");
            Require(settled, "white tabletop holds the mouse without sinking");
            yield return Gate("split-top");
            yield break;
        }

        var start = new Vector3(6.75f, 0, -9.30f);
        var end = new Vector3(4.30f, 0, -9.30f);
        if (!IsChef)
            Rat.TeleportTo(start + Vector3.up * .125f, Quaternion.LookRotation(Vector3.left));
        yield return Until("mouse beside the white bar", () => Vector3.Distance(SplitFeet, start) < .15f &&
            (IsChef || body.isGrounded), 6);
        yield return Gate("split-bar");
        var from = SplitFeet;
        var last = from;
        int samples = 0;
        float step = 0;
        bool inside = false;
        var drive = IsChef ? null : DrivePassage(Lane.Doors, 8, start, end);
        yield return Until("continuous lateral crossing through the bar", () =>
        {
            var p = SplitFeet;
            samples++;
            step = Mathf.Max(step, Vector3.Distance(p, last));
            last = p;
            inside |= p.x is > 5.5f and < 6.1f && Mathf.Abs(p.z - start.z) < .15f;
            if (!Free || SplitHalf != half || Mathf.Abs(p.y) > .12f)
                throw new InvalidOperationException($"Interrupted white crossing {p:F3}.");
            return (IsChef || drive()) && FlatDistance(p, end) < .15f;
        }, 10);
        Log($"SPLIT_CROSS half={SplitHalf} owner={!IsChef} from={Position(from)} to={Position(last)} samples={samples} step={Mm(step)}");
        Require(inside && samples >= 8 && step < .55f && (IsChef || _arrived && _peak < .16f && _distance > 2.2f),
            "mouse crossed the white bar at floor height on movement input");
        yield return Gate("split-through");
    }
}
