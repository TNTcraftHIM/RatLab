using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 开发时给药夹拍短片，不随模组发布。画面按真实时间录，倒计时走多快片子里就是多快。
// 启动参数：-ratlab-verify -ratlab-poison-trap-film。每个镜头存成游戏副本 film 目录下的一个 mp4。
internal static partial class RoomChecks
{
    [HarmonyPatch(typeof(RoomChecks), nameof(Run))]
    private static class PoisonFilmEntry
    {
        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-poison-trap-film") || Room.HasArg("-ratlab-poison-trap-look");

        [HarmonyPostfix]
        private static void Swap(ref IEnumerator __result) =>
            __result = Room.HasArg("-ratlab-poison-trap-look") ? ProbePoisonLook() : FilmPoisonTrap();
    }

    // 找药痕怎么摆才看得见：同一只抹了药的夹子，换高度和大小，从厨师和老鼠两边各拍一张。
    private static IEnumerator ProbePoisonLook()
    {
        yield return new WaitForSecondsRealtime(.8f);
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        DrillInput.Move = Vector2.zero;
        Room.Select(Course.Traps);
        yield return Delay(.85f);
        var trap = Exercises.PracticeTrap;
        yield return CoatTrap(chef, null);
        var mark = trap.NetworkObject.transform.Cast<Transform>().Select(t => t.GetComponent<Unity.Netcode.NetworkObject>())
            .First(o => o);
        var projector = mark.GetComponent<UnityEngine.Rendering.HighDefinition.DecalProjector>();
        var size = projector.size;
        Room.Trace($"LOOK projector size={size:F3} pivot={projector.pivot:F3} scaleMode={projector.scaleMode} fade={projector.fadeFactor:F2} " +
            $"layers={projector.decalLayerMask} material={projector.material.name} shader={projector.material.shader.name} " +
            $"draw={projector.drawDistance:F1} angle={projector.startAngleFade:F0}-{projector.endAngleFade:F0} affects={projector.affectsTransparency}");
        foreach (var part in trap.GetComponentsInChildren<Renderer>())
            Room.Trace($"LOOK trap part={part.name} material={part.sharedMaterial.name} shader={part.sharedMaterial.shader.name} " +
                $"noDecals={part.sharedMaterial.IsKeywordEnabled("_DISABLE_DECALS")} layers={part.renderingLayerMask} bounds={part.bounds.size:F3} top={part.bounds.max.y:F3}");
        Room.Trace($"LOOK trap origin={trap.transform.position:F3} mouth={trap.CheckCollider.bounds.center:F3} box={trap.CheckCollider.bounds.size:F3}");
        var look = projector.material;
        Room.Trace("LOOK decal colors " + string.Join(" ", new[] { "_BaseColor", "_EmissiveColor", "_Color" }
            .Where(look.HasProperty).Select(n => n + "=" + look.GetColor(n))) +
            $" map={(look.HasProperty("_BaseColorMap") && look.GetTexture("_BaseColorMap") ? look.GetTexture("_BaseColorMap").name : "none")}");
        var parts = trap.GetComponentsInChildren<Renderer>();
        foreach (var part in parts)
            Room.Trace($"LOOK part {part.name} base={(part.sharedMaterial.HasProperty("_BaseColor") ? part.sharedMaterial.GetColor("_BaseColor").ToString() : "none")} block={part.HasPropertyBlock()}");
        var tints = new (string Name, Color? Color)[]
        {
            ("plain", null), ("pink", new Color(1f, .35f, .7f)), ("magenta", new Color(1f, .1f, .8f)),
            ("purple", new Color(.7f, .25f, 1f))
        };
        IEnumerator Shots(string who)
        {
            foreach (var tint in tints)
            {
                var block = new MaterialPropertyBlock();
                foreach (var part in parts)
                {
                    if (tint.Color is Color color)
                    {
                        block.SetColor("_BaseColor", color);
                        part.SetPropertyBlock(block);
                    }
                    else
                        part.SetPropertyBlock(null);
                }
                yield return null;
                yield return null;
                Snapshot($"tint-{who}-{tint.Name}", width: 1280, height: 720);
            }
        }
        yield return Shots("chef");
        Exercises.TrapT();
        yield return Delay(.3f);
        var mouth = trap.CheckCollider.bounds.center;
        foreach (float away in new[] { .8f, 2.2f })
        {
            var spot = mouth + Vector3.right * away;
            spot.y = rat.CharacterController.transform.position.y;
            rat.TeleportTo(spot, Quaternion.LookRotation(Vector3.left));
            rat.FirstPersonCameraPosition.LookAt(mouth);
            Physics.SyncTransforms();
            Exercises.SnapView();
            yield return Delay(.8f);
            yield return Shots("rat" + (away < 1 ? "near" : "far"));
        }
        DrillInput.Move = null;
        Room.Trace("POISON TRAP LOOK COMPLETE");
        Application.Quit();
    }

