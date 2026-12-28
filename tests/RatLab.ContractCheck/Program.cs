using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// 本机检查只读元数据，不执行游戏代码。CI 只运行不依赖游戏的规则测试。
if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: RatLab.ContractCheck <Managed> <BepInEx core> <compiled plugins>");
    return 2;
}

using var resolver = new DefaultAssemblyResolver();
foreach (string path in args)
    resolver.AddSearchDirectory(path);
var options = new ReaderParameters { AssemblyResolver = resolver };
using var game = AssemblyDefinition.ReadAssembly(Path.Combine(args[0], "Assembly-CSharp.dll"), options);
var expected = new Dictionary<string, (string Id, int Patches)>
{
    ["RatLab.API"] = ("ratlab.api", 5),
    ["RatLab.Config"] = ("ratlab.config", 0),
    ["RatLab.QoL"] = ("ratlab.qol", 8),
    ["RatLab.Advanced"] = ("ratlab.advanced", 49)
};

foreach (var item in expected)
{
    string name = item.Key;
    using var plugin = AssemblyDefinition.ReadAssembly(Path.Combine(args[2], name + ".dll"), options);
    var module = plugin.MainModule;
    var entry = module.Types.Single(t => t.BaseType?.FullName == "BepInEx.BaseUnityPlugin");
    var metadata = entry.CustomAttributes.Single(a => a.AttributeType.Name == "BepInPlugin").ConstructorArguments;
    Require((string)metadata[0].Value == item.Value.Id, $"Bad BepInPlugin identity on {name}");
    string version = (string)metadata[2].Value;
    Require(version == plugin.Name.Version.ToString(plugin.Name.Version.Revision == 0 ? 3 : 4) &&
        plugin.Name.Version == typeof(Program).Assembly.GetName().Version, $"Plugin version mismatch on {name}.");
    var dependencies = entry.CustomAttributes.Where(a => a.AttributeType.FullName == "BepInEx.BepInDependency").ToArray();
    var siblings = module.AssemblyReferences.Where(a => a.Name.StartsWith("RatLab.", StringComparison.Ordinal)).ToArray();
    if (name == "RatLab.API")
        Require(siblings.Length == 0 && dependencies.Length == 0, "API has a reverse dependency.");
    else
    {
        Require(siblings.Length == 1 && siblings[0].Name == "RatLab.API" && siblings[0].Version == plugin.Name.Version,
            $"{name} must reference only the matching RatLab.API assembly.");
        // BepInEx 的 (GUID, minimumVersion) 重载设为硬依赖。仅指定 GUID 或传入枚举都没有版本下限。
        Require(dependencies.Length == 1, $"{name} must declare one Base dependency.");
        var dependency = dependencies[0].ConstructorArguments;
        Require(dependency.Count == 2 && dependency[0].Value as string == expected["RatLab.API"].Id &&
            dependency[1].Value as string == version, $"{name} must require Base {version} as a hard dependency.");
    }

    var patches = new List<Hook>();
    MethodDefinition? taunt = null;
    foreach (var type in module.Types)
    {
        foreach (var method in type.Methods.Where(m => m.CustomAttributes.Any(a =>
                     a.AttributeType.Name is "HarmonyPrefix" or "HarmonyPostfix" or "HarmonyTranspiler")))
        {
            var arguments = type.CustomAttributes.Concat(method.CustomAttributes)
                .Where(a => a.AttributeType.Name == "HarmonyPatch")
                .SelectMany(a => a.ConstructorArguments).ToList();
            string target = arguments.Select(a => a.Value).OfType<TypeReference>().Single().FullName;
            string member = arguments.Select(a => a.Value).OfType<string>().Single();
            if (arguments.Any(a => a.Type.Name == "MethodType" && Convert.ToInt32(a.Value) == 1))
                member = "get_" + member;
            var gameType = game.MainModule.GetType(target) ?? throw new InvalidDataException($"Missing {target}");
            var parameterTypes = arguments.Where(a => a.Type.FullName == "System.Type[]")
                .Select(a => ((CustomAttributeArgument[])a.Value).Select(t => ((TypeReference)t.Value).FullName))
                .SingleOrDefault();
            var candidates = gameType.Methods.Where(m => m.Name == member &&
                (parameterTypes == null || m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(parameterTypes))).ToList();
            Require(candidates.Count == 1, $"{target}.{member}: expected one target, found {candidates.Count}");
            if (target == "RatController" && member == "TauntClientRpc" &&
                method.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPrefix"))
                taunt = candidates[0];
            if (target == "FootstepPlayer" && member == "PlaySound")
                CheckFootsteps(method, candidates[0]);
            if (!method.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyTranspiler"))
                CheckParameters(method, candidates[0]);
            else
                CheckTranspiler(candidates[0]);
            patches.Add(new Hook(candidates[0], method));
            Console.WriteLine($"  {target}.{member} -> {type.Name}.{method.Name}");
        }
    }
    Require(patches.Count == item.Value.Patches, $"{name}: expected {item.Value.Patches} patches, found {patches.Count}.");
    if (name == "RatLab.API")
        CheckTaunt(taunt ?? throw new InvalidDataException("API must handle taunts before TauntClientRpc sends."));
    if (name == "RatLab.Advanced")
    {
        CheckBellSound(module);
        CheckPuppetCapture(patches);
        CheckPuppetLook(patches);
        RequireHook(patches, "System.Void InteractElement::UpdateText()", "HarmonyPostfix", "NativeHud");
        CheckPuppetView(patches);
        CheckGoalLock(patches);
        CheckMoleResult(patches);
        CheckMoleVision(game.MainModule, module);
        CheckBowling(game.MainModule, module);
    }

    int refs = 0;
    foreach (var member in module.GetMemberReferences())
    {
        string scope = member.DeclaringType.Scope.Name;
        if (scope is "mscorlib" or "netstandard" || scope.StartsWith("System", StringComparison.Ordinal))
            continue;
        Require(member.Resolve() != null, $"Unresolved member: {member.FullName}");
        refs++;
    }
    Console.WriteLine($"{name}: {patches.Count} patch registrations, {refs} external member references verified.");
}
return 0;

static void CheckTaunt(MethodDefinition client)
{
    var server = client.DeclaringType.Methods.SingleOrDefault(m => m.FullName == "System.Void RatController::TauntServerRpc()")
        ?? throw new InvalidDataException("Missing RatController.TauntServerRpc().");
    Require(server.HasThis && server.HasBody && server.CustomAttributes.Any(a =>
        a.AttributeType.FullName == "Unity.Netcode.ServerRpcAttribute") &&
        client.CustomAttributes.Any(a => a.AttributeType.FullName == "Unity.Netcode.ClientRpcAttribute"),
        "RatController taunt RPC roles changed.");
    // API 前缀只接受本次嘲讽，要求房主已将同一只鼠的计时清零。
    var send = Calls(server, "System.Void RatController::TauntClientRpc()")[0];
    var reset = send.Previous?.Previous;
    Require(send.Previous?.OpCode.Code == Code.Ldarg_0 && reset?.OpCode.Code == Code.Stfld &&
        reset.Operand is FieldReference { FullName: "System.Single RatController::TimeSinceTaunt" } &&
        reset.Previous?.OpCode.Code == Code.Ldc_R4 && reset.Previous.Operand is 0f &&
        reset.Previous.Previous?.OpCode.Code == Code.Ldarg_0,
        "TauntServerRpc must reset TimeSinceTaunt to 0 before calling TauntClientRpc on the same rat.");
}

static void CheckFootsteps(MethodDefinition patch, MethodDefinition play)
{
    Require(patch.ReturnType.MetadataType == MetadataType.Boolean &&
        patch.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPrefix") &&
        play.HasThis && play.HasBody && play.FullName == "System.Void FootstepPlayer::PlaySound(UnityEngine.Vector3,UnityEngine.Vector3)",
        "The chef footstep gate must be a bool prefix on PlaySound(position, velocity).");
    foreach (string side in new[] { "Left", "Right" })
    {
        var step = play.DeclaringType.Methods.Single(m => m.Name == "FootstepEvent" + side);
        Calls(step, play.FullName);
    }
    Calls(play, "System.Void GameCamera::FootstepShake(UnityEngine.Vector3)");
    Calls(play, "System.Void Extensions::PlayOneShotWithParameters(FMODUnity.EventReference,UnityEngine.Vector3," +
        "UnityEngine.Vector3,System.ValueTuple`2<System.String,System.Single>[])", hasThis: false);
}

static void CheckBellSound(ModuleDefinition module)
{
    var sound = module.GetType("RatLab.Advanced.CloakSound")
        ?? throw new InvalidDataException("Missing cloak bell playback.");
    var apply = sound.Methods.Single(m => m.Name == "Apply");
    Require(apply.Body.Instructions.Count(i => i.OpCode.Code == Code.Ldfld &&
        i.Operand is FieldReference { FullName: "FMODUnity.EventReference BellInteractable::BellSound" }) == 1,
        "Cloaking must use the original bell sound.");
    Calls(apply, "System.Void Extensions::Play(FMODUnity.EventReference,UnityEngine.Vector3)", hasThis: false);
    Require(!sound.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i =>
        i.Operand is MethodReference call && (call.DeclaringType.Name == "BellInteractable" ||
            call.Name.EndsWith("Rpc", StringComparison.Ordinal))),
        "Cloaking may play a local sound without ringing the task bell or invoking RPCs.");
}

static Hook RequireHook(List<Hook> patches, string signature, string kind, string? owner = null, bool hasThis = true)
{
    var matches = patches.Where(p => p.Original.FullName == signature &&
        (owner == null || p.Handler.DeclaringType.Name == owner) &&
        p.Handler.CustomAttributes.Any(a => a.AttributeType.Name == kind)).ToArray();
    Require(matches.Length == 1, $"{signature}: expected one {kind} from {owner ?? "Advanced"}, found {matches.Length}.");
    var hook = matches[0];
    Require(hook.Original.HasThis == hasThis && hook.Original.HasBody && hook.Handler.IsStatic,
        $"Expected a static patch on {(hasThis ? "an instance" : "a static")} method with IL: {signature}");
    return hook;
}

static void CheckPuppetCapture(List<Hook> patches)
{
    const string grab = "System.Void RatPickupInteractable::PickUpRatServerRpc(" +
        "Unity.Netcode.NetworkBehaviourReference,Unity.Netcode.NetworkBehaviourReference)";
    var cloak = RequireHook(patches, grab, "HarmonyPrefix", "CloakGuard");
    var puppet = RequireHook(patches, grab, "HarmonyPrefix", "Puppet");
    Require(cloak.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        puppet.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        puppet.Original.CustomAttributes.Any(a => a.AttributeType.FullName == "Unity.Netcode.ServerRpcAttribute"),
        "Cloaking and puppetry must both be able to stop the original grab RPC.");
    // HarmonyX 在前一个前缀拒绝后仍会执行后续前缀。转抓须最后读取裁决，不能绕过禁抓。
    Require(puppet.Handler.Parameters.Any(p => p.Name == "__runOriginal" && !p.ParameterType.IsByReference) &&
        puppet.Handler.CustomAttributes.Any(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPriority" &&
            a.ConstructorArguments.Single().Value is 0),
        "The puppet redirect must read __runOriginal at Priority.Last.");
    Calls(puppet.Handler, grab);
    var instant = puppet.Original.DeclaringType.Methods.Single(m => m.Name == "CompleteInstantInteraction");
    Calls(instant, grab);
    const string reference = "Unity.Netcode.NetworkVariable`1<Unity.Netcode.NetworkBehaviourReference>";
    var writes = Calls(puppet.Original, $"System.Void {reference}::set_Value(!0)", 2);
    Require(writes[0].Previous?.Previous?.Previous?.Operand is FieldReference rat &&
        rat.FullName == reference + " RatController::HeldByVar" &&
        writes[1].Previous?.Previous?.Previous?.Operand is FieldReference chef &&
        chef.FullName == reference + " ChefController::HeldRatVar",
        "The original grab must update both sides of the holding relationship.");
}

static void CheckPuppetLook(List<Hook> patches)
{
    var hat = RequireHook(patches, "System.Void HatHolder::SetIndex(System.Int32)", "HarmonyPrefix", "PuppetLook");
    Require(hat.Handler.Parameters.Any(p => p.Name == "__instance") &&
        hat.Handler.Parameters.Any(p => p.Name == "id" && p.ParameterType.IsByReference),
        "The disguise must replace the hat ID only on the actor's holder.");
    // 只改当前调用的参数，下一帧仍由原版从玩家自己的网络变量读取帽子编号。
    var update = hat.Original.Module.GetType("PlayerController").Methods.Single(m => m.Name == "Update");
    var set = Calls(update, hat.Original.FullName)[0];
    Require(set.Previous?.Operand is MethodReference read &&
        read.FullName == "!0 Unity.Netcode.NetworkVariable`1<System.Int32>::get_Value()" &&
        LoadsField(set.Previous.Previous, "Unity.Netcode.NetworkVariable`1<System.Int32> PlayerController::HatIndexVar"),
        "PlayerController.Update must pass the player's own HatIndexVar to HatHolder.SetIndex.");
    Calls(hat.Handler, "System.Void Unity.Netcode.NetworkVariable`1<System.Int32>::set_Value(!0)", 0);
    foreach (string method in new[] { "Tick", "Reset" })
        Calls(hat.Handler.DeclaringType.Methods.Single(m => m.Name == method), "System.Void RatAnimation::SetSkin(System.Int32)");
}

static void CheckPuppetView(List<Hook> patches)
{
    const string control = "System.Boolean PlayerController::CanControlCharacter()";
    var camera = RequireHook(patches, "System.Void GameCamera::LateUpdate()", "HarmonyTranspiler");
    var guard = RequireHook(patches, camera.Original.FullName, "HarmonyPostfix", "PuppetView");
    Require(guard.Handler.Parameters.Any(p => p.Name == "___camVelo" && p.ParameterType.IsByReference) &&
        camera.Original.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldflda &&
            i.Operand is FieldReference { FullName: "UnityEngine.Vector3 GameCamera::camVelo" }),
        "The spectator guard must be able to reset the camera smoothing velocity.");
    Calls(guard.Handler, "System.Boolean UnityEngine.Physics::CheckSphere(UnityEngine.Vector3,System.Single," +
        "System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    Calls(guard.Handler, "System.Boolean UnityEngine.Physics::SphereCast(UnityEngine.Vector3,System.Single," +
        "UnityEngine.Vector3,UnityEngine.RaycastHit&,System.Single,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    foreach (var signature in new[] { control, "System.Boolean RatController::InFirstPerson()" })
    {
        var hook = RequireHook(patches, signature, "HarmonyPostfix");
        Require(hook.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.IsByReference),
            $"{signature}: the spectator postfix must be able to change the result.");
    }
    var emote = RequireHook(patches, "System.Void GameScreen::UpdateEmoteMenu(PlayerController)", "HarmonyPrefix");
    Require(emote.Handler.Parameters.Any(p => p.Name == "localPlayer" && p.ParameterType.IsByReference),
        "The emote gate must be able to clear the local player for this call.");

    // 观战只暂停角色操作。按键说话和语音追踪仍按本来的玩家身份处理。
    var movement = RequireHook(patches, "System.Void RatController::FixedUpdate()", "HarmonyPrefix");
    Require(movement.Handler.ReturnType.MetadataType == MetadataType.Boolean,
        "The outer rat must be able to skip its own movement.");
    Calls(movement.Original, control);
    Calls(RequireHook(patches, "System.Void PlayerController::PerformInteractions()", "HarmonyPrefix").Original, control);
    MethodDefinition Update(string type) => camera.Original.Module.GetType(type)?.Methods.SingleOrDefault(m =>
        m.FullName == $"System.Void {type}::Update()" && m.HasThis && m.HasBody)
        ?? throw new InvalidDataException($"Missing {type}.Update().");
    Calls(Update("RatController"), control, 7);
    var manager = Update("GameManager");
    Calls(manager, "System.Boolean InputController::GetPushToTalk()");
    Calls(manager, control, 0);
    var tracker = Update("Dissonance.Integrations.Unity_NFGO.CustomPlayerTracker");
    Calls(tracker, "System.Boolean PlayerController::get_IsControlled()", 2);
    Calls(tracker, control, 0);
    Require(tracker.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld && i.Operand is FieldReference field &&
        field.FullName == "Unity.Netcode.NetworkVariable`1<System.UInt64> PlayerController::ControllingClientIdVar"),
        "Voice tracking must still read the controlling client's identity.");
}

