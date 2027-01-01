using UnityEngine;

namespace RatLab.Advanced;

// 练习和联机只接管实际进房的本机鼠。空房用方向键记单或跟按，木台上保留原版跳跃。
internal static class ExileStage
{
#if RATLAB_PRACTICE
    internal static readonly Vector3 Spawn = new(48, 2, 44);
#else
    // 联机只有鼠的拥有端搭墙。与决斗房分开，也避开餐厅里百米内的枪线。
    internal static readonly Vector3 Spawn = new(-96, 2, 112);
#endif
    internal const float Drop = .32f;
    internal static float LavaY => Spawn.y - Drop;

    // 两种挑战共用 DuelStageRoom.Shell 的 8 × 10 米内墙，跳跃和落入岩浆不改变水平边界。
    internal static bool InBounds(Vector3 point) =>
        Mathf.Abs(point.x - Spawn.x) <= 4f && Mathf.Abs(point.z - Spawn.z) <= 5f;

    private static RatController _rat;
    private static RopeRound _rope;
    private static bool _homeFirstPerson;

    private static bool Inside(RatController rat) =>
        ReferenceEquals(_rat, rat) && rat && rat.IsSpawned && rat.IsOwner && rat.NetworkManager && rat.IsControlled;

    internal static void Build(RatController rat, RopeRound game)
    {
        Clear();
        _homeFirstPerson = rat.InFirstPersonVar.Value;
        try
        {
            BanishCourse.Build(game);
            // 传送期间保留原版控制，完成相机和碰撞体同步后才锁方向键。
            DuelView.MoveRat(rat, DuelView.Spawn(rat, Spawn),
                game == null ? Quaternion.identity : Quaternion.Euler(5f, 0f, 0f));
            Physics.SyncTransforms();
            _rat = rat;
            _rope = game;
            KeepView(rat);
        }
        catch
        {
            Clear();
            throw;
        }
    }

    internal static void KeepView(RatController rat)
    {
        if (Inside(rat) && !rat.InFirstPersonVar.Value)
            rat.InFirstPersonVar.Value = true;
    }

    // 原版在 Update 缓存跳键，直到 FixedUpdate 才读方向。方向挑战连视角和交互也暂停。
    internal static bool BlocksControl(RatController rat) =>
        Inside(rat) && (_rope == null || Time.inFixedTimeStep);

    internal static bool Move(RatController rat, ref bool jump, ref bool release)
    {
        if (!Inside(rat))
            return false;
        if (rat.IsSprinting)
            rat.IsSprinting = false;
        rat.Velocity.x = rat.Velocity.z = 0f;
        if (_rope == null || _rope.Fell || _rope.Resolved == RopeRound.Count)
            jump = release = false;
        if (_rope != null)
        {
            // 先滑退，原版再完成垂直碰撞并给出本步最终的落地状态。
            var body = rat.CharacterController;
            var move = Spawn + Vector3.forward * _rope.Offset - body.transform.position;
            move.y = 0f;
            if (move.sqrMagnitude > .000001f)
                body.Move(Vector3.ClampMagnitude(move, 3f * Time.fixedDeltaTime));
        }
        return true;
    }

    internal static void Draw()
    {
        if (_rope != null)
            BanishCourse.Draw(_rope);
        ExileHud.Draw();
    }

    internal static void Clear()
    {
        var rat = _rat;
        bool restore = Inside(rat) && rat.InFirstPersonVar.Value != _homeFirstPerson;
        _rat = null;
        _rope = null;
        BanishCourse.Clear();
        ExileHud.Clear();
        if (restore)
            rat.InFirstPersonVar.Value = _homeFirstPerson;
    }
}
