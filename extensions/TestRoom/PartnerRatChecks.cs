using System.Collections.Generic;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static IEnumerable<object> CheckPartnerRat(string id)
    {
        var rat = Exercises.Mice[0];
        var ally = Exercises.Mice[1];
        var start = Jobs.State(rat);
        bool puppet = id == "puppetally";
        if (puppet)
            Require(start.Job == Job.Puppeteer && start.Wait == 0 && !Puppet.Active &&
                ally && ally.IsSpawned && !ally.IsStunnedOrDead() && RoleRuntime.View.Target == ally.NetworkObject &&
                Vector3.Distance(rat.CharacterController.bounds.center, ally.CharacterController.bounds.center) <= .25f,
                "Puppeteer starts aimed at a live teammate in contact range");
        else
            Require(id == "spirit" && start.Job == Job.Medium && start.Energy > 0 && !Projection.Active,
                "Medium starts in the original body with reserve");

        foreach (var wait in PressRatSkill())
            yield return wait;
        // 等离体后的防误触时间过去，原地再按一次即可归位。
        yield return new WaitForSeconds(.45f);
        var ghost = Projection.Spirit;
        if (puppet)
            Require(Puppet.IsActor(rat) && Puppet.IsShell(ally) && rat.IsControlled &&
                Jobs.State(rat).PuppetShell == ally.NetworkObjectId, "Puppeteer wears the actual teammate");
        else
            Require(ghost && ghost.IsSpawned && ghost.IsControlled && !rat.IsControlled &&
                Projection.BodyOf(ghost) == rat, "Medium controls a ghost linked to the original body");

        foreach (var wait in PressRatSkill())
            yield return wait;
        yield return new WaitForSeconds(.2f);
        if (puppet)
            Require(!Puppet.Active && !Puppet.Shell && rat.IsControlled && ally && ally.IsSpawned && Jobs.State(rat).Wait > 0,
                "Puppeteer releases the teammate and keeps the cooldown");
        else
            Require(!Projection.Active && (!ghost || !ghost.IsSpawned) && rat.IsControlled && Jobs.State(rat).Energy < start.Energy,
                "Medium returns to the same body and spends reserve");
    }
}