static void CheckGoalLock(List<Hook> patches)
{
    Hook Gate(string signature)
    {
        var hook = RequireHook(patches, signature, "HarmonyPrefix");
        Require(hook.Handler.ReturnType.MetadataType == MetadataType.Boolean, $"{signature}: expected a bool gate.");
        return hook;
    }

    const string check = "System.Void GameManager::CheckWinConditions()";
    var before = RequireHook(patches, check, "HarmonyPrefix");
    var after = RequireHook(patches, check, "HarmonyPostfix");
    Require(before.Handler.DeclaringType == after.Handler.DeclaringType &&
        before.Handler.Parameters.Any(p => p.Name == "__state" && p.ParameterType.FullName == "System.Int32&") &&
        after.Handler.Parameters.Any(p => p.Name == "__state" && p.ParameterType.FullName == "System.Int32"),
        "CheckWinConditions must share the original rating through Harmony __state.");

    // 只跳过这一项的扣星，保留同一轮的其他胜负检查。整批任务结算后再起锁。
    var goal = Gate("System.Boolean GameManager::GoalIsCompleteNow(GameGoal)");
    Calls(goal.Original, "System.Boolean IGameGoalObject::get_IsCompleted()");
    // 两个查询都会清空 CheckWinConditions 正在遍历的列表。
    Calls(goal.Handler, "System.Boolean GameManager::GoalIsActive(GameGoal)", 0);
    Calls(goal.Handler, "System.Collections.Generic.List`1<GameGoal> GameManager::GetCurrentGoals()", 0);
    var test = Calls(before.Original, goal.Original.FullName)[0];
    var write = Calls(before.Original, "System.Void Unity.Netcode.NetworkVariable`1<System.Int32>::set_Value(!0)")[0];
    Require(test.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S && test.Next.Operand is Instruction skip &&
        skip.Offset > write.Offset && before.Original.Body.Instructions.Any(i => i.Offset > test.Offset &&
            i.Offset < write.Offset && LoadsField(i, "Unity.Netcode.NetworkVariable`1<System.Int32> GameManager::RestaurantRatingVar")) &&
        write.Previous?.OpCode.Code == Code.Sub && write.Previous.Previous?.OpCode.Code == Code.Ldc_I4_1,
        "A false GoalIsCompleteNow must bypass the one-star rating deduction.");

    var start = Gate("System.Void Interactable::StartInteract(PlayerController)");
    Require(start.Handler.Parameters.Any(p => p.Name == "po"), "The goal lock must identify who is dropping the item.");
    Calls(start.Original, "System.Void Interactable::CompleteInstantInteraction(PlayerController)");
    Calls(start.Original, "System.Void Interactable::StartTimedInteractionServerRpc(Unity.Netcode.NetworkBehaviourReference)", 2);
    Calls(start.Original, "System.Void Interactable::PerformTapServerRpc(Unity.Netcode.NetworkBehaviourReference)");
    var timer = Gate("System.Void Interactable::LateUpdate()").Original;
    var complete = Calls(timer, "System.Void Interactable::CompleteStatusInteraction(PlayerController)")[0];
    Require(timer.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Offset < complete.Offset &&
        i.Operand is FieldReference { FullName: "System.Single Interactable::interactionTimer" }),
        "LateUpdate must still advance the interaction timer before completion.");

    // 自动判定装置在各自的 Update 写入完成标记。马桶还会消耗掉进检测区的物品。
    foreach (var (type, field) in new[]
    {
        ("SinkOverflow", "IsOverflownVar"), ("BeerTapGoal", "IsCompletedVar"), ("GasLeakGoal", "IsCompletedVar"),
        ("Computer", "IsCompletedVar"), ("SafeInteractable", "WasCrackedVar"), ("PhoneInteractable", "IsCompletedVar")
    })
    {
        var update = Gate($"System.Void {type}::Update()").Original;
        var set = Calls(update, "System.Void Unity.Netcode.NetworkVariable`1<System.Boolean>::set_Value(!0)")[0];
        Require(set.Previous?.OpCode.Code == Code.Ldc_I4_1 &&
            LoadsField(set.Previous.Previous, $"Unity.Netcode.NetworkVariable`1<System.Boolean> {type}::{field}"),
            $"{type}.Update must still set {field} to true.");
    }
    var toilet = Gate("System.Void ClogToiletInteractable::Update()").Original;
    Calls(toilet, "System.Void PickUpInteractable::DespawnServerRpc(System.Boolean)");
    Calls(toilet, "System.Void ClogToiletInteractable::IncreaseClogAmountServerRpc(Unity.Netcode.NetworkBehaviourReference)");
}

