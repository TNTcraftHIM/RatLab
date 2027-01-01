using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static IEnumerable<object> CheckRandomRat(string id)
    {
        var rat = Exercises.Mice[0];
        var first = Jobs.State(rat);
        if (id == "swap")
        {
            var outside = Exercises.Mice.Where(other => other != rat && !other.IsInCage()).ToArray();
            Require(first.Job == Job.Magician && first.Wait == 0 && rat.IsInCage() &&
                !Exercises.Door.IsOpenVar.Value && outside.Length > 0, "Magician starts ready with a teammate outside");
            foreach (var wait in PressRatSkill())
                yield return wait;
            yield return new WaitForSeconds(.2f);
            Require(Jobs.State(rat).Wait > 0 && !rat.IsInCage() && !Exercises.Door.IsOpenVar.Value &&
                outside.Any(other => other.IsInCage()), "Magician trades places through the closed cage door");
            yield break;
        }

        // 愚者第一次翻面只显示假牌名。等牌效出现，不指定牌面。
        bool Revealed()
        {
            var effect = GameCanvas.instance.GetScreen<GameScreen>().transform
                .Find("RatLab Tarot/Reading/Effect")?.GetComponent<TextMeshProUGUI>();
            return effect && effect.isActiveAndEnabled && !string.IsNullOrWhiteSpace(effect.text);
        }

        Require(id == "tarot" && first.Job == Job.Tarot && first.Wait == 0 &&
            Exercises.SelectedTarot == TarotCard.None && Tarot.Aim(rat) == Exercises.Mice[1] && !Revealed(),
            "Tarot Reader starts aimed at the nearby teammate for a random draw");
        foreach (var wait in PressRatSkill())
            yield return wait;
        float end = Time.realtimeSinceStartup + Tarot.RevealSeconds;
        while (!Revealed() && Time.realtimeSinceStartup < end)
            yield return null;
        Require(Revealed() && Jobs.State(rat).Wait > 0, "a random card shows its effect and starts the cooldown");
    }
}
