using System.Collections;
using System.Linq;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // H 选课后运行。分段放到书架、奶酪和管口附近，拿取、穿管、取消及吃完均走原版操作。
    private static IEnumerator CheckVaultSnack()
    {
        var copy = PracticeHud.Copy;
        var rat = Exercises.Mice[0];
        var book = Object.FindAnyObjectByType<BookInteractable>();
        static PickUpInteractable[] Wedges() => Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(item => item.IsSpawned && item.name.StartsWith("CheeseTriangle (", System.StringComparison.Ordinal) &&
                item.ItemId == "cheese").ToArray();
        bool Fresh()
        {
            var wedges = Wedges();
            return TourReady(PracticeCatalog.Vault) && VaultSnack.Active && !VaultSnack.Opened &&
                !VaultSnack.Completed && !VaultSnack.Exhausted && !VaultSnack.Carrying && !Room.ShowSkills &&
                wedges.Length == 14 && wedges.All(VaultSnack.Registered) &&
                RingScore(0) && HubLabel("Goal") == copy["vault.office"];
        }
        Check("vault starts in the office with the original closed bookcase and fourteen wedges", Fresh() &&
            book && book.CanBeInteractedBy(rat) && !book.CanBeInteractedBy(Exercises.Chef) &&
            LayoutDrills.Standing(rat, new Vector3(-7.69f, 0, -1.98f)));
        if (_failed != 0)
            yield break;
        HubSnapshot("vault-office");

        IEnumerator Use(Interactable target, Vector3 feet, Vector3 face)
        {
            if (!target)
            {
                Check("vault original interactable present", false);
                yield break;
            }
            CoffeeStart(rat, feet, face);
            yield return Delay(.25f);
            foreach (var step in LayoutDrills.Aim(rat, target, face))
                yield return step;
            bool selected = LayoutDrills.Selected(rat, target) && rat.CharacterController.isGrounded;
            Check($"vault aims at the original {target.name}", selected);
            if (selected)
                yield return HubKey(Key.E);
        }

        IEnumerator Open()
        {
            // 书旁空位在节日礼物与机关书之间。开关先改变，柜体稍后才到终点。
            yield return Use(book, new Vector3(-6.738f, 1.51f, -2.133f), Vector3.forward);
            float limit = Time.unscaledTime + book.MoveTime + 2;
            while (!Near(book.BookCaseTransform.position, book.BookCaseTarget.position) && Time.unscaledTime < limit)
                yield return null;
            Check("vault book slides all the way and cannot be pulled twice", VaultSnack.Opened &&
                !book.CanBeInteractedBy(rat) && Near(book.BookCaseTransform.position, book.BookCaseTarget.position) &&
                !VaultSnack.Completed && HubLabel("Goal") == copy["vault.enter"]);
        }
        yield return Open();
        if (_failed != 0)
            yield break;

        IEnumerator Home(PickUpInteractable item)
        {
            var tube = Object.FindObjectsByType<TeleportTube>(FindObjectsSortMode.None).First(t =>
                !t.IsNestTeleporter && t.IsSpawned && t.LinkedTeleporter && t.LinkedTeleporter.IsNestTeleporter);
            rat.TeleportTo(tube.StartPoint.position, Quaternion.LookRotation(tube.EndPoint.position - tube.StartPoint.position));
            Physics.SyncTransforms();
            yield return Delay(.2f);
            yield return WalkThroughTube(tube, $"vault carries {item.name} through the {tube.MyLocation} pipe");
            var move = DrillInput.Move;
            try
            {
                DrillInput.Move = Vector2.up;
                for (int i = 0; i < 42 && (rat.GetRatLocation() != RatLocation.InNest || rat.GetCurrentTeleport()); i++)
                    yield return new WaitForFixedUpdate();
            }
            finally { DrillInput.Move = move; }
            yield return Delay();
            Check("vault arrival with food alone gives no credit", rat.HeldObject == item && item.HeldBy == rat &&
                rat.GetRatLocation() == RatLocation.InNest && !rat.GetCurrentTeleport() && !VaultSnack.Completed);
        }

        IEnumerator Eat(bool cancel = false)
        {
            var food = rat.HeldObject?.GetComponent<RatEatable>();
            bool offered = food && !food.InstantlyEat && rat.PossibleInteractables.Contains(food) && food.CanBeInteractedBy(rat);
            Check("vault offers native eating on the held wedge", offered);
            if (!offered)
                yield break;
            var state = new MouseState { position = Mouse.current.position.ReadValue() };
            InputSystem.QueueStateEvent(Mouse.current, state.WithButton(MouseButton.Right));
            try
            {
                float end = Time.unscaledTime + food.InteractionTime + 2;
                while (food.IsSpawned && Time.unscaledTime < end && (!cancel || food.FillAmountVar.Value < .25f))
                    yield return null;
            }
            finally { InputSystem.QueueStateEvent(Mouse.current, state.WithButton(MouseButton.Right, false)); }
            yield return Delay(.2f);
            Check(cancel ? "vault partial bite keeps the wedge" : "vault native eating consumes the held wedge",
                cancel ? food.IsSpawned && !food.IsTimingVar.Value && food.FillAmountVar.Value is > 0 and < 1 &&
                    rat.HeldObject == food.PickupInteractable : !food.IsSpawned && !rat.HeldObject);
        }

        var kitchen = GameObject.Find("/CheeseTriangle")?.GetComponent<PickUpInteractable>();
        yield return Use(kitchen, new Vector3(.54f, 1.142f, .78f), Vector3.right);
        Check("vault rejects ordinary kitchen cheese with the same item id",
            kitchen && !VaultSnack.Registered(kitchen) && VaultSnack.WrongCheese &&
            !VaultSnack.Carrying && HubLabel("Goal") == copy["vault.wrong"]);
        if (_failed != 0)
            yield break;
        yield return Home(kitchen);
        yield return Eat();
        Check("vault eating kitchen cheese in the nest does not count", !VaultSnack.Completed && RingScore(0));

        var shelf = new Vector3(-7.25f, .684f, 8.48f);
        var early = GameObject.Find("/CheeseTriangle (17)")?.GetComponent<PickUpInteractable>();
        yield return Use(early, shelf, Vector3.right);
        Check("vault offers the route home on pickup", VaultSnack.Carrying && !VaultSnack.InNest &&
            HubLabel("Goal") == copy["vault.home"]);
        if (_failed != 0)
            yield break;
        yield return Eat();
        Check("vault eating on the shelf costs a wedge without completion",
            !VaultSnack.Completed && !VaultSnack.Exhausted && Wedges().Length == 13 && RingScore(0));
        if (_failed != 0)
            yield break;

        // 模拟其余食物按原版垃圾桶路径耗尽，不能把退场当成成功。R 必须重建原架和暗门。
        foreach (var item in Wedges())
            item.DespawnServerRpc();
        yield return Delay();
        Check("vault exhaustion offers retry without completing", !VaultSnack.Completed && VaultSnack.Exhausted &&
            HubLabel("Goal") == copy["vault.empty"]);
        int round = Round.Id;
        yield return HubKey(Key.R);
        yield return HubAwaitLoad("vault-snack", round);
        Check("vault retry reloads both the food and book", !book && !early && Fresh());
        if (_failed != 0)
            yield break;
        rat = Exercises.Mice[0];
        book = Object.FindAnyObjectByType<BookInteractable>();
        yield return Open();
        var delivery = GameObject.Find("/CheeseTriangle (17)")?.GetComponent<PickUpInteractable>();
        yield return Use(delivery, shelf, Vector3.right);
        Check("vault new original wedge is held after reopening", VaultSnack.Opened && VaultSnack.Carrying);
        if (_failed != 0)
            yield break;
        yield return Home(delivery);
        Check("vault eat prompt appears only in the nest", VaultSnack.InNest && HubLabel("Goal") == copy["vault.eat"]);
        HubSnapshot("vault-nest");
        yield return Eat(cancel: true);
        Check("vault early release grants nothing", !VaultSnack.Completed && VaultSnack.InNest);
        yield return Eat();
        Check("vault finishes only on the full bite in the nest without awarding a star",
            VaultSnack.Completed && !VaultSnack.Carrying && RingScore(0) && HubLabel("Goal") == copy["vault.done"]);
        yield return HubSelect("sprint");
        Check("vault exit discards all lesson state and restores the restaurant",
            !VaultSnack.Active && !VaultSnack.Opened && !VaultSnack.Completed && !book && !delivery && Wedges().Length == 14);
    }
}