static void CheckVictory(MethodDefinition original)
{
    // 策反仅替换敌鼠存活和入笼判断。锁机沿用同一个方法的任务结算，闭门计时仍由原版推进。
    var goal = Calls(original, "System.Boolean GameManager::GoalIsCompleteNow(GameGoal)")[0];
    var score = Calls(original, "System.Void GameManager::UpdateScoreDataRatServerRpc(System.UInt64,ScoreDataField_Rat,System.Int32)")[0];
    var alive = Calls(original, "System.Boolean GameManager::AnyRatAlive()")[0];
    var cage = Calls(original, "System.Boolean RatController::IsInCage()")[0];
    var ends = Calls(original, "System.Void GameManager::EndGame(GameResult)", 4);
    Require(goal.Offset < score.Offset && score.Offset < alive.Offset && alive.Offset < ends[0].Offset &&
        alive.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S && ends[2].Offset < cage.Offset &&
        cage.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S && cage.Offset < ends[3].Offset,
        "Expected task scoring, survival checks, rating victory, then the cage check.");
    var timer = original.Body.Instructions.LastOrDefault(i => LoadsField(i, "System.Single GameManager::allRatsInCageTimer"));
    Require(original.Body.Instructions.Any(i => i.Offset > ends[2].Offset && i.Offset < cage.Offset &&
            i.Operand is FieldReference { FullName: "Unity.Netcode.NetworkVariable`1<System.Boolean> CageDoorInteractable::IsOpenVar" }) &&
        timer != null && timer.Offset > cage.Offset && timer.Offset < ends[3].Offset &&
        timer.Next?.OpCode.Code == Code.Ldc_R4 && timer.Next.Operand is 2f &&
        timer.Next.Next?.OpCode.Code is Code.Blt_Un or Code.Blt_Un_S &&
        timer.Next.Next.Operand is Instruction skip && skip.Offset > ends[3].Offset,
        "The closed cage must still require two seconds before ending the game.");
}

