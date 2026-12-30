using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckPack()
    {
        var game = GameManager.instance;
        bool isolated = Room.LegacyChecks && Room.Silent && Isolation.LocalProfile && Room.Ready &&
            game.InTestModeVar.Value && game.CurrentLevel.Id == LevelId.Restaurant && !ReorderLab.Requested &&
            Exercises.Mice.Length == 4 && Exercises.Chef;
        Check("pack requires a fresh isolated practice restaurant with four rats and one chef", isolated);
        if (!isolated)
            yield break;

        // 批处理可能没有实体键鼠。与道具伪装专项一样，补齐 PlayerInput 的整套键鼠方案。
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var previous = DrillInput.Move;
        DrillInput.Move = Vector2.zero;
        try
        {
            Room.Select(Course.Packer);
            yield return Delay(.65f);
            var rats = Exercises.Mice;
            var rat = rats[0];
            var chef = Exercises.Chef;
            var meal = Exercises.PackerFood;
            var spare = Exercises.PartnerFood;
            var food = meal ? meal.GetComponent<RatEatable>() : null;
            var goods = Object.FindObjectsByType<StealInteractable>(FindObjectsSortMode.None);
            var ring = goods.FirstOrDefault(item => item.GameGoal == GameGoal.StealRing);
            var sign = goods.FirstOrDefault(item => item.GameGoal == GameGoal.StealReservedSign);
            bool ready = Room.Current == Course.Packer && Exercises.CurrentJob == Job.Packer && rat.IsControlled &&
                !rat.HeldObject && food && !food.InstantlyEat && food.FoodAmount > 0 && !meal.HeldBy &&
                rat.PossibleInteractables.Contains(meal) && Held(rats[1], spare) && ring && sign &&
                !ring.HeldBy && !sign.HeldBy && ring.CanBeInteractedBy(rats[2]) && sign.CanBeInteractedBy(rats[3]);
            var eye = rat.FirstPersonCameraPosition;
            Room.Trace($"Pack eye={eye.position:F3} aim={eye.forward:F3} target={meal?.transform.position:F3} " +
                $"candidates={string.Join(",", rat.PossibleInteractables.Select(i => i.name))} " +
                $"partner={rats[1].HeldObject?.name} ring={ring?.NetworkObjectId} sign={sign?.NetworkObjectId}");
            Picture("pack-ready");
            Check("pack starts facing real food, with a loaded partner and both original steal items", ready);
            if (!ready)
                yield break;

            float elapsed = rat.TimeSinceTaunt;
            yield return HubKey(Key.F);
            Room.Trace($"Pack input keyboardAdded={keyboard != null} mouseAdded={mouse != null} " +
                $"scheme={InputController.instance.PlayerInput.currentControlScheme} taunt={elapsed:F3}->{rat.TimeSinceTaunt:F3}");
            Check("empty F taunts without using the skill", rat.TimeSinceTaunt < elapsed &&
                !rat.HeldObject && Jobs.State(rat) is { Wait: 0, PackUntil: 0 });
            // 原版 F 会带动相机。等回弹后再次核对准星，先单独检查 E，再让陪练取任务物。
            yield return Delay(.4f);
            food.IsPoisonedVar.Value = true;
            Room.Trace($"Pack before E eye={eye.position:F3} aim={eye.forward:F3} target={meal.transform.position:F3} " +
                $"canUse={rat.CanControlCharacter()} key={meal.InteractionKey} " +
                $"candidates={string.Join(",", rat.PossibleInteractables.Select(i => i.name))}");
            Check("poisoned cheese remains the E target after the empty taunt",
                rat.PossibleInteractables.Contains(meal) && meal.CanBeInteractedBy(rat));
            yield return HubKey(Key.E);
            Check("E alone picks up the original triangle", Held(rat, meal) && Held(rats[1], spare));
            // 测试模式放行原餐厅的两件任务物。陪练只省去走到物件旁的路，持有与掉落走原版。
            ring.StartInteract(rats[2]);
            sign.StartInteract(rats[3]);
            Check("native pickup gives both partners their respective steal items",
                Held(rats[2], ring) && Held(rats[3], sign));
            yield return Delay(.3f);
            var cargo = new PickUpInteractable[] { meal, spare, ring, sign };
            for (int i = 0; i < cargo.Length; i++)
            {
                var item = cargo[i];
                Room.Trace($"Pack hand {i} rat={rats[i].NetworkObjectId}/{rats[i].OwnerClientId} " +
                    $"holds={rats[i].HeldObject?.NetworkObjectId} target={item.name} {item.NetworkObjectId}/{item.OwnerClientId} " +
                    $"holder={item.HeldBy?.NetworkObjectId} spawned={item.IsSpawned} eligible={Pack.CanUse(rats[i])}");
            }
            bool OriginalHands() => cargo.Select((item, i) => Held(rats[i], item)).All(held => held);
            Check("E picks up poisoned food without eating, all four items still have their real holders",
                OriginalHands() && food.IsPoisonedVar.Value && !rat.IsPoisoned && food.CanBeInteractedBy(rat) &&
                !ring.IsInNest() && !sign.IsInNest() && Pack.CanUse(rat));
            if (!OriginalHands())
                yield break;

            var parts = cargo.SelectMany(item => item.GetComponentsInChildren<Renderer>(true)
                .Select(part => (Part: part, Off: part.forceRenderingOff, Name: $"{item.name}/{part.name}",
                    Kind: part.GetType().Name))).ToArray();
            var solids = cargo.SelectMany(item => item.GetComponentsInChildren<Collider>(true))
                .Select(part => (Part: part, Enabled: part.enabled)).ToArray();
            // 模型和牌面文字必须仍是原对象。粒子特效可以自行结束，存活期间仍核对原显隐值。
            bool Restored() => !GameObject.Find("RatLab · Parcel") && cargo.All(Visible) &&
                parts.All(pair => pair.Part ? pair.Part.forceRenderingOff == pair.Off : pair.Kind == "ParticleSystemRenderer");
            bool Physical() => solids.Length >= 4 && solids.All(pair => pair.Part && pair.Part.enabled == pair.Enabled);
            double Now() => rat.NetworkManager.ServerTime.Time;
            double before = Now();
            yield return HubKey(Key.F);
            var state = Jobs.State(rat);
            double until = state.PackUntil;
            Room.Trace($"Pack until={until:F3} now={Now():F3} cooldown={state.Cooldown} wait={state.Wait:F3}");
            Check("F starts one six-second team window and a thirty-second personal cooldown",
                until >= before + 6 && until <= Now() + 6 && state.Cooldown == 30 && state.Wait > 0 &&
                System.Math.Abs(until + 24 - (Now() + state.Wait)) < .02);
            Check("rat side keeps the original food, ring and sign, poison and native interactions",
                OriginalHands() && Restored() && Physical() && food.IsPoisonedVar.Value && food.CanBeInteractedBy(rat) &&
                LocalView.TryGetState(rat, out var own) && own.PackUntil == until);
            if (until <= Now())
                yield break;
            yield return HubKey(Key.F);
            Check("second F cannot extend the active window", Jobs.State(rat).PackUntil == until);
            Picture("pack-rat");

            // 专项不轮询课程快捷键，直接走和手动 T、G 相同的入口，等 LateUpdate 更新本机模型。
            Room.Assist(Key.T);
            yield return Delay(.3f);
            Check("chef sees four identical rice bags without extra network objects, physics or ownership changes",
                chef.IsControlled && LocalView.TryGetState(chef, out var shown) && shown.PackUntil == until &&
                OriginalHands() && Physical() && parts.All(pair => pair.Part && pair.Part.forceRenderingOff) &&
                food.IsPoisonedVar.Value && !rat.IsPoisoned && Bags(cargo));
            Picture("pack-chef");
            Room.Assist(Key.T);
            yield return Delay(.2f);
            Check("returning to the rat restores all original renderers before expiry",
                rat.IsControlled && OriginalHands() && Restored() && Jobs.State(rat).PackUntil == until);
            Room.Assist(Key.T);
            yield return Delay(.2f);
            Check("the same window reappears on chef view without duplicate bags", chef.IsControlled && Bags(cargo));
            Check("both perspective changes preserve all four original collider states", Physical());

            Room.Assist(Key.G);
            yield return Delay(.2f);
            Check("G reveals just the dropped snack", !spare.HeldBy && !rats[1].HeldObject &&
                Visible(spare) && Bags(meal, ring, sign));
            ring.Drop(rats[2]);
            yield return Delay(.15f);
            Check("the dropped ring is visible and can be handed off", !ring.HeldBy && !rats[2].HeldObject &&
                Visible(ring) && ring.CanBeInteractedBy(rats[1]) && Bags(meal, sign));
            if (!rats[1].HeldObject && !ring.HeldBy && ring.CanBeInteractedBy(rats[1]))
                ring.StartInteract(rats[1]);
            yield return Delay(.32f);
            Check("late ring pickup gets a bag on the new holder without a second cast",
                Held(rats[1], ring) && !rats[2].HeldObject && Bags(meal, ring, sign) && Jobs.State(chef).PackUntil == until);
            var pickup = rats[3].GetComponentInChildren<RatPickupInteractable>();
            if (pickup && pickup.CanBeInteractedBy(chef))
                pickup.StartInteract(chef);
            yield return Delay(.25f);
            Check("a native grab holds the real rat and reveals its dropped sign",
                chef.HeldRat == rats[3] && rats[3].IsHeldByChef && !rats[3].HeldObject && !sign.HeldBy &&
                Visible(sign) && Held(rats[1], ring) && Held(rat, meal) && Bags(meal, ring));
            // 松口、转手和抓持均已由原版结算。到期只与这次抓持之后的同一组碰撞体比较。
            var afterGrab = solids.Select(pair => (pair.Part, Enabled: pair.Part && pair.Part.enabled)).ToArray();
            Room.Trace($"Pack after grab now={Now():F3} originalPhysics={Physical()} " +
                $"colliders={string.Join(",", afterGrab.Select(p => p.Part ? $"{p.Part.name}:{p.Enabled}" : "missing"))}");
            Picture("pack-caught");

            float limit = Time.unscaledTime + 8f;
            while (Now() < until + .3 && Time.unscaledTime < limit)
                yield return null;
            var end = Jobs.State(rat);
            Room.Trace($"Pack expiry now={Now():F3} until={until:F3} state={end.PackUntil:F3} wait={end.Wait:F3} " +
                $"parcel={GameObject.Find("RatLab · Parcel") != null} poison={food.IsPoisonedVar.Value} " +
                $"ring={Held(rats[1], ring)} meal={Held(rat, meal)} originalPhysics={Physical()}");
            foreach (var (part, off, name, kind) in parts)
                if (!part || part.forceRenderingOff != off)
                    Room.Trace($"Pack renderer {name} kind={kind} original={off} end={(part ? part.forceRenderingOff.ToString() : "gone")}");
            foreach (var (part, enabled) in afterGrab)
                if (!part || part.enabled != enabled)
                    Room.Trace(part ? $"Pack collider {part.name} afterGrab={enabled} end={part.enabled}" : "Pack collider gone");
            Check("expiry ends packing and keeps the original cooldown", Now() >= until &&
                end is { Wait: > 0, PackUntil: 0 } && System.Math.Abs(Now() + end.Wait - until - 24) < .02);
            Check("expiry removes all bags and restores the original renderers", Restored());
            Check("expiry preserves all post-grab colliders", Physical() &&
                afterGrab.All(p => p.Part && p.Part.enabled == p.Enabled));
            Check("expiry preserves the poison and the real holders", food.IsPoisonedVar.Value &&
                Held(rats[1], ring) && Held(rat, meal));
            Picture("pack-open");

            foreach (var task in new[] { ring, sign })
            {
                int round = Round.Id;
                Room.Retry();
                yield return Delay(.55f);
                bool reset = Round.Id != round && rat.IsControlled && !chef.IsHoldingItem && !rat.HeldObject &&
                    !ring.HeldBy && !sign.HeldBy && Visible(ring) && Visible(sign) && !GameObject.Find("RatLab · Parcel") &&
                    Jobs.State(rat) is { Wait: 0, PackUntil: 0 } && task.CanBeInteractedBy(rat);
                Check($"fresh round before {task.GameGoal} clears the grip, old masks and timers", reset);
                if (!reset)
                    yield break;
                task.StartInteract(rat);
                yield return Delay(.2f);
                yield return HubKey(Key.F);
                Room.Assist(Key.T);
                yield return Delay(.3f);
                Check($"{task.GameGoal} can itself start packing with a real partner",
                    chef.IsControlled && Held(rat, task) && Jobs.State(chef).PackUntil > Now() &&
                    Held(rats[1], Exercises.PartnerFood) && Bags(task, Exercises.PartnerFood));
            }
        }
        finally
        {
            DrillInput.Move = previous;
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            Room.Select(Course.Sprint);
        }
        yield return Delay(.4f);
        Check("leaving while packed restores the scene and clears the team window",
            Exercises.Mice[0].IsControlled && !Exercises.Chef.IsHoldingItem && Pack.Until == 0 &&
            !GameObject.Find("RatLab · Parcel") && Jobs.State(Exercises.Mice[0]).PackUntil == 0 &&
            Object.FindObjectsByType<StealInteractable>(FindObjectsSortMode.None)
                .Count(item => !item.HeldBy && Visible(item)) >= 2);

        static bool Held(RatController holder, PickUpInteractable item) => item && item.IsSpawned &&
            holder.HeldObject == item && item.HeldBy == holder && item.OwnerClientId == holder.OwnerClientId;

        static bool Visible(PickUpInteractable item) => item && item.IsSpawned &&
            item.GetComponentsInChildren<MeshRenderer>().Any(part => part.enabled && !part.forceRenderingOff);

        static void Picture(string name)
        {
            if (Room.HasArg("-ratlab-preview") && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                Snapshot(name, width: 1280, height: 720);
        }

        static bool Bags(params PickUpInteractable[] items)
        {
            var models = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(part => part.name == "RatLab · Parcel").ToArray();
            var bag = GameObject.Find("rice") ?? GameObject.Find("rice (1)");
            Room.Trace($"Pack parcels {models.Length}/{items.Length} " +
                $"centers={string.Join(", ", models.Select(m => m.bounds.center.ToString("F2")))} " +
                $"items={string.Join(", ", items.Select(i => $"{i.name} {i.transform.position:F2}"))}");
            return bag && models.Length == items.Length && models.All(model =>
                model.enabled && !model.forceRenderingOff && model.sharedMaterial == bag.GetComponent<MeshRenderer>().sharedMaterial &&
                model.GetComponent<MeshFilter>().sharedMesh == bag.GetComponent<MeshFilter>().sharedMesh &&
                model.transform.localScale == models[0].transform.localScale &&
                model.GetComponents<Component>().All(c => c is Transform or MeshRenderer or MeshFilter)) &&
                items.All(item => item.GetComponentsInChildren<Renderer>(true).All(part => part.forceRenderingOff) &&
                    models.Count(model => Vector3.Distance(model.bounds.center, item.transform.position) < .1f) == 1);
        }
    }
}
