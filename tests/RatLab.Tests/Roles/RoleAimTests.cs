using System;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using Xunit;

namespace RatLab.Tests;

[Collection("Roles")]
public sealed class RoleAimTests : IDisposable
{
    // 第三人称镜头在自己身后 4 米。
    private readonly RatController _me = At(0, 0);

    public RoleAimTests()
    {
        GameManager.instance = new GameManager();
        GameManager.instance.AllPlayerControllers.Add(_me);
        GameCamera.instance = new GameCamera();
        GameCamera.instance.Cam.transform.position = new Vector3(0, 0, -4);
    }

    public void Dispose()
    {
        GameManager.instance = null;
        GameCamera.instance = null;
        HitQuery.Wall = false;
        Round.Situations.Clear();
    }

    private static RatController At(float x, float z)
    {
        var rat = new RatController();
        rat.CharacterController.transform.position = new Vector3(x, 0, z);
        return rat;
    }

    private RatController Add(float x, float z)
    {
        var rat = At(x, z);
        GameManager.instance.AllPlayerControllers.Add(rat);
        return rat;
    }

    private PlayerController Nearest(float metres) => RoleAim.Nearest(_me, 20, metres, _ => true);

    [Fact]
    public void TheDistanceStartsAtTheBodyLikeTheCheckInOnUse()
    {
        var rat = Add(0, 5);
        Assert.Same(rat, Nearest(5));
        Assert.Null(Nearest(4.9f));
    }

    [Fact]
    public void ThePlayerClosestToTheCrosshairWinsEvenWhenSomeoneElseIsNearer()
    {
        Add(1, 2);
        var aimed = Add(0, 5);
        Assert.Same(aimed, Nearest(9));
        HitQuery.Wall = true;
        Assert.Null(Nearest(9));
    }

    [Fact]
    public void APlayerWhoIsAwayIsSkipped()
    {
        Round.Situations[Add(0, 3)] = Situation.Away | Situation.Busy;
        var next = Add(1, 3);
        Assert.Same(next, Nearest(9));
    }
}
