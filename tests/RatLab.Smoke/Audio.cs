using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public static class Debug
    {
        public static Action<Exception> RoundError;
        public static Action<Exception> TaskError;
        public static Action TaskSkipped;
        public static void Log(object message)
        {
            if (TaskSkipped == null || message as string != "[RatLab] Task example.lantern.bring-light skipped because the installed task sets do not match.")
                throw new InvalidOperationException($"Unexpected Unity log: {message}");
            TaskSkipped();
        }
        public static void LogException(Exception error)
        {
            if (TaskError != null && error.Message == "[RatLab] Task example.lantern.bring-light failed in TryComplete.")
            {
                TaskError(error);
                return;
            }
            if (RoundError == null || !error.Message.StartsWith("[RatLab] Round.", StringComparison.Ordinal))
                throw new InvalidOperationException("Unexpected Unity exception", error);
            RoundError(error);
        }
        public static Action<string> SettingsWarning;
        public static void LogWarning(string message)
        {
            if (SettingsWarning == null || !message.StartsWith("[RatLab] Settings capture failed for ", StringComparison.Ordinal))
                throw new InvalidOperationException(message);
            SettingsWarning(message);
        }
    }
}

// Exercise the real Harmony patches on the two live-rat field reads and the ghost constants.
public sealed class MusicPlayer
{
    public readonly FMODUnity.StudioEventEmitter RatMusic = new(), OtherSound = new();
    public float DistanceToChef = 2f;
    private float timeSinceChefVisible = .25f;
    public bool Scare;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update()
    {
        var actor = GameManager.instance.GetControlledPlayerController();
        // An unrelated emitter using identical parameter names must never be redirected.
        OtherSound.SetParameter("ChefDistance", DistanceToChef);
        OtherSound.SetParameter("ChefInView", timeSinceChefVisible <= 3f ? 1f : 0f);
        if (actor is RatController)
        {
            RatMusic.SetParameter("RatInHand", 1f);
            RatMusic.SetParameter("ChefDistance", DistanceToChef);
            RatMusic.SetParameter("ChefInView", timeSinceChefVisible <= 3f ? 1f : 0f);
            RatMusic.SetParameter("Freedom", 4f);
            RatMusic.SetParameter("GameState", 2f);
            Scare = DistanceToChef <= 10f && timeSinceChefVisible == .25f;
        }
        else if (actor is GhostController)
        {
            RatMusic.SetParameter("ChefDistance", 1000f);
            RatMusic.SetParameter("ChefInView", 0f);
        }
    }
}

public sealed class FootstepPlayer : Component
{
    private readonly ChefController chefController;
    public readonly FMODUnity.EventReference Sound = new();
    public int Sounds, Shakes;
    public FootstepPlayer(ChefController chef) => chefController = chef;
    public void Left() => PlaySound(default, default);
    public void Right() => PlaySound(default, default);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void PlaySound(Vector3 pos, Vector3 velo)
    {
        if (!chefController)
            throw new InvalidOperationException("A footstep requires a chef.");
        Sounds++;
        Shakes++;
    }
}

public partial class ChefController
{
    private FootstepPlayer _feet;
    public T GetComponentInChildren<T>(bool includeInactive) where T : class =>
        (_feet ??= new FootstepPlayer(this)) as T;
}

public sealed class GameSettings
{
    public static GameSettings Current = new();
    public float MasterVolume = 1, SfxVolume = 1;
}

public sealed class SharedGameSettings
{
    public static SharedGameSettings Current { get; } = new();
    public bool ThunderEnabled = true;
}

// Supply the baked cell and record both point queries. The game owns the actual occlusion and attenuation.
public sealed class SoundOcclusionManager : Component
{
    public const int Length_X = 18, Length_Y = 6, Length_Z = 18;
    public static SoundOcclusionManager instance = new();
    public (int x, int y, int z) Cell;
    public Vector3 LastPoint;
    public (int x, int y, int z) GetGridPosition(Vector3 point)
    {
        LastPoint = point;
        return Cell;
    }
}

public partial class GameManager
{
    public struct SurfaceData { public int SurfaceType; }
    public Vector3 LastSurfacePoint;
    public SurfaceData GetSurfaceDataAtPosition(Vector3 point)
    {
        LastSurfacePoint = point;
        return new SurfaceData { SurfaceType = 3 };
    }
}

namespace FMODUnity
{
    public static class RuntimeManager
    {
        internal static readonly EventReference SmokePuff = new();
        internal static readonly EventReference GunShot = new();
        internal static readonly EventReference ObjectBonk = new();
        internal static readonly EventReference SwitchOff = new();
        public static EventReference PathToEventReference(string path) => path switch
        {
            "event:/Interactions/SmokePuff" => SmokePuff,
            "event:/Interactions/ObjectBonk" => ObjectBonk,
            "event:/Interactions/LightSwitch/LightSwitch_Off" => SwitchOff,
            _ => throw new NotSupportedException("Unexpected FMOD event path: " + path)
        };
    }

    public sealed class StudioEventEmitter
    {
        public float Distance = -1, Seen = -1, Freedom = -1, Held = -1, State = -1;
        public bool DistanceInstant, SeenInstant, OtherInstant;
        public int Calls;

