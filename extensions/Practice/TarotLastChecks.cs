using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 验首死票的边界。只在实际 LastDraw 的入口重放随机种子，个人菜单始终选死神。
    private static int LastDrawSeed(int ticket)
    {
        var saved = Random.state;
        try
        {
            for (int seed = 1; seed <= 4096; seed++)
            {
                Random.InitState(seed);
                if (Random.Range(0, 100) == ticket)
                    return seed;
            }
            return 0;
        }
        finally { Random.state = saved; }
    }

    private static IEnumerator WaitForTarotGhost(RatController dead, bool first, string stage)
    {
        var game = GameManager.instance;
        float end = Time.unscaledTime + 6;
        while (game.GetControlledPlayerController() is not GhostController && Time.unscaledTime < end)
            yield return null;
        yield return Delay(.35f);
        var ghost = game.GetControlledPlayerController() as GhostController;
        var expected = first ? Job.Tarot : Job.Ghost;
        Check($"{stage} the original corpse yields one owned ghost and the correct final draw prompt",
            Projection.IsCorpse(dead) && !dead.IsControlled && !Projection.Active && AfterlifeGhostCount() == 1 &&
            ghost && ghost.IsSpawned && ghost.IsControlled && ghost.OwnerClientId == dead.OwnerClientId &&
            Jobs.State(ghost).Job == expected && LocalView.Afterlife == first &&
            LocalView.TryGetActorFrame(ghost, out var shown) && shown.Job == expected &&
            HunterLabel(Words.Cards["tarot.last-action"]) == first);
    }

    // 只靠第一次复活后仍在同一局的第二具幽灵证明资格已收回。重练会重新发放资格。
    private static IEnumerator CheckSpentTarot(RatController live, Pentagram altar, string stage)
    {
        var game = GameManager.instance;
        uint epoch = Session.Epoch;
        int uses = altar.UsesLeftVar.Value;
        TarotProbe.Clear();
        live.KillMeServerRpc();
        yield return WaitForTarotGhost(live, false, stage + " second death");
        if (_failed != 0)
            yield break;
        var ghost = (GhostController)game.GetControlledPlayerController();
        yield return HubKey(Key.F);
        Session.RequestTarot(ghost.NetworkObjectId, game.NetworkManager.ServerTime.Time);
        Check($"{stage} a second death cannot use F or replay the host request",
            Session.Epoch == epoch && ghost.IsControlled && AfterlifeGhostCount() == 1 && altar.UsesLeftVar.Value == uses &&
            TarotProbe.LastDraws == 0 && TarotProbe.Results == 0 && TarotProbe.Draws == 0);
    }

    private static bool LastFace(TextTable copy, TarotCard face, bool fake)
    {
        var panel = TarotPanel;
        if (!panel || !panel.gameObject.activeInHierarchy)
            return false;
        Canvas.ForceUpdateCanvases();
        var name = panel.Find("Reading/Name")?.GetComponent<TextMeshProUGUI>();
        var effect = panel.Find("Reading/Effect")?.GetComponent<TextMeshProUGUI>();
        var key = face.ToString().ToLowerInvariant();
        return name && effect && HubShows(name, copy[key + ".name"]) && (fake ? effect.text == "" :
            face == TarotCard.Fool ? HubShows(effect, copy["fool.effect"]) :
            !string.IsNullOrWhiteSpace(effect.text) && HubShows(effect, effect.text));
    }

    private static IEnumerator CheckTarotLast(TextTable copy)
    {
        var game = GameManager.instance;
        var altar = Object.FindAnyObjectByType<Pentagram>();
        Check("final draw uses the native altar and the default two Angel tickets",
            altar && altar.IsSpawned && TarotOdds.Default[TarotCard.Angel] == 2);
        if (_failed != 0)
            yield break;
        foreach (bool revive in new[] { false, true })
        {
            string stage = revive ? "last-angel" : "last-fool";
            Exercises.SelectTarot(TarotCard.Death);
            yield return Delay(.45f);
            Room.Assist(Key.G);
            yield return Delay(.3f);
            var dead = Exercises.Mice[0];
            ulong owner = dead.OwnerClientId;
            uint epoch = Session.Epoch;
            int uses = altar.UsesLeftVar.Value;
            TarotProbe.Clear();
            Check($"{stage} Death is selected and aimed at the reader", Tarot.Aim(dead) == dead &&
                Exercises.SelectedTarot == TarotCard.Death && AfterlifeGhostCount() == 0 && Jobs.State(dead).Wait == 0);
            if (_failed != 0)
                yield break;
            yield return HubKey(Key.F);
            Check($"{stage} live F kills the reader and starts only the ordinary cooldown", Projection.IsCorpse(dead) &&
                TarotProbe.Draws == 1 && TarotProbe.Results == 1 && TarotProbe.Result.Card == TarotCard.Death &&
                TarotProbe.LastDraws == 0 && Jobs.State(dead).Wait > 0);
            yield return WaitForTarotGhost(dead, true, stage);
            if (_failed != 0)
                yield break;
            var ghost = (GhostController)game.GetControlledPlayerController();
            ulong id = ghost.NetworkObjectId;
            var origin = dead.CharacterController.transform.position;
            var other = Exercises.Mice[1].CharacterController.transform.position;
            MoveGhost(ghost, Vector3.Lerp(origin, other, .55f) + Vector3.up * .12f);
            yield return Delay(.2f);
            var item = Object.Instantiate(PrefabManager.instance.CheeseTrianglePrefab, ghost.GetItemPosition(), Quaternion.identity);
            item.NetworkObject.Spawn(destroyWithScene: true);
            try
            {
                if (item.CanBeInteractedBy(ghost))
                    item.StartInteract(ghost);
                yield return Delay(.25f);
                yield return WaitForTarotRoom();
                int ticket = revive ? 1 : 2;
                int seed = LastDrawSeed(ticket);
                var from = ghost.CharacterController.transform.position;
                Check($"{stage} the ghost carries real cheese away from its corpse", seed > 0 && LocalView.Afterlife &&
                    ghost.HeldObject == item && item.HeldBy == ghost && Vector3.Distance(origin, from) > .6f);
                if (_failed != 0)
                    yield break;
                TarotPicture(stage + "-ready");
                TarotProbe.Seed = seed;
                yield return HubKey(Key.F);
                TarotProbe.Seed = 0;
                var result = TarotProbe.Result;
                Room.Trace($"Tarot {stage} ticket={ticket} seed={seed} ghost={id} result={result.Card} " +
                    $"reveal={result.Reveal} new={result.Partner} count={TarotProbe.LastDraws} uses={uses}->{altar.UsesLeftVar.Value}");
                bool Once() => Session.Epoch == epoch && Exercises.SelectedTarot == TarotCard.Death &&
                    TarotProbe.LastDraws == 1 && TarotProbe.Draws == 1 && TarotProbe.Results == 2 &&
                    result.Valid && TarotProbe.Result.Equals(result) && result.Target == id && result.Caster == id &&
                    result.Card == (revive ? TarotCard.Angel : TarotCard.Fool) && result.Reveal == TarotCard.Angel &&
                    result.ShareDelta == 0 && altar.UsesLeftVar.Value == uses;
                Check($"{stage} ghost F draws once independently of the selected Death", Once());
                if (_failed != 0)
                    yield break;
                yield return Delay(.5f);
                Check($"{stage} the first Angel face only claims a revival on success", LastFace(copy, TarotCard.Angel, !revive));
                yield return Delay(.8f);
                var live = game.GetControlledPlayerController() as RatController;
                bool Outcome() => revive ?
                    live && live.IsSpawned && live != dead && live.IsControlled && live == Exercises.Mice[0] &&
                    live.OwnerClientId == owner && live.NetworkObjectId == result.Partner && !live.IsStunnedOrDead() &&
                    Jobs.State(live).Job == Job.Tarot && (!ghost || !ghost.IsSpawned) && AfterlifeGhostCount() == 0 &&
                    !live.HeldObject && !item.HeldBy && Vector3.Distance(live.CharacterController.transform.position, from) < .4f :
                    ghost && ghost.IsSpawned && ghost.IsControlled && Jobs.State(ghost).Job == Job.Ghost &&
                    result.Partner == 0 && AfterlifeGhostCount() == 1 && ghost.HeldObject == item && item.HeldBy == ghost;
                Check($"{stage} final face, held item and actual controlled body agree", Once() && Outcome() &&
                    Projection.IsCorpse(dead) && !LocalView.Afterlife && !HunterLabel(Words.Cards["tarot.last-action"]) &&
                    LastFace(copy, result.Card, false));
                TarotPicture(stage);
                yield return HubKey(Key.F);
                if (!revive)
                    Session.RequestTarot(id, game.NetworkManager.ServerTime.Time);
                Check($"{stage} a repeated F and a stale host request cannot redraw", Once() && Outcome());
            }
            finally
            {
                TarotProbe.Seed = 0;
                if (item && item.IsSpawned)
                {
                    if (item.HeldBy)
                        item.Drop(item.HeldBy);
                    item.NetworkObject.Despawn();
                }
            }
            if (_failed != 0)
                yield break;
            if (revive)
                yield return CheckSpentTarot(Exercises.Mice[0], altar, stage);
        }
    }
}
