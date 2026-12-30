using UnityEngine;

namespace RatLab.Advanced;

// 用同一位厨师的静音变化提示进退。初次同步已在三档、换局或暂时丢失状态时不补旧铃。
internal static class HuntSound
{
    private static ChefController _source;
    private static ulong _actor;
    private static bool _sync;

    // 低档只在需要收尾或重新同步时核对一次，平常不查找厨师或场景物件。
    internal static bool Playing => _source is not null || _sync;

    internal static void Reset(in Frame first = default)
    {
        _source = null;
        _sync = first.Phase != Phase.Match || (first.HuntUntil > 0 && HuntRules.Silent(first.HuntTier));
    }

    internal static void Tick(GameManager game)
    {
        var chef = Stealth.CurrentChef(game);
        if (!chef)
        {
            Reset();
            return;
        }
        bool silent = LocalView.HunterSilenced(chef);
        bool wasSilent = _source is not null;
        bool changed = !_sync && wasSilent != silent &&
            (!wasSilent || (_source == chef && _actor == chef.NetworkObjectId));
        _sync = false;
        _source = silent ? chef : null;
        _actor = chef.NetworkObjectId;
        if (!changed)
            return;

        // 只借原版铃音，保留空间衰减，不敲响任务铃或触发报警。
        var bell = Object.FindAnyObjectByType<BellInteractable>(FindObjectsInactive.Include);
        if (bell && !bell.BellSound.IsNull)
            bell.BellSound.Play(chef.CharacterController.transform.position);
    }
}
