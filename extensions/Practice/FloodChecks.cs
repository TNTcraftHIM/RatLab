using System.Collections;
using System.Linq;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 门槛先由原版动画落脚，再看速度和水面。这里只给移动输入，水花全由真实脚步喷出。
    private static IEnumerator CheckFloodSplash()
    {
        var drops = GameObject.Find(NativeFloodedBistro.RootName).transform.Find(NativeFloodSplash.DropsName)
            .GetComponent<ParticleSystem>();
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        // 吧台到前厅之间没有家具的一条直路，也是厨师绕开木箱的通道。
        var lane = new Vector3(3.4f, 0f, -4.2f);
        int splashes = 0, frames = 0;

        IEnumerator Go(PlayerController actor, Vector3 start, Vector3 heading, string preview = null)
        {
            ReorderPosition(actor, start, heading);
            yield return Delay(.5f);
            var from = actor.CharacterController.transform.position;
            splashes = frames = 0;
            int previous = drops.particleCount;
            bool shot = false;
            DrillInput.Move = Vector2.up;
            for (float until = Time.time + 1.2f; Time.time < until; frames++)
            {
                yield return null;
                if (drops.particleCount > previous)
                    splashes++;
                previous = drops.particleCount;
                if (preview == null || shot || splashes < 3)
                    continue;
                shot = true;
                Snapshot(preview);
            }
            DrillInput.Move = Vector2.zero;
            float moved = LayoutDrills.Flat(actor.CharacterController.transform.position - from).magnitude;
            Room.Trace($"Flood {actor.name} moved={moved:F2}m in 1.2s splashes={splashes} frames={frames}");
            yield return Delay(.5f);
        }

        if (!rat.IsControlled)
            ReorderLab.SwitchSide();
        yield return Go(rat, lane, Vector3.right);
        Check("walking rat leaves the flood water quiet", splashes == 0);
        rat.IsSprinting = true;
        yield return Go(rat, lane, Vector3.right, "flood-rat-run");
        Check($"running rat splashes once per step, got {splashes} in {frames} frames", splashes is >= 3 and <= 14);
        // 宴会长桌高过水面，同样的速度不该有水花。
        var top = GameObject.Find("BigTable").transform.Find("ReadyTable (12)/table_rectangular (3)").GetComponent<Renderer>().bounds;
        rat.IsSprinting = true;
        yield return Go(rat, new Vector3(top.min.x + .15f, top.max.y, top.min.z + .1f), Vector3.forward);
        Check("running on a tabletop above the water stays dry", splashes == 0);
        rat.IsSprinting = false;

        ReorderLab.SwitchSide();
        chef.MovementStateVar.Value = ChefMovementState.Crouching;
        yield return Go(chef, lane, Vector3.right);
        Check("crouching chef leaves the flood water quiet", splashes == 0);
        chef.MovementStateVar.Value = ChefMovementState.Default;
        yield return Go(chef, lane, Vector3.right, "flood-chef-walk");
        Check($"striding chef splashes once per step, got {splashes} in {frames} frames", splashes is >= 2 and <= 6);
        ReorderLab.SwitchSide();
        yield return ReorderBookView("flood");
    }
}