static void CheckMoleResult(List<Hook> patches)
{
    Hook Result(string signature, string kind, bool hasThis = true) =>
        RequireHook(patches, signature, kind, "MoleResult", hasThis);

    var victory = Result("System.Void GameManager::CheckWinConditions()", "HarmonyTranspiler");
    var stats = Result("System.Void GameScreen::UpdateRatStats()", "HarmonyPostfix");
    var report = Calls(stats.Original, "RatReport TrapRatInteractable::GetRatReport()")[0];
    Require(report.Next?.OpCode.Code == Code.Stfld &&
        report.Next.Operand is FieldReference { FullName: "RatReport GameScreen::LatestRatReport" },
        "Only adjust the chef's LatestRatReport after the original inspection.");

    var bonus = Result("System.String ScoreScreen::GetScore(ScoreData,System.Boolean)", "HarmonyPrefix");
    var name = Result("System.String GameManager::GetNameForScoreData(ScoreData)", "HarmonyPostfix");
    var screen = Result("System.Void ScoreScreen::EnterScreen()", "HarmonyPostfix");
    Calls(screen.Original, bonus.Original.FullName, 2);
    Calls(screen.Original, name.Original.FullName);
    Require(bonus.Handler.Parameters.Any(p => p.Name == "hasBonus" && p.ParameterType.IsByReference) &&
        name.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.IsByReference),
        "The mole's bonus and displayed name must be adjustable.");
    var won = Calls(bonus.Handler, "System.Boolean GameManager::IsRatWin(GameResult)", hasThis: false)[0];
    Require(won.Next?.OpCode.Code == Code.Ldc_I4_0 && won.Next.Next?.OpCode.Code == Code.Ceq &&
        won.Next.Next.Next?.OpCode.Code == Code.Stind_I1, "The mole's victory bonus must follow the chef.");

    var manager = victory.Original.DeclaringType;
    var end = manager.Methods.Single(m => m.Name == "EndGame");
    var state = Calls(end, "System.Void Unity.Netcode.NetworkVariable`1<GameState>::set_Value(!0)")[0];
    var result = Calls(end, "System.Void Unity.Netcode.NetworkVariable`1<GameResult>::set_Value(!0)")[0];
    Require(state.Offset < result.Offset, "Recheck when the mole identity is saved relative to GameEnd and the result.");

    // 原版在进入记分榜前先安排胜负动作并发奖。内鬼只拦错发的鼠胜奖励。
    var hat = Result("System.Void GameManager::UnlockHat(System.String)", "HarmonyPrefix");
    var achievement = Result("System.Void GameManager::UnlockSteamAchievement(System.String)", "HarmonyPrefix", hasThis: false);
    var callback = manager.Methods.Single(m => m.Name.StartsWith("<GoToScoreScreenClientRpc>b__", StringComparison.Ordinal) &&
        m.HasBody && m.Body.Instructions.Any(i => i.Operand is MethodReference call && call.FullName == hat.Original.FullName));
    var show = Calls(callback, "System.Void GameCanvas::SetScreen<ScoreScreen>()")[0];
    foreach (string pose in new[] { "SetWinAnimation", "SetLoseAnimation" })
    {
        string signature = $"System.Void FakePlayer::{pose}()";
        Require(Calls(callback, signature, 2).All(i => i.Offset < show.Offset), $"Expected {pose} before entering the scoreboard.");
        Calls(screen.Handler, signature);
    }
    foreach (var (gate, keys) in new[]
    {
        (hat, new[] { "chef", "bow" }),
        (achievement, new[] { "ACH_BEAT_RATS", "ACH_BEAT_ROBOT", "ACH_BEAT_CHEF" })
    })
    {
        var grants = Calls(callback, gate.Original.FullName, keys.Length, gate.Original.HasThis);
        var filtered = gate.Handler.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldstr).Select(i => (string)i.Operand);
        Require(gate.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
            grants.Select(i => i.Previous?.Operand as string).SequenceEqual(keys) &&
            filtered.ToHashSet().SetEquals(keys.Skip(1)),
            $"Check the original reward IDs and gate for {gate.Original.FullName}.");
        Calls(gate.Handler, "System.Boolean RatLab.Advanced.MoleResult::get_LostAsMole()", hasThis: false);
        foreach (var method in gate.Handler.DeclaringType.Methods.Where(m => m.HasBody))
            Calls(method, gate.Original.FullName, 0, gate.Original.HasThis);
    }
}