    private sealed class Reel
    {
        private const int Width = 1280, Height = 720;
        private readonly System.Diagnostics.Process _encoder;
        private readonly RenderTexture _target = RenderTexture.GetTemporary(Width, Height, 24);
        private readonly Texture2D _picture = new(Width, Height, TextureFormat.RGB24, false);
        private readonly string _name;
        private const int Rate = 30;
        private int _frames;
        private float _began = Time.time;

        internal Reel(string name)
        {
            _name = name;
            string folder = Directory.CreateDirectory(Path.Combine(Paths.GameRootPath, "film")).FullName;
            _encoder = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg",
                $"-y -loglevel error -f rawvideo -pixel_format rgb24 -video_size {Width}x{Height} " +
                $"-framerate {Rate} -i - -vf vflip -c:v h264_nvenc -preset p5 -rc vbr -cq 21 -b:v 0 " +
                $"-pix_fmt yuv420p \"{Path.Combine(folder, name + ".mp4")}\"")
            { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true });
            // 编码器启动要一两秒。先送一帧把它叫醒，再开始计时，开头的动作才不会挤在一起。
            Frame();
            _began = Time.time;
            _frames = 0;
        }

        // 后台进程的交换链是黑的。每帧向 HDRP 另要一张带界面的画面，做法同 Snapshot。
        internal void Frame()
        {
            var cam = GameCamera.instance.Cam;
            var ui = GameCanvas.instance.MyCanvas;
            var mode = ui.renderMode;
            var uiCamera = ui.worldCamera;
            float distance = ui.planeDistance;
            int layers = cam.cullingMask;
            var saved = RenderTexture.active;
            try
            {
                ui.renderMode = RenderMode.ScreenSpaceCamera;
                ui.worldCamera = cam;
                ui.planeDistance = Mathf.Max(cam.fieldOfView < 65f ? .34f : .06f, cam.nearClipPlane + .04f);
                cam.cullingMask |= 1 << 5;
                Canvas.ForceUpdateCanvases();
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam,
                    new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = _target });
                RenderTexture.active = _target;
                _picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            }
            finally
            {
                cam.cullingMask = layers;
                ui.renderMode = mode;
                ui.worldCamera = uiCamera;
                ui.planeDistance = distance;
                RenderTexture.active = saved;
            }
            // 按游戏时间补帧或跳帧，片子里的一秒就是游戏里的一秒。机器卡一下不会在片子里定住。
            var data = _picture.GetRawTextureData();
            int due = (int)((Time.time - _began) * Rate) + 1;
            for (; _frames < due; _frames++)
                _encoder.StandardInput.BaseStream.Write(data, 0, data.Length);
        }

        internal void Close()
        {
            float seconds = Time.time - _began;
            _encoder.StandardInput.Close();
            _encoder.WaitForExit();
            RenderTexture.ReleaseTemporary(_target);
            Object.Destroy(_picture);
            Room.Trace($"FILM {_name} frames={_frames} seconds={seconds:F2} fps={_frames / seconds:F1} encoder={_encoder.ExitCode}");
        }
    }

    private static IEnumerator Roll(Reel reel, float seconds, System.Func<bool> done = null)
    {
        float until = Time.time + seconds;
        while (Time.time < until && done?.Invoke() != true)
        {
            yield return null;
            reel.Frame();
        }
    }

    private static string PoisonState(RatController rat, Mousetrap trap) =>
        $"coated={TrapCoat.Coated(trap)} triggered={trap.HasTriggeredVar.Value} state={rat.RatStateVar.Value} " +
        $"caught={TrapSnare.Caught(rat)} injured={TrapSnare.Remaining(rat) > 0} poisoned={TrapSnare.Poisoned(rat)} " +
        $"left={TrapView.PoisonLeft(rat):F1} amount={rat.GetPoisonAmount():F2} line={CareHint.Injury}";

    // 厨师从拿着夹子开始：放夹、捡药瓶、对准夹子按住左键把药抹上去。reel 为空时只做不拍。
    private static IEnumerator CoatTrap(ChefController chef, Reel reel)
    {
        var trap = Exercises.PracticeTrap;
        var bottle = Exercises.TrapBottle;
        var place = trap.Placeable;
        yield return PlacePracticeTrap(chef);
        bottle.StartInteract(chef);
        yield return Delay(.3f);
        yield return AimChef(chef, trap.CheckCollider.bounds.center);
        Room.Trace($"FILM aim held={chef.HeldObject} doses={bottle.UsesLeftVar.Value} placed={!trap.Pickup.HeldBy} " +
            $"offer={place.CanBeInteractedBy(chef)} key={place.InteractionKey} type={place.InteractionType} " +
            $"time={place.InteractionTime:F2} text={place.GetText(chef)} choices=" +
            string.Join(",", chef.PossibleInteractables.Select(i => $"{i.GetType().Name}:{i.InteractionKey}")));
        if (reel != null)
            yield return Roll(reel, 1.2f);
        yield return TrapButton(InteractionKey.LeftMouseButton);
        float began = Time.time;
        if (reel != null)
            yield return Roll(reel, .5f);
        else
            yield return Delay(.5f);
        Room.Trace($"FILM hold timing={place.IsTimingVar.Value} by={place.InteractingPlayer} fill={place.FillAmountVar.Value:F2} " +
            $"bar={place.GetStatusBarText()}");
        if (reel != null)
            yield return Roll(reel, 5f, () => TrapCoat.Coated(trap));
        else
            while (!TrapCoat.Coated(trap) && Time.time - began < 5.5f)
                yield return null;
        var mark = trap.NetworkObject.transform.Cast<Transform>().Select(t => t.GetComponent<Unity.Netcode.NetworkObject>())
            .FirstOrDefault(o => o);
        Room.Trace($"FILM coated={TrapCoat.Coated(trap)} after={Time.time - began:F2}s doses={bottle.UsesLeftVar.Value} " +
            $"timing={place.IsTimingVar.Value} offer={place.CanBeInteractedBy(chef)} trap={trap.transform.position:F3} " +
            $"mark={(mark ? mark.transform.position.ToString("F3") + " scale=" + mark.transform.lossyScale.ToString("F2") + " parts=" + string.Join(",", mark.GetComponentsInChildren<Component>().Select(c => c.GetType().Name)) : "none")}");
        yield return TrapButton(InteractionKey.LeftMouseButton, up: true);
        if (reel != null)
            yield return Roll(reel, 1.6f);
    }

    private static IEnumerator FilmPoisonTrap()
    {
        yield return new WaitForSecondsRealtime(.8f);
        Application.targetFrameRate = 30;
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var helper = Exercises.Mice[1];
        var help = rat.GetComponentInChildren<RatReviveInteractable>();
        DrillInput.Move = Vector2.zero;
        Room.Select(Course.Traps);
        yield return Delay(.85f);
        var trap = Exercises.PracticeTrap;
        var decal = PrefabManager.instance.PoisonDecalPrefab;
        Room.Trace("FILM decal prefab parts=" + string.Join(",", decal.GetComponentsInChildren<Component>(true).Select(c => c.GetType().Name)) +
            $" scale={decal.transform.localScale:F2} rotation={decal.transform.eulerAngles:F0}");

        // 一、厨师抹药。
        var reel = new Reel("1-coat");
        yield return CoatTrap(chef, reel);
        reel.Close();

        // 二、从老鼠这边看这只抹了药的夹子。
        Exercises.TrapT();
        yield return Delay(.3f);
        var mouth = trap.CheckCollider.bounds.center;
        var spot = mouth + Vector3.right * .8f;
        spot.y = rat.CharacterController.transform.position.y;
        rat.TeleportTo(spot, Quaternion.LookRotation(Vector3.left));
        rat.FirstPersonCameraPosition.LookAt(mouth);
        Physics.SyncTransforms();
        Exercises.SnapView();
        yield return Delay(.8f);
        reel = new Reel("2-rat-eye");
        yield return Roll(reel, 2f);
        reel.Close();

        // 三、老鼠踩上去。厨师看到的只有平常的夹子警报。
        Exercises.TrapT();
        Exercises.TrapT();
        yield return Delay(.5f);
        reel = new Reel("3-catch");
        yield return Roll(reel, .6f);
        Exercises.TrapG();
        yield return Roll(reel, 2.4f);
        reel.Close();
        Room.Trace("FILM caught " + PoisonState(rat, trap));

        // 四、中毒的老鼠自己看到的倒计时。
        Exercises.TrapT();
        yield return Delay(.4f);
        reel = new Reel("4-countdown");
        yield return Roll(reel, 3.2f);
        reel.Close();
        Room.Trace("FILM countdown " + PoisonState(rat, trap));

        // 五、队友先拆夹，再治疗，毒和伤一起好。
        Exercises.TrapT();
        yield return Delay(.5f);
        reel = new Reel("5-rescue");
        yield return Roll(reel, .9f);
        Room.Trace($"FILM helper offer={help.CanBeInteractedBy(helper)} text={help.GetText(helper)} " + PoisonState(rat, trap));
        yield return TrapButton(InteractionKey.Use);
        yield return Roll(reel, 6f, () => !TrapSnare.Caught(rat));
        yield return Roll(reel, .6f);
        yield return TrapButton(InteractionKey.Use, up: true);
        Room.Trace("FILM unclipped " + PoisonState(rat, trap));
        float wake = Time.time + 6f;
        while (rat.IsStunnedOrDead() && Time.time < wake)
        {
            yield return null;
            reel.Frame();
        }
        helper.FirstPersonCameraPosition.LookAt(rat.CharacterController.bounds.center);
        yield return Roll(reel, .9f);
        Room.Trace($"FILM helper offer={help.CanBeInteractedBy(helper)} text={help.GetText(helper)} " + PoisonState(rat, trap));
        yield return TrapButton(InteractionKey.Use);
        yield return Roll(reel, 6f, () => !TrapView.Attached(rat));
        yield return TrapButton(InteractionKey.Use, up: true);
        yield return Roll(reel, 1.2f);
        reel.Close();
        Room.Trace("FILM cured " + PoisonState(rat, trap));

        // 六、治好以后，老鼠这边的提示消失。
        Exercises.TrapT();
        Exercises.TrapT();
        yield return Delay(.5f);
        reel = new Reel("6-cured");
        yield return Roll(reel, 1.6f);
        reel.Close();

        // 七、没人来救。演示把毒发时间调到最短的 20 秒。
        Exercises.PoisonSeconds = PoisonClock.Range.Min;
        Room.Select(Course.Traps);
        yield return Delay(.85f);
        trap = Exercises.PracticeTrap;
        yield return CoatTrap(chef, null);
        Exercises.TrapG();
        yield return Delay(.8f);
        Room.Trace("FILM caught again " + PoisonState(rat, trap));
        Exercises.TrapT();
        float limit = Time.time + 30f;
        while (TrapView.PoisonLeft(rat) > 6.5f && Time.time < limit)
            yield return null;
        reel = new Reel("7-death");
        yield return Roll(reel, 9f, () => rat.RatStateVar.Value == RatController.RatState.Dead);
        Room.Trace("FILM died " + PoisonState(rat, trap));
        yield return Roll(reel, 2.6f);
        reel.Close();
        Room.Trace("FILM after death " + PoisonState(rat, trap));

        Exercises.PoisonSeconds = PoisonClock.DefaultSeconds;
        DrillInput.Move = null;
        Room.Trace("POISON TRAP FILM COMPLETE");
        Application.Quit();
    }
}
