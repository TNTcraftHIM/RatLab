using System;
using System.Collections.Generic;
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

public sealed class FootstepPlayer
{
    private readonly ChefController chefController;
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

public sealed class BellInteractable : Component
{
    public readonly BellEvent BellSound = new();
    public sealed class BellEvent
    {
        public void Play(Vector3 position) => AudioProbe.Bells.Add(position);
    }
}

public sealed class AudioProbe
{
    public static BellInteractable Bell = new();
    public static readonly List<Vector3> Bells = new();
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
