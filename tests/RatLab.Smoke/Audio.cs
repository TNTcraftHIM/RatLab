using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public static class Debug
    {
        public static void LogWarning(string message) => throw new InvalidOperationException(message);
    }
}

// Exercise the real Harmony patches on the two live-rat field reads and the ghost constants.
public sealed class MusicPlayer
{
    public readonly AudioProbe RatMusic = new();
    public float DistanceToChef = 2f;
    private float timeSinceChefVisible = .25f;
    public bool Scare;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update()
    {
        var actor = GameManager.instance.GetControlledPlayerController();
        if (actor is RatController)
        {
            RatMusic.SetParameter("ChefDistance", DistanceToChef);
            RatMusic.SetParameter("ChefInView", timeSinceChefVisible <= 3f ? 1f : 0f);
            RatMusic.SetParameter("Freedom", 4f);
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

namespace FMODUnity
{
    public sealed class EventReference
    {
        public bool IsNull;
    }
}

public partial class ChefController
{
    private FootstepPlayer _feet;
    public FootstepPlayer Feet => _feet ??= new FootstepPlayer(this);
    public T GetComponentInChildren<T>(bool includeInactive) where T : class => Feet as T;
}

public struct SurfaceDataStore { public int SurfaceType; }
public partial class GameManager
{
    public SurfaceDataStore GetSurfaceDataAtPosition(Vector3 pos)
    {
        AudioProbe.SurfaceAt = pos;
        return new SurfaceDataStore { SurfaceType = 3 };
    }
}

public static class SoundOcclusionManager
{
    public struct OcclusionResult { public float Occlusion; }
    public static OcclusionResult GetOcclusion(Vector3 pos)
    {
        AudioProbe.OcclusionAt = pos;
        return new OcclusionResult { Occlusion = .625f };
    }
}

public static class Extensions
{
    public static void PlayOneShotWithParameters(FMODUnity.EventReference sound, Vector3 point, Vector3 velocity,
        params (string name, float value)[] parameters)
    {
        var chef = GameManager.instance.ChefControllers[0];
        if (sound != chef.Feet.Sound || sound.IsNull || velocity != Vector3.zero ||
            point != AudioProbe.SurfaceAt || point != AudioProbe.OcclusionAt || parameters.Length != 4 ||
            Array.IndexOf(parameters, ("Surface", 3f)) < 0 || Array.IndexOf(parameters, ("Crouching", 0f)) < 0 ||
            Array.IndexOf(parameters, ("Occlusion", .625f)) < 0 ||
            Array.IndexOf(parameters, ("Robot", chef.IsBotVar.Value ? 1f : 0f)) < 0)
            throw new InvalidOperationException("Expected the chef's standing footstep at the sampled surface and occlusion.");
        AudioProbe.Stomps.Add(point);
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
    public static Vector3 SurfaceAt, OcclusionAt;
    public static readonly List<Vector3> Stomps = new(), Shakes = new();
    public static void Clear()
    {
        Stomps.Clear();
        Shakes.Clear();
        GameCamera.instance.Screenshake = 0;
    }

    public static bool Beats(int count) => Stomps.Count == count && Stomps.SequenceEqual(Shakes);
    private float _distance = -1, _seen = -1, _freedom = -1;

    public void SetParameter(string name, float value, bool ignoreSeekSpeed = false)
    {
        if (name == "ChefDistance")
            _distance = value;
        if (name == "ChefInView")
            _seen = value;
        if (name == "Freedom")
            _freedom = value;
    }

    public static bool Matches(bool cloaked, float distance = 2f)
    {
        var music = new MusicPlayer();
        music.Update();
        var feet = new FootstepPlayer(GameManager.instance.ChefControllers[0]);
        feet.Left();
        feet.Right();
        var output = music.RatMusic;
        var actor = GameManager.instance.GetControlledPlayerController();
        if (feet.Sounds != (cloaked ? 0 : 2) || feet.Shakes != (cloaked ? 0 : 2))
            return false;
        return actor switch
        {
            RatController => output._distance == distance && output._seen == 1f &&
                output._freedom == 4f && music.Scare != cloaked && music.DistanceToChef == 2f,
            GhostController => output._distance == 1000f && output._seen == 0f,
            ChefController => output._distance == -1f && output._seen == -1f,
            _ => false
        };
    }
}