static void CheckMoleVision(ModuleDefinition game, ModuleDefinition plugin)
{
    var rig = game.GetType("GameCamera").Methods.Single(m => m.Name == "LateUpdate");
    var vision = plugin.GetType("RatLab.Advanced.MoleVision");
    var read = vision.Methods.Single(m => m.Name == "TryRead");
    var create = vision.Methods.Single(m => m.Name == "TryCreate");
    var seen = vision.Methods.Single(m => m.Name == "Seen");
    var clear = vision.Methods.Single(m => m.Name == "Clear");
    // 客机取本人镜头，房主按同一套原版视场和跟随距离校验，分别检查镜头路径和目标可见点。
    Calls(read, "UnityEngine.Vector3 UnityEngine.Transform::get_eulerAngles()");
    Calls(read, "System.Single UnityEngine.Camera::get_fieldOfView()");
    Calls(read, "System.Single UnityEngine.Camera::get_aspect()");
    Calls(create, "System.Boolean RatLab.Advanced.MoleView::Matches(System.UInt64,System.Boolean,System.Single,System.Single)");
    foreach (string field in new[]
    {
        "System.Single GameCamera::FirstPersonRatFov", "System.Single GameCamera::FirstPersonSprintingRatFov",
        "System.Single GameCamera::RatFov", "System.Single GameCamera::FollowDistance",
        "UnityEngine.Transform RatController::FirstPersonCameraPosition", "UnityEngine.Transform RatController::AllVisuals"
    })
        foreach (var method in new[] { rig, create })
            Require(method.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld &&
                i.Operand is FieldReference f && f.FullName == field), $"{method.FullName} must still read {field}.");
    Calls(create, clear.FullName, hasThis: false);
    Calls(seen, clear.FullName, hasThis: false);
    Calls(seen, "System.Boolean RatLab.Advanced.RatStatus::CanLocate(RatController)", hasThis: false);
    Calls(seen, "System.Boolean HideInObjectHelper::VisibleToCamera(UnityEngine.Vector3)");
    Calls(seen, "System.Boolean RatLab.Advanced.MoleView::OnScreen(System.Single,System.Single,System.Single," +
        "System.Single,System.Single,System.Single,System.Single)", hasThis: false);
    Calls(clear, "System.Int32 UnityEngine.Physics::RaycastNonAlloc(UnityEngine.Vector3,UnityEngine.Vector3," +
        "UnityEngine.RaycastHit[],System.Single,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);

    var shepherd = plugin.GetType("RatLab.Advanced.Shepherd");
    var request = shepherd.Methods.Single(m => m.Name == "SendReport");
    Calls(request, read.FullName, hasThis: false);
    var session = plugin.GetType("RatLab.Advanced.Session");
    var submit = session.Methods.Single(m => m.Name == "RequestReport");
    Calls(request, submit.FullName, hasThis: false);
    var host = plugin.GetType("RatLab.Advanced.Plugin").Methods.Single(m => m.Name == "RequestReport");
    foreach (var route in new[] { submit, session.Methods.Single(m => m.Name == "Receive") })
        Calls(route, host.FullName, hasThis: false);
    var report = shepherd.Methods.Single(m => m.Name == "Report");
    var source = Calls(host, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    Require(source.Offset < Calls(host, report.FullName, hasThis: false)[0].Offset,
        "Resolve the sender's current body before checking the sighting.");
    var validate = Calls(report, create.FullName, hasThis: false)[0];
    var spend = Calls(report, "System.Void RatLab.Advanced.ChefCooldown::Spend(System.Double)")[0];
    var filter = Calls(report, seen.FullName)[0];
    var send = Calls(report, "System.Void RatLab.Advanced.Session::Emit(RatLab.Advanced.Cast,System.Nullable`1<System.UInt64>)",
        hasThis: false)[0];
    Require(validate.Offset < spend.Offset && spend.Offset < filter.Offset && filter.Offset < send.Offset &&
        report.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Previous?.OpCode.Code == Code.Ldc_I4_8 &&
            i.Operand is FieldReference { FullName: "RatLab.Advanced.EffectKind RatLab.Advanced.Cast::Kind" }) &&
        send.Previous?.OpCode.Code == Code.Newobj && send.Previous.Previous?.OpCode.Code == Code.Ldsfld &&
        send.Previous.Previous.Operand is FieldReference { FullName: "System.UInt64 RatLab.Advanced.Shepherd::_chef" },
        "Validate the view, spend once before scanning, then send Echo only to the recruiting chef.");
}

