using System;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static Vector2 _walkInput;
    private static bool _driving, _arrived;
    private static int _leg, _samples, _crossings;
    private static float _distance, _peak, _low, _high;
    private static Vector3 _previous;
    private static string _walkError;
    private static Vector3 Flat(Vector3 p) => new(p.x, 0, p.z);

    // A fixed tick supplies axes only. RatController moves its own body and writes the ordinary owner transform.
    private void FixedUpdate()
    {
        if (_stopped || TickOpenKitchenWalk() || TickGravityParkour() || !_driving)
            return;
        try
        { AdvancePassage(); }
        catch (Exception error)
        {
            _driving = false;
            _walkInput = Vector2.zero;
            _walkError = error.ToString();
        }
    }
}
