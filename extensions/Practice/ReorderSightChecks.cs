using System.Collections;
using System.Linq;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 先用真实角色视角确认剔除格和朝向，再测临时藏起目标前后的像素差。转头时不挪动角色。
    private static IEnumerator ReorderSight(string id, PlayerController actor, Vector3 start, Vector3 target,
        Transform focus, float turn = 0)
    {
        if (turn != 0 && actor is RatController mouse)
            mouse.FirstPersonCameraPosition.Rotate(Vector3.up, turn, Space.World);
        else
        {
            ReorderPosition(actor, start, target - start);
            yield return Delay(.28f);
            if (actor is RatController rat)
                rat.FirstPersonCameraPosition.LookAt(target);
            else
                Exercises.AimAtPrint(target);
        }
        yield return ReorderView(id, actor);
        var camera = GameCamera.instance.Cam.transform;
        var eye = camera.position;
        Check(id + " grounded first-person view from the intended cell",
            Mathf.Abs(eye.x - start.x) < .2f && Mathf.Abs(eye.z - start.z) < .2f && eye.y is > 0 and < 3.5f &&
            actor.CharacterController.isGrounded && Mathf.Abs(Vector3.Angle(camera.forward, target - eye) - turn) < 3);
        ReorderVisible(id, focus);
    }

    // 洗杯后廊和开放厨房都有两扇常开门。跨过 x=4 时，旧烘焙数据会把门后的原物件剔掉。
    private static IEnumerator AlleySight(RatController rat)
    {
        var racks = new[] { 2, 6, 9 }.Select(i => GameObject.Find($"/stellingkast ({i})")).ToArray();
        var bulb = GameObject.Find("/Lamp (6)/Sphere")?.GetComponent<MeshRenderer>();
        var radiator = GameObject.Find("/radiator (2)");
        if (!bulb || !radiator || racks.Any(r => !r))
        {
            Check("alley original storage racks, lamp and washroom radiator present", false);
            yield break;
        }
        // 贴近巷内 8 号架南沿，从 9 号架脚旁看清 2 号架。跨格后不再移步，转过同一排层板。
        var fixtures = racks.SelectMany(r => r.GetComponentsInChildren<MeshRenderer>(true)).Append(bulb).ToArray();
        const float boundary = 4f, pan = 22f;
        IEnumerator Storage(string id, float x, float turn = 0)
        {
            var start = new Vector3(x, 0, -16.96f);
            var shelf = new Vector3(-1.77f, 1.32f, -19.68f);
            var aim = start + Quaternion.Euler(0, -pan, 0) * (shelf - start);
            yield return ReorderSight(id, rat, start, aim, racks[0].transform, turn);
            float eyeX = GameCamera.instance.Cam.transform.position.x;
            Check(id + " stays on the expected side of the storage cell boundary",
                x < boundary ? eyeX < boundary : eyeX > boundary);
            Check(id + " original racks and lamp stay enabled", fixtures.All(m =>
                m && m.enabled && !m.forceRenderingOff && m.gameObject.activeInHierarchy));
        }
        // 原版开局随机关灯，暗处的暖气片与背墙几乎同色。只在取景时打开这两室的原生开关。
        var lamps = new[] { bulb.GetComponentInParent<Lamp>(), GameObject.Find("/ToiletLamp")?.GetComponent<Lamp>() };
        var switches = Object.FindObjectsByType<LightSwitchInteractable>(FindObjectsSortMode.None)
            .Where(s => s.LinkedLamps.Any(lamp => lamp && lamps.Contains(lamp))).ToArray();
        var off = switches.Where(s => !s.LightOnVar.Value).ToArray();
        Room.Trace($"Alley switches initially off: {string.Join(", ", off.Select(s => s.name))}");
        try
        {
            foreach (var control in off)
                control.ToggleLightServerRpc();
            yield return null;
            Check("both original room lights illuminate the alley sight checks", switches.Length == 2 &&
                switches.All(s => s.LightOnVar.Value) && lamps.All(l => l && l.MyLight && l.MyLight.isActiveAndEnabled));
            yield return Storage("storage-near", boundary - .08f);
            yield return Storage("storage-far", boundary + .08f);
            yield return Storage("storage-turn", boundary + .08f, 2 * pan);
            // 从走廊另一端向东看洗手间对墙。水槽和圆凳在两图都已移动。
            yield return ReorderSight("washroom-radiator", rat, new(3.8f, 0, -13.45f),
                new(11.65f, .6f, -12.88f), radiator.transform);
        }
        finally
        {
            foreach (var control in off)
                if (control && control.IsSpawned && control.LightOnVar.Value)
                    control.ToggleLightServerRpc();
        }
        yield return null;
        Check("alley sight checks restore the original light switches",
            switches.All(s => s.LightOnVar.Value != off.Contains(s)));
    }
}