        public void SetParameter(string name, float value, bool ignoreSeekSpeed = false)
        {
            Calls++;
            switch (name)
            {
                case "ChefDistance":
                    Distance = value;
                    DistanceInstant = ignoreSeekSpeed;
                    return;
                case "ChefInView":
                    Seen = value;
                    SeenInstant = ignoreSeekSpeed;
                    return;
                case "Freedom":
                    Freedom = value;
                    break;
                case "RatInHand":
                    Held = value;
                    break;
                case "GameState":
                    State = value;
                    break;
            }
            OtherInstant |= ignoreSeekSpeed;
        }
    }

    public sealed class EventReference
    {
        public bool IsNull;
    }
}

public sealed class BellInteractable : Interactable, IGameGoalObject
{
    public FMODUnity.EventReference BellSound = new();
    public V<int> RingTimesVar = new();
    public GameGoal GameGoal => GameGoal.RingBell;
    public new bool IsCompleted => RingTimesVar.Value >= GameDifficultySettings.Current.BellRingAmount;
}

public enum ItemMaterial { Paper, Metal, Organic, Porcelain, Glass, Rat }
public enum ItemWeight { Light, Medium, Heavy }

public static class Extensions
{
    public static string TranslateEnum<T>(this T value) where T : struct => value.ToString();

    public static void PlayOneShotWithParameters(FMODUnity.EventReference sound, Vector3 point,
        params (string Name, float Value)[] parameters)
    {
        if (sound == FMODUnity.RuntimeManager.ObjectBonk)
            AudioProbe.Knocks.Add(point);
        else
            AudioProbe.Steps.Add((sound, point, parameters));
    }

    public static void Play(this FMODUnity.EventReference sound, Vector3 point)
    {
        if (sound == FMODUnity.RuntimeManager.SwitchOff && !sound.IsNull)
        {
            AudioProbe.Kicks.Add(point);
            return;
        }
        if (sound == FMODUnity.RuntimeManager.GunShot && !sound.IsNull)
        {
            AudioProbe.GunShots.Add(point);
            return;
        }
        if (sound == FMODUnity.RuntimeManager.SmokePuff && !sound.IsNull)
        {
            AudioProbe.WarpSounds.Add(point);
            return;
        }
        if (!sound.IsNull && GameManager.instance.RatControllers.Find(rat => rat.FallDamageSound == sound) is { } injured)
        {
            AudioProbe.Cries.Add((injured, point));
            return;
        }
        if (!AudioProbe.Bell || sound != AudioProbe.Bell.BellSound || sound.IsNull)
            throw new InvalidOperationException("Unexpected native sound in the smoke fixture.");
        AudioProbe.Chimes.Add(point);
    }
}

// GameCamera.FootstepShake uses the listener's distance and skips the chef's own camera.
// These values are serialized on the level1 camera, overriding the C# field initializers.
public partial class GameCamera
{
    public float MaxFootstepScreenshakeDist = 5f, FootstepScreenshake = .4f;
    public float Screenshake;
    public void FootstepShake(Vector3 point)
    {
        AudioProbe.Shakes.Add(point);
        if (GameManager.instance.GetControlledPlayerController() is not ChefController)
            Screenshake += FootstepScreenshake * Mathf.Max(0, 1 - Vector3.Distance(transform.position, point) / MaxFootstepScreenshakeDist);
    }
}

public sealed class AudioProbe
{
    public static readonly List<Vector3> WarpSounds = new();
    public static readonly List<Vector3> GunShots = new();
    public static readonly List<Vector3> Knocks = new();
    public static readonly List<Vector3> Kicks = new();
    public static BellInteractable Bell = new();
    public static Action<ChefController, Transform, float> WardenStep;
    public static readonly List<(FMODUnity.EventReference Sound, Vector3 Point, (string Name, float Value)[] Parameters)> Steps = new();
    public static readonly List<Vector3> Chimes = new(), Shakes = new();
    public static readonly List<(RatController Rat, Vector3 Point)> Cries = new();
    public static void Clear()
    {
        Kicks.Clear();
        GunShots.Clear();
        Chimes.Clear();
        Shakes.Clear();
        Cries.Clear();
        Steps.Clear();
        GameCamera.instance.Screenshake = 0;
    }

    public static bool Beats(int count) => Chimes.Count == count && Shakes.Count == 0 && Cries.Count == 0;

    public static bool Matches(bool cloaked, float distance = 2f)
    {
        var music = new MusicPlayer();
        music.Update();
        var feet = new FootstepPlayer(GameManager.instance.ChefControllers[0]);
        feet.Left();
        feet.Right();
        var output = music.RatMusic;
        var actor = GameManager.instance.GetControlledPlayerController();
        if (feet.Sounds != (cloaked ? 0 : 2) || feet.Shakes != (cloaked ? 0 : 2) ||
            music.OtherSound is not { Distance: 2f, Seen: 1f, Calls: 2, DistanceInstant: false, SeenInstant: false })
            return false;
        return actor switch
        {
            RatController => output.Distance == (cloaked ? 1000f : distance) && output.Seen == (cloaked ? 0f : 1f) &&
                output.DistanceInstant == cloaked && output.SeenInstant == cloaked &&
                output is { Freedom: 4f, Held: 1f, State: 2f, Calls: 5, OtherInstant: false } &&
                music.Scare != cloaked && music.DistanceToChef == 2f,
            GhostController => output is { Distance: 1000f, Seen: 0f, Calls: 2, DistanceInstant: false, SeenInstant: false },
            ChefController => output.Calls == 0,
            _ => false
        };
    }
}