static void CheckBowling(ModuleDefinition game, ModuleDefinition plugin)
{
    var shot = plugin.GetType("RatLab.Advanced.Bowling");
    Calls(shot.Methods.Single(m => m.Name == "Release"), "System.Void RatPickupInteractable::DropRatServerRpc(" +
        "Unity.Netcode.NetworkBehaviourReference,Unity.Netcode.NetworkBehaviourReference)");
    Calls(shot.Methods.Single(m => m.Name == "Finish"), "System.Void RatController::StunClientRpc(System.Single)", 2);
    var move = shot.Methods.Single(m => m.Name == "Move");
    Calls(plugin.GetType("RatLab.Advanced.Movement").Methods.Single(m => m.Name == "Before"), move.FullName, hasThis: false);
    Calls(move, "UnityEngine.CollisionFlags UnityEngine.CharacterController::Move(UnityEngine.Vector3)");
    // 原版放手先清零速度并收回物权，药瓶必须在放手之后再施加初速度。
    var pickup = game.GetType("PickUpInteractable");
    var drop = pickup.Methods.Single(m => m.Name == "Drop");
    var rpc = pickup.Methods.Single(m => m.Name == "DropServerRpc");
    Calls(drop, rpc.FullName);
    const string velocity = "System.Void UnityEngine.Rigidbody::set_linearVelocity(UnityEngine.Vector3)";
    var reset = Calls(rpc, velocity)[0];
    var owner = Calls(rpc, "System.Void Unity.Netcode.NetworkObject::RemoveOwnership()")[0];
    var poison = plugin.GetType("RatLab.Advanced.BowlingPoison");
    var launch = poison.Methods.Single(m => m.Name == "Throw");
    Require(reset.Previous?.Operand is MethodReference { FullName: "UnityEngine.Vector3 UnityEngine.Vector3::get_zero()" } &&
        reset.Offset < owner.Offset && Calls(launch, drop.FullName)[0].Offset < Calls(launch, velocity)[0].Offset,
        "Bowling must launch the original bottle after Drop clears its velocity and returns ownership.");
    var hit = poison.Methods.Single(m => m.Name == "Hit");
    var apply = game.GetType("RatController").Methods.Single(m => m.Name == "PoisonMeClientRpc");
    var spend = Calls(hit, "System.Void Unity.Netcode.NetworkVariable`1<System.Int32>::set_Value(!0)")[0];
    Require(spend.Offset < Calls(hit, apply.FullName)[0].Offset && spend.Previous?.OpCode.Code == Code.Sub &&
        spend.Previous.Previous?.OpCode.Code == Code.Ldc_I4_1, "A hit must consume one use before delivering poison.");
    var local = Calls(apply, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()")[0];
    Require(local.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S && local.Next.Next?.OpCode.Code == Code.Ret &&
        local.Next.Operand is Instruction body && body.Next?.OpCode.Code == Code.Ldc_I4_1 &&
        body.Next.Next?.Operand is FieldReference { FullName: "System.Boolean RatController::IsPoisoned" },
        "Only the target's owner should apply poison.");
}

static void CheckTranspiler(MethodDefinition original)
{
    Require(original.HasBody && !original.IsStatic,
        $"Unexpected method kind or missing IL: {original.FullName}");
    switch (original.FullName)
    {
        case "System.Void GameManager::CheckWinConditions()":
            CheckVictory(original);
            break;
        case "System.Void MusicPlayer::Update()":
            CheckMusic(original);
            break;
        case "System.Void RatAnimation::LateUpdate()":
            Calls(original, "System.Boolean RatController::IsStunnedOrDead()", 4);
            break;
        case "System.Void GameCamera::LateUpdate()":
            Calls(original, "PlayerController GameManager::GetControlledPlayerController()");
            Calls(original, "UnityEngine.Vector2 InputController::GetLook()");
            Calls(original, "System.Boolean GameCamera::BlocksCamera(UnityEngine.RaycastHit,RatController)");
            var blocks = original.DeclaringType.Methods.Single(m => m.Name == "BlocksCamera").Body.Instructions;
            Require(blocks.Count == 2 && blocks[0].OpCode.Code == Code.Ldc_I4_0 && blocks[1].OpCode.Code == Code.Ret,
                "Native camera collision changed. Recheck the spectator guard.");
            break;
        default:
            throw new InvalidDataException($"Unknown transpiler target or changed signature: {original.FullName}");
    }
}

static void CheckMusic(MethodDefinition original)
{
    // 原版同一帧两次读取厨师距离。保持音乐参数和跳吓的比较分开，幽灵分支只读常量。
    var reads = original.Body.Instructions.Where(i => LoadsField(i, "System.Single MusicPlayer::DistanceToChef")).ToArray();
    var music = reads.Where(i => i.Previous.Previous?.Operand as string == "ChefDistance" &&
        LoadsField(i.Previous.Previous.Previous, "FMODUnity.StudioEventEmitter MusicPlayer::RatMusic")).ToArray();
    Require(music.Length == 1 && music[0].Next?.OpCode.Code == Code.Ldc_I4_0 &&
        music[0].Next.Next?.Operand is MethodReference setParameter &&
        setParameter.FullName == "System.Void FMODUnity.StudioEventEmitter::SetParameter(System.String,System.Single,System.Boolean)",
        "MusicPlayer: expected one live rat ChefDistance update from DistanceToChef.");
    var scare = reads.Where(i => i.Next?.OpCode.Code == Code.Ldc_R4 && i.Next.Operand is 10f).ToArray();
    Require(scare.Length == 1 && scare[0].Next.Next?.OpCode.Code is Code.Bgt_Un or Code.Bgt_Un_S &&
        scare[0].Next.Next.Operand is Instruction after &&
        after.Previous?.Operand is MethodReference { FullName: "System.Void FMODUnity.StudioEventEmitter::Play()" } &&
        LoadsField(after.Previous.Previous, "FMODUnity.StudioEventEmitter MusicPlayer::JumpscareSound"),
        "MusicPlayer: the 10-unit rat jumpscare must have a separate DistanceToChef test.");
}

static Instruction[] Calls(MethodDefinition original, string signature, int count = 1, bool hasThis = true)
{
    var calls = original.Body.Instructions.Where(i => i.OpCode.Code is Code.Call or Code.Callvirt &&
        i.Operand is MethodReference m && m.HasThis == hasThis && m.FullName == signature).ToArray();
    Require(calls.Length == count, $"{original.FullName}: expected {count} call(s) to {signature}, found {calls.Length}.");
    return calls;
}

static bool LoadsField(Instruction? read, string signature) =>
    read?.OpCode.Code == Code.Ldfld && read.Previous?.OpCode.Code == Code.Ldarg_0 &&
    read.Operand is FieldReference field && field.FullName == signature;

static void CheckParameters(MethodDefinition patch, MethodDefinition original)
{
    foreach (var arg in patch.Parameters)
    {
        if (arg.Name == "__state")
            continue; // Harmony passes this directly from prefix to postfix.
        string supplied = arg.ParameterType is ByReferenceType byRef ? byRef.ElementType.FullName : arg.ParameterType.FullName;
        string? actual = arg.Name switch
        {
            "__instance" => original.DeclaringType.FullName,
            "__result" => original.ReturnType.FullName,
            "__runOriginal" => "System.Boolean",
            _ when arg.Name.StartsWith("___", StringComparison.Ordinal) =>
                original.DeclaringType.Fields.FirstOrDefault(f => f.Name == arg.Name[3..])?.FieldType.FullName,
            _ => original.Parameters.FirstOrDefault(p => p.Name == arg.Name)?.ParameterType.FullName
        };
        Require(actual == supplied, $"{original.FullName} parameter {arg.Name}: target {actual}, patch {supplied}");
    }
}

static void Require(bool ok, string message)
{
    if (!ok)
        throw new InvalidDataException(message);
}

sealed record Hook(MethodDefinition Original, MethodDefinition Handler);
