using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

const string ApiId = "ratlab.api";

// 本机检查只读元数据，不执行游戏代码。CI 只运行不依赖游戏的规则测试。
if (args.Length == 2 && args[0] == "--list-api")
    return PublicApi.List(args[1]);
if (args.Length == 2 && args[0] == "--rooms")
{
    using var rooms = ModuleDefinition.ReadModule(args[1]);
    CheckIdentity(rooms, "RatLab.Rooms", "ratlab.rooms");
    return 0;
}
if (args.Length >= 2 && args[0] == "--check-api" && !args.Contains("--rooms"))
{
    bool valid = true;
    foreach (string path in args.Skip(1))
        valid &= PublicApi.Check(path);
    return valid ? 0 : 1;
}
if (args.Length != 3 || args[0].StartsWith("--", StringComparison.Ordinal))
{
    Console.Error.WriteLine("Usage: RatLab.ContractCheck <Managed> <BepInEx core> <compiled plugins>");
    Console.Error.WriteLine("       RatLab.ContractCheck --check-api <dll> [...] | --list-api <dll>");
    Console.Error.WriteLine("       RatLab.ContractCheck --rooms <RatLab.Rooms.dll>");
    return 2;
}

using var resolver = new DefaultAssemblyResolver();
foreach (string path in args)
    resolver.AddSearchDirectory(path);
var options = new ReaderParameters { AssemblyResolver = resolver };
using var game = AssemblyDefinition.ReadAssembly(Path.Combine(args[0], "Assembly-CSharp.dll"), options);
using var netcode = AssemblyDefinition.ReadAssembly(Path.Combine(args[0], "Unity.Netcode.Runtime.dll"), options);
const string TrapHit = "System.Boolean Mousetrap::IsHittingAnything(RatController&)";
const string TrapUpdate = "System.Void Mousetrap::Update()";
const string PlainAlert = "System.Void GameManager::ShowAlertClientRpc(UnityEngine.Vector3)";
const string NamedAlert = "System.Void GameManager::ShowAlertWithIdClientRpc(UnityEngine.Vector3,Unity.Collections.FixedString64Bytes)";
const string AdvancedChannel = "ratlab.advanced." + RatLab.BuildInfo.Version;
const string ChefSpend = "System.Void RatLab.Advanced.ChefCooldown::Spend(System.Double)";
const string CanLocate = "System.Boolean RatLab.Advanced.RatStatus::CanLocate(RatController,System.Boolean)";
const string AlternateStation = "System.String RatLab.API.IRestaurantLayout::AlternateStation(GameGoal,Location,UnityEngine.Vector3&)";
const string AnnexMove = "System.Boolean RatLab.API.IRestaurantLayout::MoveAnnexOven(GameGoal," +
    "System.Action`3<UnityEngine.Transform,UnityEngine.Vector3,UnityEngine.Quaternion>)";
var expected = new Dictionary<string, (string Id, int Patches)>
{
    ["RatLab.API"] = (ApiId, 9),
    ["RatLab.Config"] = ("ratlab.config", 0),
    ["RatLab.QoL"] = ("ratlab.qol", 12),
    ["RatLab.Advanced"] = ("ratlab.advanced", 154)
};

foreach (var item in expected)
{
    string name = item.Key;
    using var plugin = AssemblyDefinition.ReadAssembly(Path.Combine(args[2], name + ".dll"), options);
    var module = plugin.MainModule;
    var entry = CheckIdentity(module, name, item.Value.Id);

    var patches = new List<Hook>();
    MethodDefinition? taunt = null;
    foreach (var type in module.Types)
    {
        foreach (var method in type.Methods.Where(m => m.CustomAttributes.Any(a =>
                     a.AttributeType.Name is "HarmonyPrefix" or "HarmonyPostfix" or "HarmonyTranspiler" or "HarmonyFinalizer")))
        {
            var arguments = type.CustomAttributes.Concat(method.CustomAttributes)
                .Where(a => a.AttributeType.Name == "HarmonyPatch")
                .SelectMany(a => a.ConstructorArguments).ToList();
            string target = arguments.Select(a => a.Value).OfType<TypeReference>().Single().FullName;
            string member = arguments.Select(a => a.Value).OfType<string>().Single();
            if (arguments.Any(a => a.Type.Name == "MethodType" && Convert.ToInt32(a.Value) == 1))
                member = "get_" + member;
            var originals = target == "Unity.Netcode.NetworkConnectionManager" ? netcode.MainModule : game.MainModule;
            var gameType = originals.GetType(target) ?? throw new InvalidDataException($"Missing {target}");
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
    if (patches.Count > 0)
        Calls(entry.Methods.Single(m => m.Name == "Awake"),
            "System.Void RatLab.API.PluginPatches::Install(BepInEx.BaseUnityPlugin,System.String,System.Action,System.Action,System.String)",
            hasThis: false);
    if (name == "RatLab.Config")
    {
        Calls(entry.Methods.Single(m => m.Name == "Awake"),
            "System.Void RatLab.API.PluginPatches::Register(BepInEx.BaseUnityPlugin,System.String,System.Action,System.Action)",
            hasThis: false);
        Calls(entry.Methods.Single(m => m.Name == "Register"), "System.Void RatLab.API.Panel::RegisterView(RatLab.API.IPanelView)",
            hasThis: false);
        Calls(entry.Methods.Single(m => m.Name == "OnDestroy"), "System.Void RatLab.API.Panel::UnregisterView(RatLab.API.IPanelView)",
            hasThis: false);
    }
    if (name == "RatLab.API")
    {
        if (!PublicApi.Check(module))
            return 1;
        CheckTaunt(taunt ?? throw new InvalidDataException("API must handle taunts before TauntClientRpc sends."));
        CheckLobbySync(module, patches);
        CheckLateJoin(module, patches);
        CheckFontPreparation(module);
        Require(module.GetType("RatLab.API.Panel").Fields.Any(f => f.Name == "Version" && f.Constant is RatLab.BuildInfo.Version),
            "The compiled Panel.Version must match the channel version.");
        static bool ReadOnly(TypeDefinition owner, string name, MetadataType type) =>
            owner.Properties.Any(p => p.Name == name && p.PropertyType.MetadataType == type &&
                p.GetMethod is { IsPublic: true, HasThis: true, HasParameters: false } && p.SetMethod == null);
        var rules = module.GetType("RatLab.API.IRestaurantRules");
        Require(rules is { IsNotPublic: true, IsInterface: true } && ReadOnly(rules, "AllowsLayoutChanges", MetadataType.Boolean),
            "Restaurant rules must remain internal and expose a read-only permission for layout changes.");
        var layout = module.GetType("RatLab.API.IRestaurantLayout")
            ?? throw new InvalidDataException("Missing internal restaurant layout interface.");
        Require(layout.IsNotPublic && layout.IsInterface && ReadOnly(layout, "Active", MetadataType.Boolean) &&
            ReadOnly(layout, "ReorderLayout", MetadataType.Int32),
            "The internal layout provider must expose the active flag and layout number.");
        Require(layout.Methods.Any(m => m is
        { IsPublic: true, HasThis: true, FullName: "System.String RatLab.API.IRestaurantLayout::RoomName(Location)" }),
            "The optional layout provider must accept a stock location and return a local room name.");
        Require(layout.Methods.Any(m => m.IsPublic && m.HasThis && m.FullName == AlternateStation &&
            m.Parameters[2].IsOut), "AlternateStation must return the local room name and write the station point via out.");
        Require(ReadOnly(layout, "AnnexOvenRoomName", MetadataType.String) &&
            new[] { "AnnexReady", "Restoring" }.All(eventName => layout.Events.Any(e => e.Name == eventName &&
                e.EventType.FullName == "System.Action" && e.AddMethod.IsPublic && e.RemoveMethod.IsPublic)) &&
            layout.Methods.Any(m => m.IsPublic && m.FullName == AnnexMove),
            "The annex must expose its local oven name, readiness event and reversible move callback.");
        CheckGrabClock(module);
    }
    if (name == "RatLab.QoL")
    {
        CheckRoomDoor(patches);
        RequireHook(patches, "System.Void IntroScreen::OnEnable()", "HarmonyPostfix", "IntroReminder");
        // Advanced 在同一方法的后缀里插入内鬼的表。QoL 排在它后面，量到的才是整列的高度。
        const string results = "System.Void ScoreScreen::EnterScreen()";
        RequireHook(patches, results, "HarmonyPrefix", "ResultsFit", handler: "Restore");
        var fit = RequireHook(patches, results, "HarmonyPostfix", "ResultsFit", handler: "Fit");
        Require(fit.Handler.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPriority" &&
            a.ConstructorArguments[0].Value is 0), "Measure the results column after every other table is in place.");
        var mist = RequireHook(patches, "System.Void GasLeakGoal::Awake()", "HarmonyPostfix", "GasMist", handler: "Tune");
        var visual = mist.Handler.Body.Instructions;
        Require(mist.Handler.ReturnType.MetadataType == MetadataType.Void &&
            mist.Handler.Parameters.Any(p => p.Name == "___furnaceDials") &&
            visual.Any(i => i.Operand is FieldReference { DeclaringType.Name: "GasLeakGoal", Name: "MainLeakSystem" }) &&
            visual.Any(i => i.Operand is FieldReference { DeclaringType.Name: "FurnaceDialInteractable", Name: "LeakParticleSystem" }) &&
            Calls(mist.Handler, "System.Void UnityEngine.ParticleSystem/MainModule::set_maxParticles(System.Int32)")[0]
                .Previous.Operand is (sbyte)25 &&
            Calls(mist.Handler, "System.Void UnityEngine.ParticleSystem/EmissionModule::set_rateOverTimeMultiplier(System.Single)")[0]
                .Previous.Operand is float dialRate && dialRate == 10f / 3f &&
            !visual.Any(i => i.OpCode.Code is Code.Stfld or Code.Stsfld ||
                i.Operand is MethodReference call && (call.DeclaringType.Namespace == "Unity.Netcode" ||
                    call.DeclaringType.Name is "GasLeakGoal" or "FurnaceDialInteractable")),
            "Limit gas mist at startup without changing native goal state, dials or network variables.");
        Require(!patches.Any(p => p.Original.Name == "GetChefStartClientIds") && !module.GetMemberReferences().Any(m =>
            m.DeclaringType.Name == "GameManager" && m.Name is "ChefClientIdVar" or "CHEF_RANDOM"),
            "QoL must leave the game's chef selection and manual assignment unchanged.");
    }
    if (name == "RatLab.Advanced")
    {
        CheckChefChoice(module);
        CheckMessages(module);
        CheckTuning(module);
        CheckActionMessages(module);
        CheckPresses(module);
        CheckCardActions(module);
        CheckPrivateBowls(module);
        CheckBowlRoom(module, patches);
        CheckExile(module);
        CheckDuel(game.MainModule, module, patches);
        CheckGunRecall(module);
        CheckDuelGun(patches);
        CheckCloakSound(module);
        CheckRatPickup(patches);
        CheckPuppetCover(game.MainModule, module, patches);
        CheckPropRequest(module, patches);
        CheckPropTransfer(module, patches);
        CheckBowlDecoys(module);
        CheckDecoyAnimation(module);
        CheckPuppetEscape(game.MainModule, module);
        CheckReserves(module);
        CheckMoveDrop(game.MainModule, module);
        CheckItemAlignment(patches);
        CheckPuppetLook(patches);
        CheckActionPrompt(patches);
        CheckPuppetView(patches);
        CheckCagePrompt(patches);
        CheckGoalLock(patches);
        CheckWispView(game.MainModule, module);
        CheckServiceGoals(game.MainModule, module, patches);
        CheckKitchen(game.MainModule, module, patches);
        CheckPaperDispenser(module);
        CheckHeist(game.MainModule, module, patches);
        CheckTaskFeatures(game.MainModule, module, patches);
        CheckTaskKick(module);
        CheckTimingTasks(module);
        CheckMoleResult(patches);
        CheckMoleVision(game.MainModule, module);
        CheckShepherdJump(module);
        CheckRoleEffects(module);
        CheckSkillBalance(module);
        CheckHunt(game.MainModule, module, patches);
        CheckHuntPressure(module);
        Require(!patches.Any(p => p.Handler.DeclaringType.Name == "Shepherd" && p.Original.DeclaringType.Name == "RatEatable"),
            "Keep meals independent of the mole's report cooldown.");
        CheckMoleEyes(module);
        CheckMoleTransfer(module);
        CheckPoisonGuard(patches);
        CheckPoisonAlarm(patches);
        CheckSentry(game.MainModule, module);
        CheckWardenHold(module, patches);
        CheckScoutSight(module, patches);
        CheckMovement(game.MainModule, patches);
        CheckCageHunger(game.MainModule, module, patches);
        CheckRevival(game.MainModule, module, patches);
        CheckTraps(patches, module);
        CheckTrapCare(module, patches);
        CheckTrapRoundState(module);
        CheckComputer(game.MainModule);
        CheckAlarm(game.MainModule, module);
    }

    int refs = 0;
    foreach (var member in module.GetMemberReferences())
    {
        string scope = member.DeclaringType.Scope.Name;
        if (scope is "mscorlib" or "netstandard" || scope.StartsWith("System", StringComparison.Ordinal))
            continue;
        // 多维数组的构造与读写由运行时提供，元素类型本身不声明这些方法。
        if (member.DeclaringType is ArrayType array)
            Require(array.Rank == 2 && array.ElementType.Resolve() != null && member is MethodReference { HasThis: true } &&
                member.FullName is "System.Void UnityEngine.Vector3[0...,0...]::.ctor(System.Int32,System.Int32)" or
                    "UnityEngine.Vector3 UnityEngine.Vector3[0...,0...]::Get(System.Int32,System.Int32)" or
                    "System.Void UnityEngine.Vector3[0...,0...]::Set(System.Int32,System.Int32,UnityEngine.Vector3)",
                $"Unrecognized array member: {member.FullName}");
        else
            Require(member.Resolve() != null, $"Unresolved member: {member.FullName}");
        refs++;
    }
    Console.WriteLine($"{name}: {patches.Count} patch registrations, {refs} external member references verified.");
}
return 0;

static TypeDefinition CheckIdentity(ModuleDefinition module, string name, string id)
{
    var entry = module.Types.Single(t => t.BaseType?.FullName == "BepInEx.BaseUnityPlugin");
    var metadata = entry.CustomAttributes.Single(a => a.AttributeType.FullName == "BepInEx.BepInPlugin").ConstructorArguments;
    Require(module.Assembly.Name.Name == name && (string)metadata[0].Value == id,
        $"Expected {name} with BepInPlugin GUID {id}, found {module.Assembly.Name.Name} with {metadata[0].Value}.");
    // 只有核心入口供外部引用，其余四个插件都只依赖同版核心。
    Require(entry.IsPublic == (name == "RatLab.API"),
        $"{entry.FullName} must be public only when other plugins may reference it.");
    var assemblyVersion = module.Assembly.Name.Version;
    string version = (string)metadata[2].Value;
    Require(version == assemblyVersion.ToString(assemblyVersion.Revision == 0 ? 3 : 4) &&
        assemblyVersion == typeof(Program).Assembly.GetName().Version, $"Plugin version mismatch on {name}.");
    var dependencies = entry.CustomAttributes.Where(a => a.AttributeType.FullName == "BepInEx.BepInDependency").ToArray();
    var siblings = module.AssemblyReferences.Where(a => a.Name.StartsWith("RatLab.", StringComparison.OrdinalIgnoreCase)).ToArray();
    if (name == "RatLab.API")
        Require(siblings.Length == 0 && dependencies.Length == 0, "API has a reverse dependency.");
    else
    {
        Require(siblings.Length == 1 && siblings[0].Name == "RatLab.API" && siblings[0].Version == assemblyVersion,
            $"{name} must reference only the matching RatLab.API assembly.");
        // BepInEx 的 (GUID, minimumVersion) 重载设为硬依赖。仅指定 GUID 或传入枚举都没有版本下限。
        Require(dependencies.Length == 1, $"{name} must declare one Base dependency.");
        var dependency = dependencies[0].ConstructorArguments;
        Require(dependency.Count == 2 && dependency[0].Value as string == ApiId &&
            dependency[1].Value as string == version, $"{name} must require Base {version} as a hard dependency.");
    }
    Console.WriteLine($"{name}: BepInPlugin GUID {id} verified.");
    return entry;
}

static void CheckFontPreparation(ModuleDefinition module)
{
    // 便携测试使用替身。交付件还须在取简中词条时接入真实 TMP 动态图集。
    var table = module.GetType("RatLab.API.TextTable");
    var lookup = table.Methods.Single(m => m.Name == "get_Item");
    var prepare = table.Methods.Single(m => m.Name == "PrepareFont");
    var warm = Calls(lookup, prepare.FullName)[0];
    var read = Calls(lookup, table.Methods.Single(m => m.Name == "Cell").FullName)[0];
    Require(lookup.Body.Instructions.Any(i => i.Offset < warm.Offset && i.Operand is "Chinese (Simplified)" &&
        i.Next?.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        i.Next.Next.Operand is Instruction skip && skip.Offset > warm.Offset && skip.Offset < read.Offset),
        "Only warm the simplified Chinese column before reading a translated cell.");
    const string font = "TMPro.TMP_FontAsset::";
    var mode = Calls(prepare, "TMPro.AtlasPopulationMode " + font + "get_atlasPopulationMode()")[0];
    var saved = Calls(prepare, "System.Boolean " + font + "get_isMultiAtlasTexturesEnabled()")[0];
    var writes = Calls(prepare, "System.Void " + font + "set_isMultiAtlasTexturesEnabled(System.Boolean)", 2);
    var add = Calls(prepare, "System.Boolean " + font + "TryAddCharacters(System.String,System.String&,System.Boolean)")[0];
    Require(prepare.Body.Instructions.Any(i => i.Offset < mode.Offset && i.OpCode.Code == Code.Ldfld &&
        i.Operand is FieldReference { FullName: "TMPro.TMP_FontAsset FontManager::ChineseSimplifiedFontAsset" }) &&
        mode.Offset < saved.Offset && saved.Offset < writes[0].Offset && writes[0].Previous?.OpCode.Code == Code.Ldc_I4_1 &&
        writes[0].Offset < add.Offset && prepare.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally &&
            h.TryStart.Offset <= writes[0].Offset && h.TryEnd.Offset > add.Offset &&
            h.HandlerStart.Offset <= writes[1].Offset && writes[1].Offset < h.HandlerEnd.Offset),
        "Save TMP multi-atlas mode before adding glyphs and restore it in a finally block.");
}

static void CheckGrabClock(ModuleDefinition module)
{
    var capture = module.GetType("RatLab.API.Capture");
    var remaining = capture.Methods.Single(m => m.Name == "Remaining");
    foreach (var method in new[] { remaining, capture.Methods.Single(m => m.Name == "BlockGrabs") })
    {
        Calls(method, "Unity.Netcode.NetworkTime Unity.Netcode.NetworkManager::get_ServerTime()");
        Calls(method, "System.Double Unity.Netcode.NetworkTime::get_Time()");
        Calls(method, "System.Single UnityEngine.Time::get_time()", 0, hasThis: false);
    }
    Calls(capture.Methods.Single(m => m.Name == "PickUp"), remaining.FullName, hasThis: false);
    Calls(capture.Methods.Single(m => m.Name == "BlockSecondsLeft"), remaining.FullName, hasThis: false);
    var drop = capture.Methods.Single(m => m.Name == "Drop");
    Calls(capture.Methods.Single(m => m.Name == "Cage"), drop.FullName, hasThis: false);
    Calls(drop, "RatController ChefController::get_HeldRat()");
    Require(drop.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "HeldByVar" }),
        "The shared capture guard must verify both holders before releasing a rat into the cage.");
}

static void CheckLobbySync(ModuleDefinition module, List<Hook> patches)
{
    var panel = module.GetType("RatLab.API.Panel");
    var sync = module.GetType("RatLab.API.LobbySync");
    Require(panel.Properties.Any(p => p.Name == "ReadOnly" && p.PropertyType.FullName == "System.Boolean" &&
        p.GetMethod is { IsPublic: true, IsStatic: true } && p.SetMethod is not { IsPublic: true }),
        "The Config renderer needs the public, read-only Panel.ReadOnly property.");
    var poll = sync.Methods.Single(m => m.Name == "Poll");
    var loading = RequireHook(patches, "System.Void GameManager::StartLoadLevelClientRpc()",
        "HarmonyPrefix", "LobbySync", handler: "Loading");
    Require(loading.Handler.ReturnType.MetadataType == MetadataType.Void &&
        loading.Handler.Parameters.Any(p => p.Name == "__instance") &&
        Calls(loading.Handler, poll.FullName, hasThis: false)[0].Previous.Previous.OpCode.Code == Code.Ldarg_0,
        "Poll the loading game's lobby before its native transition without suppressing the RPC.");
    Calls(loading.Original, "System.Void TransitionScreen::StartTransition(System.Action,System.Single,System.Boolean,System.Boolean)");
    var close = sync.Methods.Single(m => m.Name == "Close");
    var broadcast = sync.Methods.Single(m => m.Name == "Broadcast");
    var receive = sync.Methods.Single(m => m.Name == "Receive");
    var issue = sync.Methods.Single(m => m.Name == "ModuleIssue");
    Calls(panel.Methods.Single(m => m.Name == "AllClientsReportModule"),
        "System.Boolean RatLab.API.LobbySync::AllClientsReportModule(System.String,System.String)", hasThis: false);
    Calls(sync.Methods.Single(m => m.Name == "AllClientsReportModule"), issue.FullName, hasThis: false);
    Calls(panel.Methods.Single(m => m.Name == "MatchVersionIssue"), issue.FullName, hasThis: false);
    Calls(module.GetType("RatLab.API.Round").Methods.Single(m => m.Name == "Begin"),
        "System.Void RatLab.API.LobbySync::FinishLoading()", hasThis: false);
    Calls(panel.Methods.Single(m => m.Name == "LateUpdate"), poll.FullName, hasThis: false);
    Calls(panel.Methods.Single(m => m.Name == "OnDestroy"), close.FullName, hasThis: false);
    const string messages = "System.Void Unity.Netcode.CustomMessagingManager::";
    Calls(poll, messages + "RegisterNamedMessageHandler(System.String,Unity.Netcode.CustomMessagingManager/HandleNamedMessageDelegate)");
    Calls(close, messages + "UnregisterNamedMessageHandler(System.String)");
    Calls(poll, "System.Void Unity.Netcode.NetworkManager::add_OnClientDisconnectCallback(System.Action`1<System.UInt64>)");
    Calls(close, "System.Void Unity.Netcode.NetworkManager::remove_OnClientDisconnectCallback(System.Action`1<System.UInt64>)");
    // 满额清单和房规都超过 NGO 非分片消息的上限。房规仍须按收件人单发。
    const string send = messages + "SendNamedMessage(System.String,System.UInt64,Unity.Netcode.FastBufferWriter,Unity.Netcode.NetworkDelivery)";
    var report = sync.Methods.Single(m => m.Name == "SendReport");
    const string channel = "ratlab.lobby.4";
    Require(sync.Fields.Any(field => field.Name == "Channel" && field.Constant is channel) &&
        new[] { poll, close, report, broadcast }.All(m => m.Body.Instructions.Any(i => i.Operand is channel)),
        $"Register, unregister and send both lobby messages on {channel}.");
    Calls(poll, report.FullName, hasThis: false);
    Calls(sync.NestedTypes.Single(t => t.Name == "Registration").Methods.Single(m => m.Name == "StateChanged"),
        report.FullName, hasThis: false);
    Require(new[] { report, broadcast }.All(m => Calls(m, send)[0].Previous?.OpCode.Code == Code.Ldc_I4_4),
        "Send inventory reports and lobby snapshots as fragmented reliable messages.");
    Calls(receive, "System.Void Unity.Netcode.FastBufferReader::ReadBytesSafe(System.Byte[]&,System.Int32,System.Int32)");
    foreach (var writer in new[] { report, broadcast })
        Calls(writer, "System.Void Unity.Netcode.FastBufferWriter::WriteBytesSafe(System.Byte[],System.Int32,System.Int32)");
    CheckLobbyModules(sync, poll);
}

static void CheckLobbyModules(TypeDefinition sync, MethodDefinition poll)
{
    var marker = sync.Module.GetType("RatLab.API.LobbyModuleAttribute")
        ?? throw new InvalidDataException("Missing lobby opt-in attribute.");
    var usage = marker.CustomAttributes.Single(a => a.AttributeType.FullName == "System.AttributeUsageAttribute");
    Require(marker.IsPublic && marker.IsSealed && marker.BaseType.FullName == "System.Attribute" &&
        marker.Methods.Any(m => m.IsConstructor && m.IsPublic && !m.HasParameters) &&
        usage.ConstructorArguments.Single().Value is (int)AttributeTargets.Class &&
        usage.Properties.Any(p => p.Name == "Inherited" && p.Argument.Value is false),
        "LobbyModule must be a public, non-inherited attribute for plugin classes.");

    var manifest = sync.Methods.Single(m => m.Name == "Manifest");
    var version = sync.Methods.Single(m => m.FullName ==
        "System.String RatLab.API.LobbySync::ReportedVersion(System.String,BepInEx.PluginInfo)");
    Calls(poll, manifest.FullName, hasThis: false);
    // 产物核对可用的公共特性和真实版本读取。选择上报及换连接的行为由 LobbySyncTests 验证。
    Calls(manifest, version.FullName, hasThis: false);
    Calls(version, "BepInEx.BaseUnityPlugin BepInEx.PluginInfo::get_Instance()");
    Calls(version, "System.Boolean UnityEngine.Behaviour::get_isActiveAndEnabled()");
    Calls(version, "BepInEx.BepInPlugin BepInEx.PluginInfo::get_Metadata()");
    Calls(version, "System.String BepInEx.BepInPlugin::get_GUID()");
    Calls(version, "System.Version BepInEx.BepInPlugin::get_Version()");
    Require(version.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldtoken && i.Operand == marker),
        "Use the public LobbyModule attribute when selecting plugins for the lobby.");
}

static void CheckLateJoin(ModuleDefinition module, List<Hook> patches)
{
    const string approval = "System.Void Unity.Netcode.NetworkConnectionManager::HandleConnectionApproval(" +
        "System.UInt64,Unity.Netcode.NetworkManager/ConnectionApprovalResponse)";
    var check = RequireHook(patches, approval, "HarmonyPrefix", "LateJoin", handler: "CheckJoin");
    var restore = RequireHook(patches, approval, "HarmonyPostfix", "LateJoin", handler: "KeepHostApproval");
    var explain = RequireHook(patches, "System.Void GameCanvas::ShowDisconnectedModal()", "HarmonyPostfix", "LateJoin");
    var roster = module.GetType("RatLab.API.IOpeningRoster");
    Require(roster.IsPublic && roster.IsInterface && roster.Properties.Any(p =>
        p.Name == "Locked" && p.PropertyType.MetadataType == MetadataType.Boolean && p.SetMethod == null),
        "Opening roster providers must expose a read-only match lock.");
    var gate = Calls(check.Handler, "System.Boolean RatLab.API.IOpeningRoster::get_Locked()")[0];
    var saved = Calls(check.Handler, "System.Boolean Unity.Netcode.NetworkManager::get_IsApproved()")[0];
    Require(Calls(check.Handler, "System.Boolean UnityEngine.Behaviour::get_isActiveAndEnabled()")[0].Offset < gate.Offset &&
        gate.Offset < saved.Offset && check.Handler.Parameters.Any(p => p.Name == "__state" &&
            p.IsOut && p.ParameterType.FullName == "System.Boolean&") &&
        restore.Handler.Parameters.Any(p => p.Name == "__state" && p.ParameterType.FullName == "System.Boolean") &&
        check.Handler.Body.Instructions.Any(i => i.Offset > saved.Offset && i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { Name: "Approved" } && i.Previous.OpCode.Code == Code.Ldc_I4_0),
        "Only an active roster lock may reject a new approval after saving the host's state.");
    const string reason = "Rat Lab · Match in progress. Please join in the lobby.";
    Require(check.Handler.DeclaringType.Fields.Any(f => f.Name == "Reason" && f.Constant is reason),
        "Keep the late-join disconnect reason stable across releases.");
    Require(check.Handler.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { FullName: "System.String Unity.Netcode.NetworkManager/ConnectionApprovalResponse::Reason" } &&
        i.Previous.Operand is reason), "Send the fixed late-join reason in the approval response.");
    // 当前 NGO 会先把远端审批结果写给本机。只有这条原生写入仍存在时才需要恢复房主。
    var local = Calls(check.Original, "System.Void Unity.Netcode.NetworkClient::set_IsApproved(System.Boolean)")[0];
    Require(local.Previous.Operand is FieldReference { Name: "Approved" } &&
        local.Previous.Previous.Previous.Operand is FieldReference { Name: "LocalClient" } &&
        check.Original.DeclaringType.Module.GetType("Unity.Netcode.NetworkManager").Properties
            .Any(p => p.Name == "IsApproved" && p.SetMethod != null) &&
        restore.Handler.Body.Instructions.Any(i => i.Operand is "IsApproved"),
        "Recheck the local approval write and the host-only restoration path.");
    const string label = "System.Void ModalScreen::SetLabel(System.String)";
    Calls(explain.Original, label);
    var read = Calls(explain.Handler, "System.String Unity.Netcode.NetworkManager::get_DisconnectReason()")[0];
    var match = Calls(explain.Handler, "System.Boolean System.String::op_Equality(System.String,System.String)", hasThis: false)[0];
    var show = Calls(explain.Handler, label)[0];
    Require(read.Next.Operand is reason && read.Next.Next == match && match.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        match.Next.Operand is Instruction skip && skip.Offset > show.Offset && match.Offset < show.Offset &&
        show.Previous.Operand is MethodReference { FullName: "System.String RatLab.API.Panel::get_LateJoinNotice()" },
        "Localize the disconnected modal only when the exact late-join reason matches.");
}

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

static void CheckCloakSound(ModuleDefinition module)
{
    var sound = module.GetType("RatLab.Advanced.CloakSound")
        ?? throw new InvalidDataException("Missing cloak chime playback.");
    var apply = sound.Methods.Single(m => m.Name == "Apply");
    MethodDefinition Method(string type, string name) =>
        module.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Rule(MethodDefinition caller, string name) =>
        Calls(caller, Method("CloakRules", name).FullName, hasThis: false)[0];
    // 真身移动、材质与定位铃必须读取同一段服务器时间。铃声不能用本机计时器另起一拍。
    var draw = Method("LocalView", "Draw");
    var visual = Method("CloakVisual", "Apply");
    var movement = Method("ChefMovement", "Before");
    Calls(draw, apply.FullName, hasThis: false);
    Calls(draw, visual.FullName, hasThis: false);
    foreach (var (caller, rule) in new[] { (apply, "TakeBeat"), (visual, "Opacity") })
    {
        var phase = Rule(caller, rule);
        Require(caller.Body.Instructions.Any(i => i.Offset < phase.Offset && i.Operand is MethodReference
        { FullName: "Unity.Netcode.NetworkTime Unity.Netcode.NetworkManager::get_ServerTime()" } &&
            i.Next?.Next?.Next?.Operand is MethodReference { FullName: "System.Double Unity.Netcode.NetworkTime::get_Time()" }) &&
            caller.Body.Instructions.Any(i => i.Offset < phase.Offset && i.Operand is FieldReference
            { FullName: "System.Double RatLab.Advanced.Frame::CloakAt" } && i.Next?.OpCode.Code == Code.Sub),
            $"{caller.FullName}: derive elapsed cloak time from the server clock and frame start.");
        Calls(caller, Method("Phantom", "get_EnterSeconds").FullName, hasThis: false);
        Calls(caller, Method("Phantom", "get_ExitSeconds").FullName, hasThis: false);
    }
    Rule(Method("CloakRules", "TakeBeat"), "AtTime");
    Rule(Method("CloakRules", "Opacity"), "AtTime");
    var speed = Method("CloakRules", "SpeedPercent");
    var phantomSpeed = Method("Phantom", "SpeedPercent");
    Require(Calls(movement, phantomSpeed.FullName, hasThis: false)[0].Previous?.Operand is MethodReference
    { FullName: "System.Double Unity.Netcode.NetworkTime::get_Time()" } &&
        speed.Body.Instructions.Any(i => i.Operand is FieldReference { FullName: "System.Double RatLab.Advanced.Frame::CloakAt" } &&
            i.Next?.OpCode.Code == Code.Sub && i.Offset < Rule(speed, "AtTime").Offset),
        "Use the same server time and cloak start for the movement curve and post-exit burst.");
    Rule(phantomSpeed, "SpeedPercent");
    Rule(speed, "InBurst");
    Rule(Method("CloakRules", "Bursting"), "InBurst");
    Calls(Method("Cloak", "Write"), Method("CloakRules", "Bursting").FullName);
    Calls(Method("Cloak", "Tick"), Method("CloakRules", "Bursting").FullName);
    Calls(Method("Cloak", "Enter"), Method("CloakRules", "Enter").FullName);
    Calls(Method("Cloak", "Leave"), Method("CloakRules", "Leave").FullName);
    Calls(Method("Phantom", "OnUse"), Method("Cloak", "Enter").FullName, hasThis: false);
    Calls(Method("Phantom", "TryReveal"), Method("Cloak", "Leave").FullName, hasThis: false);
    var stop = Method("Phantom", "OnStop");
    var cooldown = Calls(stop, "System.Single RatLab.API.RoleLogic::get_Cooldown()", 2)[0];
    var wait = Calls(stop, "System.Void RatLab.API.RoleLogic::set_Wait(System.Single)", 2)[0];
    Require(Calls(stop, Method("Cloak", "Revealed").FullName, hasThis: false)[0].Offset < cooldown.Offset &&
        cooldown.Offset < wait.Offset,
        "Commit the configured cooldown from the end of the exit transition.");
    Require(apply.Body.Instructions.Count(i => i.OpCode.Code == Code.Ldfld &&
        i.Operand is FieldReference { FullName: "FMODUnity.EventReference BellInteractable::BellSound" }) == 1,
        "Cloaking must borrow the ordinary service bell sound.");
    var play = Calls(apply, "System.Void Extensions::Play(FMODUnity.EventReference,UnityEngine.Vector3)", hasThis: false)[0];
    var beat = Rule(apply, "TakeBeat");
    Require(beat.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
        beat.Next.Next?.OpCode.Code == Code.Ret && beat.Offset < play.Offset,
        "A duplicate or expired beat must return before bell playback.");
    Require(!sound.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i =>
        i.Operand is MemberReference member && (member.DeclaringType?.Name is "FootstepPlayer" or "GameCamera" ||
            member.DeclaringType?.Name == "BellInteractable" && member.Name != "BellSound" ||
            member.Name.EndsWith("Rpc", StringComparison.Ordinal) ||
            member.DeclaringType?.FullName == "UnityEngine.Transform" && member.Name.StartsWith("set_", StringComparison.Ordinal))),
        "Cloak chimes must not ring the task bell, send RPCs, simulate footsteps or move the camera.");
}

static Hook RequireHook(List<Hook> patches, string signature, string kind, string? owner = null, bool hasThis = true,
    string? handler = null)
{
    var matches = patches.Where(p => p.Original.FullName == signature &&
        (owner == null || p.Handler.DeclaringType.Name == owner) &&
        (handler == null || p.Handler.Name == handler) &&
        p.Handler.CustomAttributes.Any(a => a.AttributeType.Name == kind)).ToArray();
    Require(matches.Length == 1, $"{signature}: expected one {kind} from {owner ?? "Advanced"}, found {matches.Length}.");
    var hook = matches[0];
    Require(hook.Original.HasThis == hasThis && hook.Original.HasBody && hook.Handler.IsStatic,
        $"Expected a static patch on {(hasThis ? "an instance" : "a static")} method with IL: {signature}");
    return hook;
}

// 两对阀门回调和抓取统计都只旁观原版。Harmony 按补丁类在前后缀之间传递 __state。
static void CheckObservation(MethodDefinition before, MethodDefinition after)
{
    var state = before.Parameters.Single(p => p.Name == "__state");
    Require(before.DeclaringType == after.DeclaringType && before.ReturnType.MetadataType == MetadataType.Void &&
        after.ReturnType.MetadataType == MetadataType.Void && state.IsOut && state.ParameterType is ByReferenceType saved &&
        saved.ElementType.FullName == after.Parameters.Single(p => p.Name == "__state").ParameterType.FullName,
        $"Observe the original without replacing it and pass the same state from {before.FullName} to {after.FullName}.");
}

static void CheckRoomDoor(List<Hook> patches)
{
    const string dispatch = "System.Void BigRotatingDoorInteractable::__rpc_handler_1837078540" +
        "(Unity.Netcode.NetworkBehaviour,Unity.Netcode.FastBufferReader,Unity.Netcode.__RpcParams)";
    var hook = RequireHook(patches, dispatch, "HarmonyPrefix", "RoomDoor", hasThis: false, handler: "Receive");
    var door = hook.Original.DeclaringType;
    var toggle = door.Methods.Single(m => m.FullName ==
        "System.Void BigRotatingDoorInteractable::ToggleDoorServerRpc(UnityEngine.Vector3,System.Boolean)");
    var interact = door.Methods.Single(m => m.Name == "CompleteInstantInteraction");
    Calls(hook.Original, toggle.FullName);
    Calls(interact, toggle.FullName);
    // 原版把活鼠和幽灵都标作 openedByRat。接收端必须按消息发送者查当前身体。
    Require(toggle.CustomAttributes.Any(a => a.AttributeType.FullName == "Unity.Netcode.ServerRpcAttribute" &&
            a.Fields.Any(f => f.Name == "RequireOwnership" && f.Argument.Value is false)) &&
        new[] { "GhostController", "RatController" }.All(name => interact.Body.Instructions.Any(i =>
            i.OpCode.Code == Code.Isinst && i.Operand is TypeReference t && t.Name == name)),
        "Recheck the shared rat and ghost room-door request and its server dispatch.");
    var receive = hook.Handler;
    var players = Calls(receive, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", 2, hasThis: false);
    var sender = receive.Body.Instructions.Single(i => i.Operand is FieldReference
    { FullName: "System.UInt64 Unity.Netcode.ServerRpcReceiveParams::SenderClientId" });
    var ghost = players[0].Next;
    var gates = new[]
    {
        Calls(receive, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()")[0],
        Calls(receive, "System.Boolean RatLab.API.Round::get_Active()", hasThis: false)[0],
        Calls(receive, "System.Boolean BigRotatingDoorInteractable::get_IsFullyOpen()")[0]
    };
    Require(receive.ReturnType.MetadataType == MetadataType.Boolean && ReadsSaved(sender.Next, players[0].Previous) &&
        ghost.OpCode.Code == Code.Isinst && ghost.Operand is TypeReference { Name: "GhostController" } &&
        ghost.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
        ghost.Next.Next is { OpCode.Code: Code.Ldc_I4_1, Next.OpCode.Code: Code.Ret } &&
        gates.All(g => g.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && g.Next.Operand == ghost.Next.Next),
        "Only the host may veto a ghost's request to close a room door set to open fully.");

    // 离体通灵师仍有活鼠。查发送者的活鼠，不要求场上还留着遗体。
    var owners = Calls(receive, "System.UInt64 Unity.Netcode.NetworkBehaviour::get_OwnerClientId()", 2);
    var state = receive.Body.Instructions.Single(i =>
        i.Operand is FieldReference { DeclaringType.Name: "RatController", Name: "RatStateVar" });
    var dead = door.Module.GetType("RatController/RatState").Fields.Single(f => f.Name == "Dead").Constant;
    Require(ReadsSaved(sender.Next, owners[0].Next) && owners[0].Offset < state.Offset &&
        owners[0].Next.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S && LoadInt(state.Next.Next) == (int)dead &&
        state.Next.Next.Next.OpCode.Code is Code.Beq or Code.Beq_S && state.Next.Next.Next.Next.OpCode.Code == Code.Ldc_I4_1,
        "Keep native controls for a ghost whose owner still has a living rat.");

    var angle = Calls(receive, "System.Single UnityEngine.Quaternion::Angle(UnityEngine.Quaternion,UnityEngine.Quaternion)",
        hasThis: false)[0];
    var passage = receive.DeclaringType.Methods.Single(m => m.Name == "InDoorway");
    var check = Calls(receive, passage.FullName, hasThis: false)[0];
    Require(state.Offset < angle.Offset && angle.Next.Next.Next is { OpCode.Code: Code.Ldc_I4_0, Next.OpCode.Code: Code.Ret } &&
        receive.Body.Instructions.Any(i => i.Offset > angle.Offset && i.Offset < players[1].Offset &&
            i.Operand is FieldReference { DeclaringType.Name: "ChefController", Name: "IsBotVar" } &&
            i.Next.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S) &&
        players[1].Previous == owners[1] && players[1].Offset < check.Offset &&
        check.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && check.Next.Next.OpCode.Code == Code.Ldc_I4_0,
        "Keep the door open while it swings and while the controlled human chef is passing.");
}

static void CheckActionPrompt(List<Hook> patches)
{
    // 只有键名缓存有效的技能行才能复用。原版在语言和输入方案改变时清缓存。
    var hook = RequireHook(patches, "System.Void InteractElement::UpdateText()", "HarmonyPrefix", "NativeHud");
    const string cache = "System.String InteractElement::lastControlName";
    const string display = "System.String InputController::GetActionDisplayString(System.String)";
    var keys = Calls(hook.Handler, display, 2);
    var invalidations = hook.Handler.Body.Instructions.Where(i =>
        i.OpCode.Code == Code.Stind_Ref && i.Previous?.OpCode.Code == Code.Ldnull);
    Require(hook.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        hook.Handler.Parameters.Any(p => p.Name == "___lastControlName" && p.ParameterType.FullName == "System.String&") &&
        invalidations.Any(i => i.Offset > keys[1].Offset && i.Next.OpCode.Code == Code.Ldc_I4_1 && i.Next.Next.OpCode.Code == Code.Ret),
        "The prompt prefix must be able to invalidate the cached key and yield to stock text refresh.");
    Calls(hook.Handler, "System.Void TMPro.TMP_Text::set_text(System.String)", 0);
    // 内鬼的任务键只显示原版平面图。归队后必须重新读取动作说明。
    var mole = Calls(hook.Handler, "System.Boolean RatLab.Advanced.LocalView::get_IsMole()", hasThis: false)[0];
    var map = Calls(hook.Handler, "System.String S::Translate(System.String)", hasThis: false)[0];
    Require(mole.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && mole.Next.Operand is Instruction skip &&
        hook.Handler.Body.Instructions.Any(i => i.Offset < mole.Offset && i.Operand is "ShowTodo" &&
            i.Next.Operand is MethodReference { Name: "IsControl" } && i.Next.Next.Operand == skip) &&
        invalidations.Any(i => i.Offset > mole.Offset && i.Offset < keys[0].Offset) &&
        keys[0].Offset < map.Offset && map.Previous.Operand is "label_floorplan" &&
        map.Offset < skip.Offset && skip.Offset < keys[1].Offset,
        "Keep the current binding on the mole's map prompt and clear its cache before returning to stock tasks.");
    foreach (string name in new[] { "Instance_ControlSchemeChanged", "Instance_LanguageChanged" })
    {
        var changed = hook.Original.DeclaringType.Methods.Single(m => m.Name == name);
        Require(changed.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { FullName: cache } && i.Previous?.OpCode.Code == Code.Ldnull),
            $"Recheck the interaction key cache reset in {name}.");
    }
    var key = Calls(hook.Original, display)[0];
    var description = Calls(hook.Original, "System.String InputController::GetActionDescription(System.String)")[0];
    var term = Calls(hook.Original, "System.String S::Translate(System.String)", hasThis: false)[0];
    Require(hook.Original.Body.Instructions.Any(i => i.Offset < key.Offset && LoadsField(i, cache)) &&
        key.Offset < description.Offset && hook.Original.Body.Instructions.Any(i => i.Offset > description.Offset &&
            i.Offset < term.Offset && i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { FullName: cache }),
        "Recheck when stock action labels and translated override terms can replace a skill prompt.");
}

static void CheckRatPickup(List<Hook> patches)
{
    // 原版先让厨师放下手中的鼠，再检查视线、空手和容器。附加规则只能收窄抓取候选。
    var offer = RequireHook(patches, "System.Boolean RatPickupInteractable::CanBeInteractedBy(PlayerController)",
        "HarmonyPostfix", "Puppet");
    var carried = Calls(offer.Original, "RatController ChefController::get_HeldRat()", 2);
    var heldItem = Calls(offer.Original, "PickUpInteractable PlayerController::get_HeldObject()")[0];
    var container = Calls(offer.Original, "RatEnterable RatController::get_EnteredObject()")[0];
    Require(offer.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.FullName == "System.Boolean&") &&
        offer.Original.Body.Instructions.Any(i => i.Offset > carried[0].Offset && i.Offset < heldItem.Offset &&
            LoadsField(i, "Unity.Netcode.NetworkVariable`1<System.Boolean> RatPickupInteractable::CanDropVar")) &&
        offer.Original.Body.Instructions.Any(i => i.Offset < heldItem.Offset && i.Operand is FieldReference
        { FullName: "System.Boolean HideInObjectHelper::IsVisible" }) &&
        heldItem.Offset < carried[1].Offset && carried[1].Offset < container.Offset &&
        LoadsField(container.Previous, "RatController RatPickupInteractable::thisRat"),
        "Recheck native drop, visibility, empty hands and container checks before filtering shell pickup.");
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

    var before = RequireHook(patches, grab, "HarmonyPrefix", "RoundSummary").Handler;
    var after = RequireHook(patches, grab, "HarmonyPostfix", "RoundSummary").Handler;
    CheckObservation(before, after);
    Calls(before, "System.Boolean RatController::get_IsHeldByChef()");
    var count = after.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { Name: "_grabs" });
    Require(after.Parameters.Any(p => p.Name == "__runOriginal" && !p.ParameterType.IsByReference) &&
        Calls(after, "RatController ChefController::get_HeldRat()")[0].Offset < count.Offset &&
        after.Body.Instructions.Any(i => i.Offset < count.Offset && i.Operand is FieldReference { Name: "HeldByVar" }),
        "Only count a new grab after the stock RPC confirmed both holder references.");
    // 无人署名的任务也会扣星。完成数取自原版任务记录，获救鼠数才取自成绩单。
    var goals = after.DeclaringType.Methods.Single(m => m.Name == "Goals");
    Calls(goals, "System.Boolean GameManager::GoalCompleted(GameGoal)");
    var end = after.DeclaringType.Methods.Single(m => m.Name == "End");
    var rescues = Calls(end, "System.Int32 ScoreData::GetValue(ScoreDataField_Rat)")[0];
    var fields = puppet.Original.Module.GetType("ScoreDataField_Rat").Fields;
    var log = Calls(end, "System.Void BepInEx.Logging.ManualLogSource::LogInfo(System.Object)")[0];
    Require(LoadInt(rescues.Previous) == Convert.ToInt32(fields.Single(f => f.Name == "RatsFreed").Constant) &&
        Calls(end, goals.FullName, hasThis: false)[0].Offset < log.Offset &&
        Calls(end, "System.Boolean GameManager::IsRatWin(GameResult)", hasThis: false)[0].Offset < log.Offset,
        "Report native goal completions, rats freed and the game's winner.");

    // 同帧重抓时两次持有变化可能合并。鼠端依赖这只鼠自己的原版抓取通知。
    var pickup = RequireHook(patches, "System.Void RatPickupInteractable::PickupClientRpc()", "HarmonyPostfix", "LocalView");
    var send = Calls(puppet.Original, pickup.Original.FullName)[0];
    Require(pickup.Original.CustomAttributes.Any(a => a.AttributeType.FullName == "Unity.Netcode.ClientRpcAttribute") &&
        send.Offset > writes[1].Offset && send.Previous?.OpCode.Code == Code.Ldarg_0,
        "The native grab must notify clients on the same pickup after updating both holder references.");
}

static void CheckPuppetCover(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Puppet(string name) => plugin.GetType("RatLab.Advanced.Puppet").Methods.Single(m => m.Name == name);
    const string inside = "RatEnterable RatController::get_EnteredObject()";
    const string occupant = "RatController RatEnterable::get_EnteredBy()";
    var covered = Puppet("Covered");
    Calls(covered, inside);
    Calls(covered, Puppet("get_Active").FullName, hasThis: false);
    Calls(covered, Puppet("get_Shell").FullName, hasThis: false);
    // 原版抓取 RPC 不再调用候选条件。客户端隐藏提示、服务器阻止迟到的抓取必须用同一判断。
    foreach (string route in new[] { "HidePickup", "TryCatch" })
    {
        var gate = Calls(Puppet(route), covered.FullName, hasThis: false)[0];
        Require(gate.Previous?.Operand is MethodReference { FullName: "RatController RatPickupInteractable::get_Rat()" } &&
            gate.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
            (route == "HidePickup" ? gate.Next.Next?.Next?.OpCode.Code == Code.Ldc_I4_0 &&
                gate.Next.Next.Next.Next?.OpCode.Code == Code.Stind_I1 :
                gate.Next.Next?.OpCode.Code == Code.Ldc_I4_0 && gate.Next.Next.Next?.OpCode.Code == Code.Ret),
            $"Keep both disguised bodies out of the pickup path in {route}.");
    }
    var enter = RequireHook(patches, "System.Void RatEnterable::LetRatEnterServerRpc(Unity.Netcode.NetworkBehaviourReference)",
        "HarmonyPrefix", "DuelGuard");
    var allow = Puppet("CanEnter");
    Require(Calls(enter.Handler, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()")[0].Offset <
        Calls(enter.Handler, allow.FullName, hasThis: false)[0].Offset,
        "The host must check late bowl-entry requests for both bodies.");
    Calls(allow, Puppet("get_Shell").FullName, hasThis: false);
    Calls(allow, occupant);
    Calls(allow, inside);
    var bowl = game.GetType("RatEnterable");
    var eligible = bowl.Methods.Single(m => m.Name == "CanBeInteractedBy");
    // C# 在基类槽位发出 callvirt。实际持物和占用检查在 RatEnterable 的重写中。
    var test = Calls(allow, "System.Boolean Interactable::CanBeInteractedBy(PlayerController)")[0];
    Require(eligible.IsVirtual && !eligible.IsNewSlot && test.OpCode.Code == Code.Callvirt &&
        test.Previous?.OpCode.Code == Code.Ldarg_0 && test.Previous.Previous?.OpCode.Code == Code.Ldarg_1,
        "Dispatch the stock bowl eligibility check on the requested container and rat.");
    Calls(eligible, "PlayerController PickUpInteractable::get_HeldBy()");
    Calls(eligible, "PickUpInteractable PlayerController::get_HeldObject()");
    Calls(eligible, occupant, 2);
    var leave = bowl.Methods.Single(m => m.Name == "LetRatLeaveServerRpc");
    var detach = Puppet("Detach");
    Require(Calls(detach, occupant)[0].Offset < Calls(detach, leave.FullName)[0].Offset,
        "Only release the bowl still occupied by this actor.");
    foreach (var action in new[] { enter.Original, leave })
    {
        var set = Calls(action, "System.Void RatEnterable::set_EnteredBy(RatController)")[0];
        Require(action.Body.Instructions.Any(i => i.Offset < set.Offset && i.Operand is FieldReference
        { FullName: "Unity.Netcode.NetworkVariable`1<Unity.Netcode.NetworkBehaviourReference> RatController::EnteredObjectVar" }),
            $"Recheck native container ownership in {action.Name}.");
    }
    Calls(Puppet("Grabbed"), inside);
    Calls(Puppet("Available"), occupant);

    // 昏迷只限制傀儡师本人。已经有人扶起的队友不能再成为替身，配对后也不能开始新的救助。
    var control = Puppet("ControlMatches");
    var stun = Calls(control, "System.Boolean RatController::IsStunnedOrDead()")[0];
    Require(control.Body.Instructions.Any(i => i.Offset < stun.Offset && i.OpCode.Code == Code.Ldarg_1 &&
        i.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S && i.Next.Operand is Instruction skip && skip.Offset > stun.Offset),
        "Allow a stunned shell without allowing a stunned caster.");
    var shell = Puppet("CanWearShell");
    var revive = Calls(shell, "!!0 UnityEngine.Component::GetComponentInChildren<RatReviveInteractable>()")[0];
    Require(shell.Body.Instructions.Any(i => i.Offset > revive.Offset && i.Operand is FieldReference
    { FullName: "Unity.Netcode.NetworkVariable`1<System.Boolean> Interactable::IsTimingVar" }),
        "Check the target's live revive timer before borrowing its body.");
    var snare = plugin.GetType("RatLab.Advanced.TrapSnare");
    var observe = Calls(Puppet("TryStart"), snare.Methods.Single(m => m.Name == "ObserveStun").FullName, hasThis: false)[0];
    Require(observe.Offset < Calls(Puppet("TryStart"), Puppet("set_Shell").FullName, hasThis: false)[0].Offset,
        "Preserve an existing trap injury before pairing the shell.");
    var timer = RequireHook(patches, "System.Void Interactable::StartTimedInteractionServerRpc(Unity.Netcode.NetworkBehaviourReference)",
        "HarmonyPrefix", "CloakGuard").Handler;
    foreach (var gate in new[] { timer, snare.Methods.Single(m => m.Name == "OfferHelp") })
        Require(Calls(gate, "!!0 UnityEngine.Component::GetComponentInParent<RatController>()")[0].Offset <
            Calls(gate, Puppet("IsShell").FullName, hasThis: false)[0].Offset,
            "Block revives of an active shell both at the prompt and on the host.");
}

static void CheckPropRequest(ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // 傀儡师统一走 RolePress，不再单独劫持原版嘲讽。预览与起手共用候选校验。
    Require(!patches.Any(p => p.Original.FullName == "System.Void RatController::TauntServerRpc()" &&
        p.Handler.DeclaringType.Name == "Puppet"),
        "Puppet must not hook RatController.TauntServerRpc after moving onto Role API.");
    var select = Method("Puppet", "FindProp");
    Require(Call(select, "PropPickup", "Eligible").Offset < Call(select, "Puppet", "StillInReach").Offset &&
        select.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "PossibleInteractables" }),
        "Recheck the native pickup candidate before offering a prop disguise.");

    var use = Method("Puppeteer", "OnUse");
    var start = Method("Puppet", "TryStart");
    Require(Call(use, "Puppet", "TryStart").Offset <
        Calls(use, "System.Void RatLab.API.RoleLogic::Occupy(PlayerController)")[0].Offset,
        "Only occupy a teammate shell after Puppet.TryStart succeeds.");
    // 替身被抓后由 OnTick -> OnStop 收尾，只能调用 Uncover 保留 2 秒脱身加速；OnEnd 才清掉加速。
    var stop = Method("Puppeteer", "OnStop");
    Call(stop, "Puppet", "Uncover");
    Require(!stop.Body.Instructions.Any(i => i.Operand is MethodReference
    { DeclaringType.Name: "Puppet", Name: "Release" }),
        "Puppeteer.OnStop must call Puppet.Uncover instead of Puppet.Release so grab escape boost survives.");
    Call(Method("Puppeteer", "OnEnd"), "Puppet", "Release");

    var host = Method("Puppet", "ResolveProp");
    var trace = Call(host, "Puppet", "PickupInSight");
    var view = Method("DuelAim", "ValidView");
    var checkedView = Calls(host, view.FullName, hasThis: false)[0];
    Require(checkedView.Offset < trace.Offset &&
        trace.Offset < Call(host, "PropPickup", "Eligible").Offset,
        "Check sight and the exact item on the host before equipping a remote prop.");
    Calls(Method("DuelAim", "Ray"), view.FullName, hasThis: false);
    Calls(view, "System.Boolean UnityEngine.Physics::CheckSphere(UnityEngine.Vector3,System.Single," +
        "System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    Calls(view, "System.Boolean UnityEngine.Physics::Linecast(UnityEngine.Vector3,UnityEngine.Vector3," +
        "System.Int32,UnityEngine.QueryTriggerInteraction)", 2, hasThis: false);
    Call(Method("Puppet", "StillInReach"), "Puppet", "PickupInSight");
    Call(Method("Puppet", "PickupInSight"), "HitQuery", "Cast");
    var resolve = Call(start, "Puppet", "ResolveProp");
    var wear = Call(start, "Puppet", "WearProp");
    var pay = Calls(start, Method("Puppet", "Pay").FullName, 2, hasThis: false);
    Require(resolve.Offset < wear.Offset && wear.Offset < pay[0].Offset &&
        wear.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && wear.Next.Next.OpCode.Code == Code.Ldc_I4_0 &&
        wear.Next.Next.Next.OpCode.Code == Code.Ret, "Only charge fullness after a successful disguise.");
    // 披物仍优先取原版候选。没有物品时，本机只检查准星命中的一具鼠身，包括遗体。
    var preview = Method("Puppet", "PreviewObject");
    var aimed = Call(preview, "InteractionReach", "AimedBody");
    var candidate = Call(preview, "Puppet", "CanWearShell");
    var check = Method("Puppet", "CanWearShell");
    Require(Call(preview, "Puppet", "FindProp").Offset < aimed.Offset && aimed.Offset < candidate.Offset &&
        ReadsSaved(aimed.Next, candidate.Previous.Previous) && candidate.Previous.OpCode.Code == Code.Ldc_I4_1 &&
        Call(check, "InteractionReach", "Nearby").Offset < Call(check, "RatStatus", "ClearPath").Offset,
        "Prefer the native prop, then check only the aimed body for contact and a clear path.");

    // 房主用请求指定的原身体，从复核、放物、记录伤势到配对都不能另选。
    var root = Calls(start, "!!0 UnityEngine.Component::GetComponent<RatController>()")[0];
    var child = Calls(start, "!!0 UnityEngine.Component::GetComponentInChildren<RatController>()")[0];
    var verify = Call(start, "Puppet", "CanWearShell");
    var drop = Call(start, "RatStatus", "DropForMove");
    var stun = Call(start, "TrapSnare", "ObserveStun");
    var pair = Call(start, "Puppet", "set_Shell");
    Require(root.Previous.OpCode.Code == Code.Ldarg_1 && child.Previous.OpCode.Code == Code.Ldarg_1 &&
        verify.Previous.OpCode.Code == Code.Ldc_I4_0 && ReadsSaved(child.Next, verify.Previous.Previous) &&
        verify.Offset < drop.Offset && drop.Offset < stun.Offset && stun.Offset < pay[1].Offset && pay[1].Offset < pair.Offset &&
        new[] { drop, stun, pair }.All(step => ReadsSaved(child.Next, Argument(step, 0))) &&
        !new[] { start, check }.SelectMany(m => m.Body.Instructions).Any(i =>
            i.Operand is FieldReference { DeclaringType.Name: "GameManager", Name: "RatControllers" } or
                MethodReference { DeclaringType.Name: "InteractionReach", Name: "AimedBody" }),
        "Validate and pair the exact requested shell on the host without a second target search.");

    var write = Method("Puppet", "Write");
    Calls(Method("Jobs", "StateFor"), write.FullName, hasThis: false);
    var held = Call(write, "PropPickup", "Held");
    foreach (string field in new[] { "PuppetActor", "PuppetShell" })
        Require(write.Body.Instructions.Any(i => i.Offset > held.Offset && i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { DeclaringType.Name: "Frame" } f && f.Name == field),
            $"Write the confirmed wearer and actual item via Frame.{field}.");
    Call(Method("Puppet", "Receive"), "Puppet", "ReceiveProp");
}

static void CheckPropTransfer(ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    const string pickup = "System.Void PickUpInteractable::PickupServerRpc(Unity.Netcode.NetworkBehaviourReference,System.UInt64)";
    var take = Method("PropPickup", "PickUp");
    var wear = Method("Puppet", "WearProp");
    var transfer = Method("PropPickup", "TryTransfer");
    Require(Call(wear, "PropPickup", "TryEquip").Offset < Call(wear, "Puppet", "ShowProp").Offset &&
        Calls(take, pickup)[0].Offset < Call(take, "PropPickup", "Held").Offset &&
        Call(transfer, "PropPickup", "Release").Offset < Calls(transfer, take.FullName, hasThis: false)[0].Offset,
        "Equip the actual pickup, confirm ownership and release it before the chef takes it.");
    var held = Method("PropPickup", "Held");
    Calls(held, "PickUpInteractable PlayerController::get_HeldObject()");
    Calls(held, "PlayerController PickUpInteractable::get_HeldBy()");
    var release = Method("PropPickup", "Release");
    Require(Calls(release, "System.Void PickUpInteractable::Drop(PlayerController)")[0].Offset <
        Call(release, "PropPickup", "Finish").Offset, "Release the pickup before restoring its ownership policy.");
    foreach (string method in new[] { "TryEquip", "Finish" })
        Require(Method("PropPickup", method).Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { DeclaringType.Name: "NetworkObject", Name: "DontDestroyWithOwner" }),
            $"Protect the original item only for the duration of the disguise in PropPickup.{method}.");
    var remove = Method("Puppet", "RemoveProp");
    Call(Method("Puppet", "TryCatch"), "Puppet", "RemoveProp");
    Require(Call(remove, "PropLook", "Reset").Offset < Calls(remove, transfer.FullName, hasThis: false)[0].Offset &&
        Call(remove, "PropPickup", "Drop").Offset < Call(remove, "Puppet", "GrantEscape").Offset,
        "Restore item physics before the original handoff and resolve the escape only after removal.");
    var lift = RequireHook(patches, pickup, "HarmonyPostfix", "PropPickup").Handler;
    Require(Call(lift, "PropPickup", "Held").Offset < Call(lift, "Puppet", "BowlLifted").Offset,
        "Confirm that the chef picked up the exposed bowl before granting the escape.");

    // 物品态挡住原版输入和已发出的请求。解除和换手仍使用原版拾取及放下。
    Call(Method("PropInteraction", "Blocked"), "Puppet", "IsPropActor");
    Call(Method("Puppet", "ShowProp"), "PropInteraction", "Changed");
    Call(remove, "PropInteraction", "Changed");
    foreach (var (type, method) in new[] { ("CloakGuard", "PrepareInteractions"), ("CloakGuard", "Allowed"),
        ("PropInteraction", "Start"), ("PropInteraction", "Emote") })
        Call(Method(type, method), "PropInteraction", "Blocked");
    Call(RequireHook(patches, pickup, "HarmonyPrefix", "PropInteraction").Handler, "PropPickup", "AllowsPickup");
    var drop = RequireHook(patches, "System.Void PickUpInteractable::DropServerRpc(Unity.Netcode.NetworkBehaviourReference)",
        "HarmonyPrefix", "PropInteraction");
    Call(drop.Handler, "PropPickup", "AllowsDrop");
    foreach (string rpc in new[] { "Throwable::ThrowObjectServerRpc(UnityEngine.Vector3)",
        "ReloadGunInteractable::LoadGunServerRpc(Unity.Netcode.NetworkBehaviourReference)" })
        Require(RequireHook(patches, "System.Void " + rpc, "HarmonyPrefix", "PropInteraction").Handler.ReturnType.MetadataType ==
            MetadataType.Boolean, $"Block a late interaction with the worn object in {rpc}.");
    var hint = RequireHook(patches, "System.String RatPickupInteractable::GetText(PlayerController)", "HarmonyPostfix", "PropHint");
    Call(hint.Handler, "Puppet", "IsPropActor");
    foreach (string method in new[] { "HardSetPosition", "FixedUpdate" })
    {
        var guard = RequireHook(patches, $"System.Void PickUpInteractable::{method}()", "HarmonyPrefix", "PropLook");
        Call(guard.Handler, "PropLook", "AwaitingDrop");
    }
    var target = RequireHook(patches, "System.Void PickUpInteractable::UpdateTargetPosAndRot()", "HarmonyPrefix", "PropLook");
    Require(target.Handler.Parameters.Count(p => p.ParameterType.IsByReference && p.Name is "___targetPos" or "___targetRot") == 2,
        "The prop pose must replace both native hold targets.");
}

static void CheckBowlDecoys(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    var source = Method("RatStatus", "DecoySource");
    Call(Method("RatStatus", "Free"), "RatStatus", "Helpable");
    Call(Method("RatStatus", "Helpable"), "RatStatus", "OnFoot");
    Call(source, "RatStatus", "OnFoot");
    Call(Method("RatStatus", "CanDecoy"), "RatStatus", "DecoySource");
    Call(Method("TricksterView", "get_Faster"), "RatStatus", "CanDecoy");
    var activate = Method("Trickster", "OnUse");
    Require(Call(activate, "RatStatus", "CanDecoy").Offset < Call(activate, "FieldEffects", "TryDecoy").Offset,
        "Check the real rat or occupied bowl before committing the decoy activation.");
    Calls(source, "System.UInt64 Unity.Netcode.NetworkBehaviour::get_OwnerClientId()", 2);
    Calls(source, "RatController RatEnterable::get_EnteredBy()");
    Calls(source, "System.Boolean Interactable::CanBeInteractedBy(PlayerController)");
    var start = Method("FieldEffects", "TryDecoy");
    Require(plugin.GetType("RatLab.Advanced.EffectKind").Fields.Single(f => f.Name == "Bowl").Constant is 23 &&
        start.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference
        { DeclaringType.Name: "Cast", Name: "Actor" } && i.Previous.Operand is MethodReference { Name: "get_NetworkObjectId" }) &&
        start.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference
        { DeclaringType.Name: "Cast", Name: "Kind" } && i.Previous.Operand is (sbyte)23),
        "Use event 23 and the real bowl identity for a covered decoy.");
    Calls(Method("FieldEffects", "Play"), Method("FieldEffects", "FindActor").FullName, 2, hasThis: false);
    Calls(Method("FieldEffects", "FindActor"), "RatController RatEnterable::get_EnteredBy()");
    Call(Method("DecoyGroup/Source", "Read"), "RatStatus", "DecoySource");
    var route = Method("DecoyGroup/Route", ".ctor");
    Require(!route.Body.Instructions.Any(i => i.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "Start" }),
        "The cast time controls expiry and must not select a rat or bowl route.");
    var follow = Method("DecoyGroup", "Follow");
    var copy = Method("FieldEffects", "CopyBowls");
    var bowls = Calls(follow, copy.FullName, hasThis: false)[0];
    var mirror = Calls(follow, Method("DecoyFormation", "get_IsMirror").FullName, 2)[0];
    Require(mirror.Offset < bowls.Offset && follow.Body.Instructions.Any(i => i.Offset > mirror.Offset && i.Offset < bowls.Offset &&
        i.Operand is MethodReference { Name: "set_localScale" }), "Apply the mirror scale before fitting a bowl to each valid route.");
    var components = copy.Body.Instructions.Select(i => i.Operand).OfType<GenericInstanceMethod>()
        .Where(m => m.Name == "AddComponent").Select(m => m.GenericArguments.Single().Name).ToHashSet();
    Require(components.SetEquals(new[] { "MeshFilter", "MeshRenderer" }) &&
        !copy.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "Instantiate" or "Spawn" }),
        "Copy only bowl meshes onto the mirrored routes, without cloning pickup, entry or physics components.");
}

static void CheckDecoyAnimation(ModuleDefinition plugin)
{
    MethodDefinition Pose(string name) => plugin.GetType("RatLab.Advanced.StandIn").Methods.Single(m => m.Name == name);
    var group = plugin.GetType("RatLab.Advanced.DecoyGroup");
    var follow = group.Methods.Single(m => m.Name == "Follow");
    var mirrors = Pose("Mirrors");
    Require(Calls(follow, "System.Boolean RatController::IsStunnedOrDead()")[0].Offset <
        Calls(follow, mirrors.FullName, hasThis: false)[0].Offset,
        "Do not create walking copies of a stunned or dead rat.");
    var dress = Pose("Dress");
    Require(Calls(mirrors, dress.FullName, hasThis: false)[0].Previous?.OpCode.Code == Code.Ldarg_1 &&
        Calls(Pose("Mirror"), dress.FullName, hasThis: false)[0].Previous?.OpCode.Code == Code.Ldnull,
        "Only moving decoys should change animation culling. Leave duel and exile ghosts untouched.");
    var animate = Pose("AnimateCaster");
    var rising = Pose("BellyUp");
    Require(Calls(dress, animate.FullName)[0].Offset < Calls(dress, rising.FullName, hasThis: false)[0].Offset &&
        new[] { "Head", "LeftFootTransform", "RightFootTransform" }.All(name =>
            rising.Body.Instructions.Any(i => i.Operand is FieldReference field &&
                field.FullName == "UnityEngine.Transform RatAnimation::" + name)),
        "Use the native head and feet to withhold a stale fallen pose until the caster is upright.");
    Calls(Pose("Follow"), rising.FullName, hasThis: false);
    // 起身途中头已越过双脚中点、但仍低于高脚时，分身仍须等待。
    const string vectors = "(UnityEngine.Vector3,UnityEngine.Vector3)";
    var height = Calls(rising, "System.Single UnityEngine.Vector3::Dot" + vectors, 2, hasThis: false);
    var delta = Calls(rising, "UnityEngine.Vector3 UnityEngine.Vector3::op_Subtraction" + vectors, 2, hasThis: false);
    for (int i = 0; i < height.Length; i++)
    {
        string foot = i == 0 ? "LeftFootTransform" : "RightFootTransform";
        Require(delta[i].Previous?.Previous?.Operand is FieldReference bone && bone.Name == foot &&
            delta[i].Previous.Operand is MethodReference { FullName: "UnityEngine.Vector3 UnityEngine.Transform::get_position()" } &&
            delta[i].Offset < height[i].Offset && height[i].Next?.Operand is 0f,
            $"Compare the caster's head with {foot} independently before revealing a decoy.");
    }
    const string get = "UnityEngine.AnimatorCullingMode UnityEngine.Animator::get_cullingMode()";
    const string set = "System.Void UnityEngine.Animator::set_cullingMode(UnityEngine.AnimatorCullingMode)";
    var release = Pose("Release");
    Calls(group.Methods.Single(m => m.Name == "Release"), release.FullName);
    var enable = Calls(animate, set)[0];
    Require(Calls(animate, get)[0].Offset < enable.Offset && enable.Previous?.OpCode.Code == Code.Ldc_I4_0 &&
        Calls(release, get)[0].Offset < Calls(release, set)[0].Offset &&
        release.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "Remove" } &&
            i.Previous?.Previous?.Operand is FieldReference { Name: "Casters" }),
        "Enable AlwaysAnimate for the caster and release its shared registration before restoring the saved mode.");
}

static void CheckReserves(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Require(plugin.GetType("RatLab.Advanced.Scout").Methods.Single(m => m.Name == ".cctor").Body.Instructions
        .Count(i => i.Operand is 1.5f) == 2, "Scouting needs and spends at least one and a half seconds.");
    var mediumReserve = Method("Medium", ".cctor").Body.Instructions;
    Require(mediumReserve.Any(i => i.Operand is 4f) && mediumReserve.Any(i => i.Operand is 3f),
        "Projection needs four seconds in reserve and spends at least three seconds.");
    var wait = Method("Reservoir", "Wait");
    var active = Calls(wait, Method("Reservoir", "get_Active").FullName)[0];
    Require(active.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S && active.Next.Operand is Instruction ready &&
        ready.Operand is 0f && ready.Next?.OpCode.Code == Code.Ret &&
        LoadsField(active.Next.Next?.Next, "System.Single RatLab.Advanced.Reservoir::_stored") &&
        LoadsField(ready.Previous?.Previous, "System.Single RatLab.Advanced.Reservoir::_minStart") &&
        ready.Previous?.OpCode.Code is Code.Blt_Un or Code.Blt_Un_S,
        "Allow a full start reserve during the recharge delay, including exactly four seconds.");
    var canStart = Method("Reservoir", "CanStart");
    Calls(canStart, wait.FullName);
    // 两种职业共享帧字段，但回充前的等待与再次发动的等待必须分开。
    var write = Method("RoleRuntime", "Write");
    var retry = Calls(write, Method("RoleClock", "get_Wait").FullName)[0];
    var charge = Calls(write, Method("RoleClock", "get_Rest").FullName)[0];
    Require(write.Body.Instructions.Any(i => i.Offset > retry.Offset && i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { FullName: "System.Single RatLab.Advanced.Frame::Wait" }) &&
        write.Body.Instructions.Any(i => i.Offset > charge.Offset && i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { FullName: "System.Single RatLab.Advanced.Frame::Cooldown" }) &&
        write.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { FullName: "System.Double RatLab.Advanced.Frame::BoostUntil" }),
        "Wait reports time until reuse. Cooldown reports only the remaining delay before recharge.");
    var roles = Method("Session", "ValidRoles");
    // 无限的 Wait 表示技能一直生效到自己收招，只挡负数和 NaN。Cooldown 仍须有限。
    Require(roles.Body.Instructions.Any(i => i.Operand is FieldReference { DeclaringType.Name: "Frame", Name: "Wait" } &&
            i.Next?.Operand is 0f && i.Next.Next?.OpCode.Code is Code.Blt_Un or Code.Blt_Un_S) &&
        roles.Body.Instructions.Any(i => i.Operand is FieldReference { DeclaringType.Name: "Frame", Name: "Cooldown" } &&
            i.Next?.OpCode.Code == Code.Conv_R8 && i.Next.Next?.Operand is MethodReference { Name: "ValidTime" }),
        "Check the incoming Wait and Cooldown timers before using them for a reserve.");
    CheckReserveHud(plugin);
    var use = Method("Medium", "OnUse");
    var again = Method("Medium", "OnAgain");
    const string frame = "System.Int32 UnityEngine.Time::get_frameCount()";
    var leave = Calls(use, Method("Projection", "TryLeave").FullName, hasThis: false)[0];
    var back = Calls(again, Method("Projection", "TryReturn").FullName, hasThis: false)[0];
    var mark = Calls(again, frame, hasThis: false)[0];
    Require(Calls(use, frame, 2, hasThis: false).Length == 2 &&
        use.Body.Instructions.Any(i => i.Offset < leave.Offset && i.Operand is FieldReference { Name: "_returnedFrame" }) &&
        use.Body.Instructions.Any(i => i.Offset > leave.Offset && i.Operand is FieldReference { Name: "_recallAfter" }) &&
        again.Body.Instructions.Any(i => i.Offset < back.Offset && i.Operand is FieldReference { Name: "_recallAfter" }) &&
        back.Offset < mark.Offset &&
        again.Body.Instructions.Any(i => i.Offset > mark.Offset && i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { Name: "_returnedFrame" }),
        "Guard rapid double-press recall and same-frame re-projection around body switches.");
}

static void CheckReserveHud(ModuleDefinition plugin)
{
    var hud = plugin.GetType("RatLab.Advanced.NativeHud");
    var draw = hud.Methods.Single(m => m.Name == "Draw");
    var hint = hud.Methods.Single(m => m.Name == "Hint" && m.Parameters.Count == 5);
    var refill = hud.Methods.Single(m => m.Name == "Recharge");
    Calls(hud.Methods.Single(m => m.Name == "DrawRole"), refill.FullName, hasThis: false);
    // 常规及无主技能共用这次计算，扣减必须早于渲染。
    var render = Calls(draw, hint.FullName, 1, hasThis: false)[0];
    foreach (string field in new[] { "Wait", "Cooldown" })
        Require(draw.Body.Instructions.Any(i => i.Offset < render.Offset && i.OpCode.Code == Code.Ldfld &&
            i.Operand is FieldReference { DeclaringType.Name: "Frame" } f && f.Name == field &&
            i.Next?.OpCode.Code == Code.Ldarg_2 && i.Next.Next?.OpCode.Code == Code.Sub),
            $"Age the {field} timer independently between host updates.");
    Require(refill.Body.Instructions.Any(i => i.Operand is FieldReference { FullName: "System.Single RatLab.Advanced.Frame::Cooldown" } &&
        i.Next?.Operand is MethodReference { FullName: "System.Int32 UnityEngine.Mathf::CeilToInt(System.Single)" }),
        "Round up the remaining refill delay without postponing a ready skill.");
    var text = plugin.Resources.OfType<EmbeddedResource>().Single(r => r.Name == "RatLab.hud.tsv");
    using var reader = new StreamReader(text.GetResourceStream());
    var rows = reader.ReadToEnd().Split('\n');
    foreach (var (key, count) in new[] { ("meter.recharge", 1), ("meter.recharging", 0), ("meter.wait", 1) })
    {
        var cells = rows.Single(row => row.StartsWith(key + "\t", StringComparison.Ordinal)).TrimEnd('\r').Split('\t');
        Require(refill.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldstr && i.Operand as string == key) &&
            cells.Length >= 3 && cells.Skip(1).All(cell => !string.IsNullOrWhiteSpace(cell) &&
                Enumerable.Range(0, count).All(n => cell.Contains("{" + n + "}", StringComparison.Ordinal))),
            $"Keep both localized reserve hints and their countdown placeholders wired up for {key}.");
    }
}

static void CheckPuppetEscape(ModuleDefinition game, ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    MethodDefinition Puppet(string name) => Method("Puppet", name);
    // 原版抓取、放手都先写鼠再写厨师。同帧放手仍可用旧持有者确认本次转抓。
    const string reference = "Unity.Netcode.NetworkVariable`1<Unity.Netcode.NetworkBehaviourReference>";
    foreach (string name in new[] { "DropRatServerRpc", "DropRatAndTeleportServerRpc" })
    {
        var drop = game.GetType("RatPickupInteractable").Methods.Single(m => m.Name == name);
        var clear = Calls(drop, $"System.Void {reference}::set_Value(!0)", 2);
        Require(clear[0].Previous?.Previous?.Previous?.Previous?.Operand is FieldReference rat &&
            rat.FullName == reference + " RatController::HeldByVar" &&
            clear[1].Previous?.Previous?.Previous?.Previous?.Operand is FieldReference chef &&
            chef.FullName == reference + " ChefController::HeldRatVar",
            $"Recheck the shell and catcher release order in {name}.");
    }
    var grabbed = Puppet("Grabbed");
    foreach (var (route, action) in new[] { ("TryStart", "Combine"), ("Detach", "Remove") })
    {
        var hook = Puppet(route);
        var bind = Calls(hook, $"System.Delegate System.Delegate::{action}(System.Delegate,System.Delegate)", hasThis: false)[0];
        Require(hook.Body.Instructions.Any(i => i.Offset < bind.Offset && i.OpCode.Code == Code.Ldftn &&
            i.Operand is MethodReference m && m.FullName == grabbed.FullName) &&
            hook.Body.Instructions.Any(i => i.Offset < bind.Offset && i.Operand is FieldReference f &&
                f.FullName == reference + " RatController::HeldByVar"), $"Check the shell grab callback in Puppet.{route}.");
    }
    var until = Puppet("BoostUntil");
    var held = Puppet("HeldByCatcher");
    Calls(held, "RatController ChefController::get_HeldRat()");
    Calls(grabbed, held.FullName, hasThis: false);
    Calls(until, held.FullName, hasThis: false);
    Calls(until, Method("RatStatus", "CurrentBody").FullName, hasThis: false);
    var grant = Puppet("GrantEscape");
    var reward = Calls(grabbed, grant.FullName, hasThis: false)[0];
    Require(reward.Previous?.Operand is MethodReference actor && actor.FullName == Puppet("get_Actor").FullName,
        "A confirmed catch must give the escape boost to the puppeteer.");
    var clock = Calls(grant, "System.Double Unity.Netcode.NetworkTime::get_Time()")[0];
    var send = Calls(Method("Jobs", "StateFor"), until.FullName, hasThis: false)[0];
    Require(clock.Next?.Operand is 2d && clock.Next.Next?.OpCode.Code == Code.Add &&
        send.Next?.OpCode.Code == Code.Stfld && send.Next.Operand is FieldReference { Name: "BoostUntil" } &&
        Puppet("Release").Body.Instructions.Any(i => i.OpCode.Code == Code.Ldsflda &&
            i.Operand is FieldReference { Name: "_escape" } && i.Next?.OpCode.Code == Code.Initobj) &&
        !Puppet("Detach").Body.Instructions.Any(i => i.Operand is FieldReference { Name: "_escape" }),
        "Keep the two-second server deadline only when the shell was caught. Clear it on ordinary release.");

    // 静步和两个加速入口只共用推力计算。外层被抓不强制冲刺，也要保留叼物减速。
    var before = Method("Movement", "Before");
    var boost = Calls(before, Method("Flight", "Active").FullName, 2, hasThis: false)[0];
    var accelerate = Method("Movement", "Accelerate");
    // 职业搬进自己的类以后，这里的加速入口会越来越少，不数总数。
    var apply = before.Body.Instructions.Single(i => i.Operand is MethodReference m && m.FullName == accelerate.FullName &&
        i.Previous?.Operand is .35f);
    var physics = game.GetType("RatController").Methods.Single(m => m.Name == "FixedUpdate");
    var move = Calls(physics, "UnityEngine.CollisionFlags UnityEngine.CharacterController::Move(UnityEngine.Vector3)")[0];
    Require(boost.Previous?.Operand is 2f && boost.Offset < apply.Offset &&
        Calls(Method("NativeHud", "DrawEffects"), Method("Flight", "Active").FullName, hasThis: false)[0].Previous?.Operand is 2f,
        "Apply 35 percent extra thrust for the same two seconds that the HUD reports.");
    var thrust = Method("Movement", "Thrust");
    Require(Calls(before, thrust.FullName, 2, hasThis: false).Any(i => i.Offset > boost.Offset && i.Offset < apply.Offset),
        "Scale the escape boost from the native thrust.");
    foreach (string setting in new[] { "Acceleration", "AirAcceleration", "SprintAcceleration", "HoldingObjectAccelerationRatio" })
    {
        bool Read(Instruction i) => i.OpCode.Code == Code.Ldfld && i.Operand is FieldReference f &&
            f.FullName == "System.Single RatMovementSettings::" + setting;
        Require(physics.Body.Instructions.Any(i => i.Offset < move.Offset && Read(i)) &&
            thrust.Body.Instructions.Any(Read),
            $"Recheck the native {setting} used by the escape boost.");
    }
    Calls(accelerate, Method("Movement", "MoveDirection").FullName, hasThis: false);
    Calls(accelerate, "System.Single UnityEngine.Time::get_fixedDeltaTime()", hasThis: false);
}

static void CheckMoveDrop(ModuleDefinition game, ModuleDefinition plugin)
{
    const string release = "System.Boolean RatLab.Advanced.RatStatus::DropForMove(RatController,RatController)";
    foreach (var (type, method) in new[] { ("Swap", "Exchange"), ("Puppet", "TryStart") })
    {
        var move = plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == method);
        Calls(move, release, hasThis: false);
    }

    // 原版放手必须先清掉双方引用，再由房主接管物品。传送时仍有持物会触发原版握点对齐。
    var pickup = game.GetType("PickUpInteractable");
    var drop = pickup.Methods.Single(m => m.FullName == "System.Void PickUpInteractable::Drop(PlayerController)");
    var rpc = pickup.Methods.Single(m => m.FullName ==
        "System.Void PickUpInteractable::DropServerRpc(Unity.Netcode.NetworkBehaviourReference)");
    var request = Calls(drop, rpc.FullName)[0];
    Require(request.Previous?.OpCode.Code == Code.Newobj && request.Previous.Previous?.OpCode.Code == Code.Ldarg_1 &&
        rpc.CustomAttributes.Any(a => a.AttributeType.FullName == "Unity.Netcode.ServerRpcAttribute" &&
            a.Fields.Any(f => f.Name == "RequireOwnership" && f.Argument.Value is false)),
        "Drop must let the host release the supplied player's item through the native server RPC.");
    var held = Calls(rpc, "System.Void PickUpInteractable::set_HeldBy(PlayerController)")[0];
    var item = Calls(rpc, "System.Void PlayerController::set_HeldObject(PickUpInteractable)")[0];
    var wake = Calls(rpc, "System.Void UnityEngine.Rigidbody::set_isKinematic(System.Boolean)")[0];
    var velocity = Calls(rpc, "System.Void UnityEngine.Rigidbody::set_linearVelocity(UnityEngine.Vector3)")[0];
    var owner = Calls(rpc, "System.Void Unity.Netcode.NetworkObject::RemoveOwnership()")[0];
    Require(held.Previous?.OpCode.Code == Code.Ldnull && item.Previous?.OpCode.Code == Code.Ldnull &&
        wake.Previous?.OpCode.Code == Code.Ldc_I4_0 &&
        velocity.Previous?.Operand is MethodReference { FullName: "UnityEngine.Vector3 UnityEngine.Vector3::get_zero()" } &&
        held.Offset < item.Offset && item.Offset < wake.Offset && wake.Offset < velocity.Offset && velocity.Offset < owner.Offset,
        "Recheck both holder references, rigidbody release and velocity reset before ownership returns to the host.");

    // 换位可能中断进食。松口后只应取消该份食物的读条。
    var action = game.GetType("Interactable");
    var food = game.GetType("RatEatable");
    var stop = action.Methods.Single(m => m.FullName == "System.Void Interactable::StopInteract(PlayerController)");
    var cancel = action.Methods.Single(m => m.FullName == "System.Void Interactable::StopTimedInteractionServerRpc()");
    var releaseItem = plugin.GetType("RatLab.Advanced.RatStatus").Methods.Single(m => m.HasBody &&
        m.Body.Instructions.Any(i => i.Operand is MethodReference call && call.FullName == drop.FullName));
    Require(Calls(releaseItem, drop.FullName)[0].Offset < Calls(releaseItem, stop.FullName)[0].Offset,
        "Use the native item drop before cancelling the holder's meal.");
    Calls(stop, cancel.FullName);
    var end = Calls(cancel, "System.Void Unity.Netcode.NetworkVariable`1<System.Boolean>::set_Value(!0)")[0];
    Require(food.BaseType.FullName == action.FullName && !food.Methods.Any(m => m.Name == stop.Name) &&
        end.Previous?.OpCode.Code == Code.Ldc_I4_0 &&
        LoadsField(end.Previous.Previous, "Unity.Netcode.NetworkVariable`1<System.Boolean> Interactable::IsTimingVar"),
        "Stopping a dropped meal must cancel the native interaction timer.");
}

static void CheckItemAlignment(List<Hook> patches)
{
    var align = RequireHook(patches, "System.Void PickUpInteractable::HardSetPosition()", "HarmonyPrefix", "Swap");
    Require(align.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        align.Handler.Parameters.Any(p => p.Name == "__instance"),
        "The client must be able to skip alignment of an item it no longer holds.");
    Calls(align.Handler, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()");
    Calls(align.Handler, "System.Boolean RatLab.Advanced.LocalView::get_HasRoles()", hasThis: false);
    Calls(align.Handler, "PlayerController GameManager::GetControlledPlayerController()");
    Calls(align.Handler, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()", 2);
    Calls(align.Handler, "PickUpInteractable PlayerController::get_HeldObject()");
    Calls(align.Handler, "PlayerController PickUpInteractable::get_HeldBy()");

    // 拥有端收到落点后立即传送，脱手后还会在本机再次传送。两次都须保留启用控制器的步骤。
    var rat = align.Original.Module.GetType("RatController");
    const string teleport = "System.Void PlayerController::TeleportTo(UnityEngine.Vector3,UnityEngine.Quaternion)";
    var relocation = rat.Methods.Single(m => m.Name == "MoveToCageClientRpc");
    Calls(relocation, teleport);
    var arrival = RequireHook(patches, relocation.FullName, "HarmonyPostfix", "WarpFx", handler: "Arrival").Handler;
    Require(arrival.ReturnType.MetadataType == MetadataType.Void &&
        arrival.Parameters is [{ Name: "__instance" }, { Name: "pos" }] &&
        arrival.Parameters.All(p => !p.ParameterType.IsByReference),
        "Observe the native rat relocation without replacing or changing it.");
    Calls(arrival, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()");
    Calls(rat.Methods.Single(m => m.Name == "SetPositionToChef"), teleport);
    var move = rat.Methods.Single(m => m.Name == "TeleportTo");
    var enabled = Calls(move, "System.Void UnityEngine.Collider::set_enabled(System.Boolean)", 2);
    var position = Calls(move, align.Original.FullName)[0];
    Require(move.IsVirtual && !move.IsNewSlot && enabled[0].Previous?.OpCode.Code == Code.Ldc_I4_0 &&
        enabled[0].Offset < position.Offset && position.Offset < enabled[1].Offset &&
        position.Previous?.Operand is MethodReference { FullName: "PickUpInteractable PlayerController::get_HeldObject()" } &&
        enabled[1].Previous?.OpCode.Code == Code.Ldc_I4_1,
        "Recheck held-item alignment between disabling and restoring the rat controller during teleport.");
    Calls(align.Original, "System.Void UnityEngine.Transform::set_position(UnityEngine.Vector3)");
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
    var position = guard.Handler.DeclaringType.Methods.Single(m => m.Name == "GuardPosition");
    Calls(guard.Handler, position.FullName, 2, hasThis: false);
    Calls(position, "System.Boolean UnityEngine.Physics::CheckSphere(UnityEngine.Vector3,System.Single," +
        "System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    Calls(position, "System.Boolean UnityEngine.Physics::SphereCast(UnityEngine.Vector3,System.Single," +
        "UnityEngine.Vector3,UnityEngine.RaycastHit&,System.Single,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    var prop = RequireHook(patches, "System.Void RatController::Update()", "HarmonyTranspiler", "PuppetView");
    Calls(prop.Original, "System.Boolean RatController::get_IsEmoting()");
    var third = prop.Handler.DeclaringType.Methods.Single(m => m.Name == "UseThirdPerson");
    Calls(third, "System.Boolean RatController::get_IsEmoting()");
    Calls(third, "System.Boolean RatLab.Advanced.Puppet::IsPropActor(RatController)", hasThis: false);
    foreach (var signature in new[] { control, "System.Boolean RatController::InFirstPerson()" })
    {
        var hook = RequireHook(patches, signature, "HarmonyPostfix", signature == control ? "Movement" : "PuppetView");
        Require(hook.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.IsByReference),
            $"{signature}: the spectator postfix must be able to change the result.");
    }
    var emote = RequireHook(patches, "System.Void GameScreen::UpdateEmoteMenu(PlayerController)", "HarmonyPrefix", "PuppetView");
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

static void CheckCagePrompt(List<Hook> patches)
{
    var cage = RequireHook(patches, "System.Boolean TrapRatInteractable::CanBeInteractedBy(PlayerController)",
        "HarmonyPostfix", "CageMove");
    Calls(cage.Original, "RatController ChefController::get_HeldRat()");
    Require(cage.Handler.Parameters.Any(p => p.Name == "__result" && !p.ParameterType.IsByReference),
        "Looking at the cage must observe the original capture decision without changing it.");
    var prepare = RequireHook(patches, "System.Void PlayerController::PerformInteractions()", "HarmonyPrefix", "CloakGuard");
    Calls(prepare.Handler, "System.Void RatLab.Advanced.CageMove::OfferBody(ChefController)", hasThis: false);
    var hint = RequireHook(patches, "System.String GameScreen::GetTextForInteractionKey(InteractionKey,InteractionType)",
        "HarmonyPostfix", "CageHint");
    const string display = "System.String InputController::GetActionDisplayString(InteractionKey)";
    Calls(hint.Original, display, 2);
    Calls(hint.Handler, display);
    var start = RequireHook(patches, "System.Void Interactable::StartTimedInteractionServerRpc(Unity.Netcode.NetworkBehaviourReference)",
        "HarmonyPrefix", "CloakGuard");
    Calls(start.Handler, "System.Void RatLab.Advanced.CageHint::BeginHold(ChefController)", hasThis: false);
    var play = hint.Handler.Module.GetType("RatLab.Advanced.FieldEffects").Methods.Single(m => m.Name == "Play");
    Calls(play, hint.Handler.DeclaringType.Methods.Single(m => m.Name == "NoSite").FullName, hasThis: false);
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

    var start = RequireHook(patches, "System.Void Interactable::StartInteract(PlayerController)", "HarmonyPrefix", "GoalLock");
    Require(start.Handler.ReturnType.MetadataType == MetadataType.Boolean && start.Handler.Parameters.Any(p => p.Name == "po"),
        "The goal lock must gate interactions and identify who is dropping the item.");
    Calls(start.Original, "System.Void Interactable::CompleteInstantInteraction(PlayerController)");
    Calls(start.Original, "System.Void Interactable::StartTimedInteractionServerRpc(Unity.Netcode.NetworkBehaviourReference)", 2);
    Calls(start.Original, "System.Void Interactable::PerformTapServerRpc(Unity.Netcode.NetworkBehaviourReference)");
    var tick = Gate("System.Void Interactable::LateUpdate()");
    var timer = tick.Original;
    var complete = Calls(timer, "System.Void Interactable::CompleteStatusInteraction(PlayerController)")[0];
    Require(timer.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Offset < complete.Offset &&
        i.Operand is FieldReference { FullName: "System.Single Interactable::interactionTimer" }),
        "LateUpdate must still advance the interaction timer before completion.");
    // 幽影需在所有端观察原版读条，即使房主随后决定暂停本次任务计时。
    const string timing = "Unity.Netcode.NetworkVariable`1<System.Boolean> Interactable::IsTimingVar";
    const string actor = "PlayerController Interactable::get_InteractingPlayer()";
    var timers = tick.Handler.Module.GetType("RatLab.Advanced.InteractionTimer");
    var collect = timers.Methods.Single(m => m.Name == "Observe");
    var observe = Calls(tick.Handler, collect.FullName, hasThis: false)[0];
    var advance = Calls(tick.Handler, "System.Boolean RatLab.Advanced.GoalLock::CanAdvance(IGameGoalObject)", hasThis: false)[0];
    Require(tick.Handler.DeclaringType.Name == "InteractionTimer" && observe.Offset < advance.Offset &&
        tick.Handler.Body.Instructions.Any(i => i.Offset < observe.Offset && LoadsField(i, timing)) &&
        Calls(timer, actor)[0].Offset < complete.Offset,
        "Observe a running interaction before the host's goal gate and resolve its player before completion.");
    var wisp = tick.Handler.Module.GetType("RatLab.Advanced.Wisp");
    var reading = wisp.Methods.Single(m => m.Name == "Reading");
    Calls(collect, actor);
    var progress = wisp.Methods.Single(m => m.Name == "Progress");
    var opacity = wisp.Methods.Single(m => m.Name == "Opacity");
    Calls(reading, progress.FullName, hasThis: false);
    var active = timers.Methods.Single(m => m.Name == "get_Active");
    var prune = timers.Methods.Single(m => m.Name == "Prune");
    Calls(active, prune.FullName, hasThis: false);
    Calls(collect, prune.FullName, hasThis: false);
    var current = Calls(progress, actor)[0];
    Require(Calls(progress, active.FullName, hasThis: false)[0].Offset < current.Offset &&
        prune.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld && i.Operand is FieldReference { FullName: timing }) &&
        progress.Body.Instructions.Any(i => i.Offset > current.Offset && i.OpCode.Code == Code.Ldfld && i.Operand is FieldReference
        { FullName: "Unity.Netcode.NetworkVariable`1<System.Single> Interactable::FillAmountVar" }) &&
        progress.Body.Instructions.All(i => i.OpCode.Code != Code.Isinst),
        "Every held interaction must reveal the Wisp by its native progress, without special cases.");
    const string rules = "System.Single RatLab.Advanced.WispRules::";
    var order = new[]
    {
        progress.FullName, rules + "Strength(System.Single,System.Single,System.Nullable`1<System.Single>)",
        rules + "Standing(System.Single,System.Single)", rules + "Opacity(System.Single,System.Single)",
        rules + "Step(System.Single,System.Single,System.Single,System.Single)"
    }.Select(name => Calls(opacity, name, hasThis: false)[0].Offset).ToArray();
    Require(order.SequenceEqual(order.OrderBy(offset => offset)),
        "Combine speed and progress into one strength, turn it into opacity, then fade.");

    // 静步借用厨师的趴下键。原版先读完冲刺键和脚步的地面，再轮到这两处。
    var quiet = RequireHook(patches, "System.Void RatController::Update()", "HarmonyPostfix", "QuietStep");
    Calls(quiet.Handler, "System.Boolean InputController::GetProneTriggered()");
    Calls(quiet.Handler, reading.FullName, hasThis: false);
    var footstep = RequireHook(patches, "System.Void RatController::PlayFootstepSound(UnityEngine.Vector3,SurfaceDataStore)", "HarmonyPrefix", "QuietStep");
    Require(footstep.Handler.ReturnType.MetadataType == MetadataType.Boolean,
        "The quiet step must be able to skip the native footstep sound.");

    // 自动判定装置在各自的 Update 写入完成标记。马桶还会消耗掉进检测区的物品。
    foreach (var (type, field) in new[]
    {
        ("SinkOverflow", "IsOverflownVar"), ("BeerTapGoal", "IsCompletedVar"), ("GasLeakGoal", "IsCompletedVar"),
        ("Computer", "IsCompletedVar"), ("SafeInteractable", "WasCrackedVar"), ("PhoneInteractable", "IsCompletedVar")
    })
    {
        var gate = Gate($"System.Void {type}::Update()");
        var update = gate.Original;
        var set = Calls(update, "System.Void Unity.Netcode.NetworkVariable`1<System.Boolean>::set_Value(!0)")[0];
        Require(gate.Handler.DeclaringType.Name == "GoalLock" && set.Previous?.OpCode.Code == Code.Ldc_I4_1 &&
            LoadsField(set.Previous.Previous, $"Unity.Netcode.NetworkVariable`1<System.Boolean> {type}::{field}"),
            $"{type}.Update must still set {field} to true under GoalLock.");
        if (type == "BeerTapGoal")
        {
            Calls(gate.Handler, "System.Boolean RatLab.Advanced.GoalLock::CanAdvance(IGameGoalObject)", hasThis: false);
            Require(update.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
                i.Operand is FieldReference { FullName: "System.Single BeerTapGoal::TimeOpenAmount" }),
                "Recheck where native beer progress is advanced.");
        }
    }
    var toilet = Gate("System.Void ClogToiletInteractable::Update()").Original;
    Calls(toilet, "System.Void PickUpInteractable::DespawnServerRpc(System.Boolean)");
    Calls(toilet, "System.Void ClogToiletInteractable::IncreaseClogAmountServerRpc(Unity.Netcode.NetworkBehaviourReference)");

    // 双厕自行确认纸团退场，交由原版统一扣星。不要改写单厕任务的计数。
    var pair = start.Handler.Module.GetType("RatLab.Advanced.ToiletPair");
    const string overlap = "System.Int32 PhysicsExtensions::OverlapBoxNonAlloc(UnityEngine.BoxCollider,UnityEngine.Collider[]," +
        "System.Int32,UnityEngine.QueryTriggerInteraction)";
    Calls(toilet, overlap, hasThis: false);
    Calls(pair.Methods.Single(m => m.Name == "CheckDrops"), overlap, hasThis: false);
    var deliveries = pair.NestedTypes.Append(pair).SelectMany(t => t.Methods).Where(m => m.HasBody)
        .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MemberReference>().ToArray();
    Require(deliveries.Count(m => m.FullName == "System.Void PickUpInteractable::DespawnServerRpc(System.Boolean)") == 1 &&
        !deliveries.Any(m => m.Name is "IncreaseClogAmountServerRpc" or "RestaurantRatingVar"),
        "Double-toilet delivery must consume each paper once and leave star settlement to the game.");
}

static void CheckWispView(ModuleDefinition game, ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    const string actor = "System.UInt64 RatLab.Advanced.Frame::WispActorPlusOne";
    var state = Method("Jobs", "StateFor");
    var single = Method("Jobs", "State");
    Require(single.Parameters.Count == 1 && single.Parameters[0].ParameterType.Name == "PlayerController",
        "Keep Jobs.State(player) callable by the single-recipient and practice paths.");
    // 单发和广播共用组帧逻辑。实际查找次数由 Smoke 的 CheckWispLookups 核对。
    Calls(single, state.FullName, hasThis: false);
    Calls(Method("Plugin", "Broadcast"), state.FullName, hasThis: false);
    var select = Calls(state, Method("Jobs", "WispActor").FullName, hasThis: false)[0];
    var store = state.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { FullName: actor });
    Require(select.Offset < store.Offset &&
        !state.Body.Instructions.Any(i => i.Offset < store.Offset && i.OpCode.Code == Code.Isinst &&
            i.Operand is TypeReference { Name: "ChefController" }),
        "Send the same Wisp body to all roles before testing whether the recipient is a chef.");
    foreach (string gate in new[] { "ValidRoles", "ValidOff" })
        Require(Method("Session", gate).Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld &&
            i.Operand is FieldReference { FullName: actor }), $"Reject stray Wisp IDs in Session.{gate}.");
    var apply = Method("WispVisual", "Apply");
    var target = Method("Wisp", "Target");
    var show = Method("WispVisual", "Show");
    Calls(Method("LocalView", "Draw"), apply.FullName, hasThis: false);
    Require(Calls(apply, target.FullName, hasThis: false)[0].Offset < Calls(apply, show.FullName, hasThis: false)[0].Offset &&
        new[] { apply, target }.All(m => m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "RatLab.Advanced.Frame&" &&
            !m.Body.Instructions.Any(i => i.Operand is FieldReference { FullName: "RatLab.Advanced.Job RatLab.Advanced.Frame::Job" })),
        "Resolve the Wisp from the role frame independently of the viewer's job.");
    var firstPerson = game.GetType("RatController").Methods.Single(m => m.Name == "InFirstPerson");
    Calls(target, firstPerson.FullName);
    Calls(firstPerson, "PlayerController GameManager::GetControlledPlayerController()");
    Calls(firstPerson, "System.Boolean GameCamera::get_InFreeModeOrEndOfGame()");
    foreach (var view in new[] { show, Method("WispView", "get_Seen") })
        Calls(view, Method("Wisp", "Opacity").FullName, hasThis: false);
}

static void CheckServiceGoals(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches)
{
    // 原版每帧先重建普通名单。相机定下最终视角后再决定是否启用任务专用描边。
    RequireHook(patches, "System.Void SmellovisionUpdater::Update()", "HarmonyPostfix", "TaskOutline");
    RequireHook(patches, "System.Void GameCamera::LateUpdate()", "HarmonyPostfix", "TaskOutline");
    var cards = plugin.GetType("RatLab.Advanced.ServiceTask");
    var start = plugin.GetType("RatLab.Advanced.Plugin").Methods.Single(m => m.Name == "StartMatch");
    const string issue = "System.String RatLab.API.Panel::MatchVersionIssue(System.String,System.String)";
    var checkVersions = Calls(start, issue, hasThis: false)[0];
    Calls(start.DeclaringType.Methods.Single(m => m.Name.EndsWith("get_AllowsLayoutChanges", StringComparison.Ordinal)),
        issue, hasThis: false);
    // PrepareTasks 和厨师候选筛选共用闭包。按实际调用找到唯一抽签入口，再核对两处调用。
    const string draw = "System.Void RatLab.Advanced.ServiceTask::Draw(GameManager,RatLab.Advanced.GoalPool)";
    var localMethods = start.DeclaringType.Methods.Concat(start.DeclaringType.NestedTypes.SelectMany(t => t.Methods));
    var prepare = localMethods.Single(m => m.HasBody && m.Body.Instructions.Any(i =>
        i.Operand is MethodReference called && called.FullName == draw));
    var begin = Calls(start, "System.Boolean RatLab.Advanced.Session::BeginMatch(System.Boolean,System.Boolean,RatLab.Advanced.TaskFeatures)",
        hasThis: false)[0];
    Require(checkVersions.Offset < begin.Offset &&
        start.Body.Instructions.Any(i => i.Offset > begin.Offset && i.Operand is "match.incompatible") &&
        begin.Offset < Calls(start, "System.Void RatLab.API.Panel::Notify(System.String)", hasThis: false)[0].Offset,
        "Notify the host if the opening version check prevented a match.");
    var phone = Calls(start, "System.Boolean RatLab.Advanced.HostOptions::get_RandomPhone()")[0];
    Require(checkVersions.Offset < phone.Offset && phone.Offset < begin.Offset &&
        phone.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S && phone.Next.Operand is Instruction enabledPhone &&
        enabledPhone.OpCode.Code == Code.Ldc_I4_8 && phone.Next.Next?.OpCode.Code == Code.Ldc_I4_0 &&
        enabledPhone.Next?.Operand is VariableDefinition flags && begin.Previous?.Operand == flags &&
        start.Body.Instructions.Any(i => i.Offset > checkVersions.Offset && i.Offset < phone.Offset &&
            i.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Operand == phone.Next.Next),
        "Only confirmed task matches may set the phone bit.");
    foreach (var (option, bit) in new[] { ("CageCheck", 16), ("FastPoison", 32), ("PoisonTraps", 64), ("TaskKick", 128) })
    {
        var setting = Calls(start, $"System.Boolean RatLab.Advanced.HostOptions::get_{option}()")[0];
        var enable = start.Body.Instructions.Single(i => i.Offset > setting.Offset && i.Offset < begin.Offset &&
            LoadInt(i) == bit && i.Next.OpCode.Code == Code.Or);
        Require(checkVersions.Offset < setting.Offset && setting.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
            setting.Next.Operand is Instruction off && off.Offset > enable.Offset &&
            start.Body.Instructions.Any(i => i.Offset < setting.Offset && i.Offset > phone.Offset &&
                i.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Operand is Instruction skip && skip.Offset > enable.Offset),
            $"Check the match mode and host switch before enabling {option}.");
    }
    var routes = Calls(start, prepare.FullName, 2, hasThis: prepare.HasThis);
    Require(checkVersions.Offset < begin.Offset && routes.All(i => begin.Offset < i.Offset),
        "Both round types must check every participant's Advanced version before preparing tasks.");
    // 抽纸架能否使用看房主允许的任务池，不等本局揭晓。
    var paper = Calls(start, "RatLab.Advanced.GoalPool RatLab.Advanced.HostOptions::get_AllowedGoals()")[0];
    Require(checkVersions.Offset < paper.Offset && paper.Offset < begin.Offset &&
        LoadInt(paper.Next) == 256 && paper.Next.Next.OpCode.Code == Code.And &&
        paper.Next.Next.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && paper.Next.Next.Next.Operand is Instruction paperOff &&
        start.Body.Instructions.Any(i => i.Offset > paper.Offset && i.Offset < paperOff.Offset && LoadInt(i) == 256 &&
            i.Next?.OpCode.Code == Code.Or), "Only enable the dispenser when paper is in the host's allowed pool.");
    var customDraw = Calls(prepare, draw, hasThis: false)[0];
    var enabled = Calls(prepare, "System.Boolean RatLab.Advanced.HostOptions::get_ExpandedGoals()")[0];
    Require(enabled.Offset < customDraw.Offset && prepare.Body.Instructions.Any(i =>
        i.Offset < enabled.Offset && i.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        i.Operand is Instruction skip && skip.Offset > customDraw.Offset),
        "The shared draw must skip unconfirmed participants before checking the expanded pool.");
    var valid = plugin.GetType("RatLab.Advanced.Session").Methods.Single(m => m.Name == "ValidMatch");
    foreach (var path in new[] { valid, cards.Methods.Single(m => m.Name == "Receive") })
        Calls(path, "System.Boolean RatLab.Advanced.TaskProgress::ValidMatch(System.Int32)", hasThis: false);
    var receive = plugin.GetType("RatLab.Advanced.LocalView").Methods.Single(m => m.Name == "Receive");
    Calls(receive, "System.Void RatLab.Advanced.ServiceTask::Receive(System.Int32)", hasThis: false);
    Require(cards.Interfaces.Any(i => i.InterfaceType.FullName == "IGameGoalObject"),
        "The expanded goals must implement the game's native completion and player credit contract.");
    var codes = game.GetType("GameGoal").Fields.Where(f => f.HasConstant).Select(f => Convert.ToInt32(f.Constant)).ToArray();
    foreach (var (name, id) in new[] { ("Ovens", 1001), ("Toilets", 1002),
        ("Heist", 1007), ("Relight", 1008), ("Paper", 1009),
        ("Flour", 1010), ("Napkins", 1011) })
        Require(!codes.Contains(id) && cards.Fields.Any(f => f.Name == name && f.Constant is int code && code == id),
            $"Recheck the reserved {name} goal ID against the installed game.");
    // 旧试验号不再登记，仍不能复用。
    foreach (int id in Enumerable.Range(1003, 4))
        Require(!codes.Contains(id) && !cards.Fields.Any(f => f.Constant is int code && code == id),
            $"Keep retired goal ID {id} unused.");
    var all = RequireHook(patches, "System.Collections.Generic.List`1<GameGoal> GameManager::GetAllGoals()",
        "HarmonyPostfix", "ServiceTask");
    var objectForGoal = RequireHook(patches, "IGameGoalObject GameManager::GetObjectForGoal(GameGoal)",
        "HarmonyPrefix", "ServiceTask");
    // 正式抽签只保留七个任务位，不启用隔离试验或练习房指定任务。
    const int livePool = 1987;
    var pool = plugin.GetType("RatLab.Advanced.GoalPool");
    var entry = cards.Methods.Single(m => m.FullName == draw);
    var call = Calls(entry, "System.Void RatLab.Advanced.ServiceTask::DrawCore(GameManager,RatLab.Advanced.GoalPool,System.Boolean)",
        hasThis: false)[0];
    var practice = Argument(call, 2);
    Require(pool.Fields.Single(f => f.Name == "Heist").Constant is 64 && pool.Fields.Single(f => f.Name == "Relight").Constant is 128 &&
        pool.Fields.Single(f => f.Name == "Paper").Constant is 256 &&
        pool.Fields.Single(f => f.Name == "Flour").Constant is 512 && pool.Fields.Single(f => f.Name == "Napkins").Constant is 1024 &&
        pool.Fields.Single(f => f.Name == "All").Constant is livePool &&
        !pool.Fields.Any(f => f.Name is "Doors" or "Candles" or "Pour" or "Sinks") &&
        LoadInt(practice) == 0 && practice.Previous?.OpCode.Code == Code.And && practice.Previous.Previous?.Operand is livePool,
        "Only the seven live tasks may enter a regular draw.");
    var selected = cards.Methods.Single(m => m.Name == "Selected");
    foreach (var path in new[] { all.Handler, objectForGoal.Handler, selected })
        Calls(path, cards.Methods.Single(m => m.Name == "IsCustom").FullName, hasThis: false);
    var relightTask = plugin.GetType("RatLab.Advanced.Relight");
    Calls(relightTask.Methods.Single(m => m.Name == "get_Selected"), selected.FullName, hasThis: false);
    Require(objectForGoal.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        objectForGoal.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.FullName == "IGameGoalObject&"),
        "The client and host must resolve the same custom goal object on repeated lookups.");
    var init = game.GetType("GameManager").Methods.Single(m => m.Name == "InitGoals");
    Require(Calls(init, all.Original.FullName)[0].Offset < Calls(init, objectForGoal.Original.FullName)[0].Offset,
        "The game must register each goal type before the completion checks can query its object.");
    var completed = cards.Methods.Single(m => m.Name == "get_IsCompleted");
    Calls(completed, "System.Collections.Generic.List`1<GameGoal> GameManager::GetCurrentGoals()", 0);
    Calls(completed, "System.Boolean GameManager::GoalIsActive(GameGoal)", 0);
    const string input = "(Unity.Netcode.NetworkBehaviour,Unity.Netcode.FastBufferReader,Unity.Netcode.__RpcParams)";
    var candles = RequireHook(patches, "System.Void CandleInteractable::__rpc_handler_1968221274" + input,
        "HarmonyPrefix", "TableCandles", hasThis: false);
    var offer = RequireHook(patches, "System.Boolean CandleInteractable::CanBeInteractedBy(PlayerController)",
        "HarmonyPostfix", "TableCandles");
    var light = RequireHook(patches, "System.String CandleInteractable::GetText(PlayerController)",
        "HarmonyPostfix", "TableCandles");
    Require(candles.Handler.ReturnType.MetadataType == MetadataType.Boolean,
        "The candle prefix must be able to skip native extinguishing.");
    var relight = relightTask.Methods.Single(m => m.Name == "Receive");
    var extinguish = CheckActorRequest(candles.Original, "ExtinguishServerRpc", relight);
    const string sound = "System.Void CandleInteractable::PlayExtinguishEffectClientRpc()";
    const string increment = "System.Void ExtinguishCandlesGoal::AddExtinguishedCandleServerRpc(Unity.Netcode.NetworkBehaviourReference)";
    Calls(extinguish, sound);
    Calls(extinguish, increment);
    Calls(candles.Handler, sound, 0);
    Calls(candles.Handler, increment, 0);
    Calls(relight, sound);
    Calls(relight, increment, 0);
    CheckRelight(candles.Handler, offer.Handler, light.Handler, relight);
    var microwave = RequireHook(patches, "System.Void MicrowaveTimerInteractable::__rpc_handler_2804497390" + input,
        "HarmonyPostfix", "ServiceGoals", hasThis: false);
    Calls(microwave.Original, "System.Void MicrowaveTimerInteractable::ToggleServerRpc()");
    var service = plugin.GetType("RatLab.Advanced.ServiceGoals");
    var sender = service.Methods.Single(m => m.Name == "Sender");
    Calls(microwave.Handler, sender.FullName, hasThis: false);
    Calls(sender, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false);
    Require(sender.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "SenderClientId" }),
        "Task credit must come from the actual received RPC sender.");

    var heard = RequireHook(patches, NamedAlert, "HarmonyPostfix", "ServiceAlerts");
    var notify = plugin.GetType("RatLab.Advanced.ServiceAlerts").Methods.Single(m => m.Name == "Alert");
    Calls(notify, NamedAlert);
    CheckAlertDelivery(heard.Original, "System.Void GameScreen::ShowAlertMessage(UnityEngine.Vector3,System.String)");

    RequireHook(patches, "System.Void GameScreen::InitializePlanElements()", "HarmonyTranspiler", "TaskBook");
    RequireHook(patches, "System.Void GameScreen::ShowGoalCompletedMessage(GameGoal,System.Int32,System.String)",
        "HarmonyTranspiler", "TaskBook");
    var place = RequireHook(patches, "Location GoalExtensions::GetGoalLocation(GameGoal)", "HarmonyPostfix", "TaskBook", hasThis: false);
    var text = RequireHook(patches, "System.String PlanElement::GetGoalText(GameGoal,System.Boolean,System.Boolean)",
        "HarmonyPrefix", "TaskBook", hasThis: false);
    RequireHook(patches, text.Original.FullName, "HarmonyPostfix", "Restaurant", hasThis: false);
    var update = RequireHook(patches, "System.Void PlanElement::Update()", "HarmonyPrefix", "TaskBook");
    Require(text.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        text.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.FullName == "System.String&") &&
        update.Handler.Parameters.Any(p => p.Name == "___textCreated" && p.ParameterType.FullName == "System.Boolean&"),
        "Task descriptions must replace native labels and invalidate the displayed card after a progress change.");
    CheckTaskLocations(game, plugin, patches, place, text, update);
    CheckMinimap(game, plugin);
    var manager = game.GetType("GameManager");
    var check = manager.Methods.Single(m => m.Name == "CheckWinConditions");
    var lookup = Calls(check, "IGameGoalObject GameManager::GetObjectForGoal(GameGoal)")[0];
    var player = Calls(check, "PlayerController IGameGoalObject::get_CompletedBy()", 3);
    var score = Calls(check, "System.Void GameManager::UpdateScoreDataRatServerRpc(System.UInt64,ScoreDataField_Rat,System.Int32)")[0];
    var rating = Calls(check, "System.Void Unity.Netcode.NetworkVariable`1<System.Int32>::set_Value(!0)")[0];
    Require(rating.Offset < lookup.Offset && lookup.Offset < player[0].Offset && player[1].Offset < score.Offset &&
        score.Previous?.OpCode.Code == Code.Ldc_I4_1, "Recheck how the original star and goal credit are settled.");
}

static void CheckKitchen(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    var paper = RequireHook(patches, "System.Boolean PickUpInteractable::CanBeInteractedBy(PlayerController)",
        "HarmonyPostfix", "KitchenInteract");
    var offer = RequireHook(patches, "System.Boolean PlayerController::InteractWithHoldingObject()", "HarmonyPrefix", "KitchenInteract");
    var scan = game.GetType("RatController").Methods.Single(m => m.Name == "UpdateNearestTrigger");
    var held = Calls(scan, offer.Original.FullName)[0];
    Require(paper.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.FullName == "System.Boolean&") &&
        Calls(scan, "System.Boolean Interactable::CanBeInteractedBy(PlayerController)")[0].Offset < held.Offset &&
        held.Offset < Calls(scan, "System.Void PlayerController::PerformInteractions()")[0].Offset,
        "Offer the kitchen interaction after the rat's candidate scan and before the stock use action.");
    var dispatch = Method("Session", "ReceiveKitchen");
    foreach (string type in new[] { "FlourTask", "NapkinTask" })
        Calls(dispatch, Method(type, "Receive").FullName, hasThis: false);
    var burn = Method("NapkinTask", "Receive");
    Require(Calls(burn, "System.Void PickUpInteractable::Drop(PlayerController)")[0].Offset <
        Calls(burn, "System.Void PickUpInteractable::DespawnServerRpc(System.Boolean)")[0].Offset,
        "Release a carried napkin before consuming it.");
    Calls(Method("RestaurantMap", "InWater"), "System.Boolean RatLab.API.IRestaurantLayout::InWater(UnityEngine.Bounds)");

    // 三项任务读同一难度档。结算和任务书都用各自按现场供应算出的目标数。
    foreach (var (task, amount) in new[] { ("FlourTask", "Sacks"), ("NapkinTask", "Napkins"), ("Relight", "Candles") })
    {
        var required = Method(task, "get_Required");
        var compute = Calls(required, Method("TaskAmounts", amount).FullName, hasThis: false)[0];
        Require(required.Body.Instructions.Any(i => i.Offset < compute.Offset && i.Operand is FieldReference
        { FullName: "System.Int32 GameDifficultySettings::ToiletClogAmount" }),
            $"Use the current difficulty when calculating the {task} target.");
        Calls(Method(task, "get_Done"), required.FullName, hasThis: false);
        Calls(Method("TaskBook", "Describe"), required.FullName, hasThis: false);
    }
    Calls(Method("FlourTask", "get_Required"), Method("FlourTask", "get_Found").FullName, hasThis: false);

    // 复用原版粒子形状，换上独立的面粉材质后再播放，不改袋子或烟雾预制件的共享材质。
    var puff = Method("FlourDust", "Puff");
    Calls(Method("FlourDust", "Burst"), puff.FullName);
    var stop = Calls(puff, "System.Void UnityEngine.ParticleSystem::Stop(System.Boolean,UnityEngine.ParticleSystemStopBehavior)")[0];
    var paint = Calls(puff, "System.Void UnityEngine.Renderer::set_sharedMaterial(UnityEngine.Material)")[0];
    var burst = Calls(puff, "System.Void UnityEngine.ParticleSystem/EmissionModule::SetBursts(UnityEngine.ParticleSystem/Burst[])")[0];
    var play = Calls(puff, "System.Void UnityEngine.ParticleSystem::Play()")[0];
    Require(stop.Offset < paint.Offset && paint.Offset < play.Offset && stop.Offset < burst.Offset && burst.Offset < play.Offset &&
        Calls(puff, "UnityEngine.Material UnityEngine.Renderer::get_sharedMaterial()")[0].Next?.Operand is MethodReference
        { FullName: "System.Void UnityEngine.Material::.ctor(UnityEngine.Material)" } &&
        paint.Previous?.Operand is FieldReference material && Calls(Method("FlourDust", "OnDestroy"),
            "System.Void UnityEngine.Object::Destroy(UnityEngine.Object)", hasThis: false)[0].Previous?.Operand == material,
        "Set up the flour burst before playback and release its copied material on destruction.");
}

static void CheckPaperDispenser(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // 飘纸借用架子上的网格、材质和原版拾取音；能捡起来的纸另由房主生成。
    var fly = Method("PaperSheet", "Fly");
    Calls(Method("PaperTask", "PullEffect"), fly.FullName, hasThis: false);
    Require(Calls(fly, "UnityEngine.Mesh UnityEngine.MeshFilter::get_sharedMesh()")[0].Next ==
        Calls(fly, "System.Void UnityEngine.MeshFilter::set_sharedMesh(UnityEngine.Mesh)")[0] &&
        Calls(fly, "UnityEngine.Material[] UnityEngine.Renderer::get_sharedMaterials()")[0].Next ==
        Calls(fly, "System.Void UnityEngine.Renderer::set_sharedMaterials(UnityEngine.Material[])")[0] &&
        Calls(fly, "FMODUnity.EventReference FMODUnity.RuntimeManager::PathToEventReference(System.String)",
            hasThis: false)[0].Previous?.Operand is "event:/Interactions/Pickup",
        "Use the native dispenser sheet and pickup sound for the local pull effect.");
    Calls(fly, "System.Void Extensions::PlayOneShotWithParameters(FMODUnity.EventReference,UnityEngine.Vector3," +
        "System.ValueTuple`2<System.String,System.Single>[])", hasThis: false);
    Calls(fly, "System.Void UnityEngine.Object::Destroy(UnityEngine.Object,System.Single)", hasThis: false);

    var dispense = Method("ToiletSupply", "Dispense");
    var receive = Method("PaperTask", "Receive");
    var supply = Calls(receive, dispense.FullName, hasThis: false)[0];
    Require(Call(receive, "PaperTask", "get_CanPull").Offset < supply.Offset &&
        Call(receive, "GoalLock", "get_Until").Offset < supply.Offset &&
        Calls(receive, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0].Offset < supply.Offset &&
        Call(receive, "ServiceGoals", "InReach").Offset < supply.Offset,
        "Check the active dispenser, task lock, sender and distance before granting paper.");
    Require(Call(dispense, "ToiletSupply", "get_Host").Offset < Call(dispense, "ToiletSupply", "Spawn").Offset,
        "Only the restaurant host may dispense a real paper ball.");
    var prefab = Method("ToiletSupply", "Prefab");
    Require(prefab.Body.Instructions.Any(i => i.Operand is FieldReference { DeclaringType.Name: "TrashSpawnArea", Name: "ObjectsToSpawn" }) &&
        prefab.Body.Instructions.Any(i => i.Operand is "paper"), "Use the game's paper prefab.");
    Calls(prefab, "System.Boolean UnityEngine.GameObject::TryGetComponent<Cloggable>(!!0&)");
    var spawn = Method("ToiletSupply", "Spawn");
    var network = Calls(spawn, "System.Void Unity.Netcode.NetworkObject::Spawn(System.Boolean)")[0];
    Require(Call(spawn, "ToiletSupply", "Prefab").Offset < network.Offset &&
        Call(spawn, "PaperSupply", "CanDispense").Offset < network.Offset && network.Previous.OpCode.Code == Code.Ldc_I4_1,
        "Check the native prefab and rack limit before spawning a scene-bound paper ball.");
    Calls(Method("ToiletSupply", "Rollback"), "System.Void Unity.Netcode.NetworkObject::Despawn(System.Boolean)");
    Call(Method("ToiletPair", "CheckDrops"), "ToiletSupply", "IsDispensed");

    // 进度增长和独立的空消息都只播放本地效果，客机不生成联网实物。
    Call(Method("PaperTask", "get_CanPull"), "Session", "get_PaperEnabled");
    Call(receive, "Session", "PaperPulled");
    Call(Method("ServiceTask", "Receive"), "PaperTask", "PullEffect");
    Call(FromHost(plugin, opening: false), "PaperTask", "PullEffect");
}

static void CheckRelight(MethodDefinition blow, MethodDefinition offer, MethodDefinition text, MethodDefinition receive)
{
    MethodDefinition Method(string type, string name) =>
        blow.Module.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // 原版灭烛后会撤下交互。重新点火和吹灭共用一次原生请求，房主按当前阶段再核持物。
    var branch = Calls(blow, receive.FullName, hasThis: false)[0];
    Require(Call(blow, "Relight", "get_Selected").Offset < branch.Offset &&
        branch.Next?.OpCode.Code == Code.Ldc_I4_0 && branch.Next.Next?.OpCode.Code == Code.Ret,
        "Handle relighting through the candle request without running the stock extinguish counter.");
    Require(text.Parameters.Any(p => p.Name == "__result" && p.ParameterType.FullName == "System.String&") &&
        text.Body.Instructions.Any(i => i.Operand is "interact_light"),
        "Offer the native light prompt when the player can relight a candle.");
    foreach (var prompt in new[] { text, offer })
        Require(Call(prompt, "Relight", "get_Selected").Offset < Call(prompt, "Relight", "CanUse").Offset,
            "Only override candle interactions for the selected relight task.");
    // 检查所有可用的原版桌烛，不再按长桌过滤。法阵和装饰浮烛不在此类型内。
    var scan = Method("Relight", "Scan");
    Calls(scan, "!!0[] UnityEngine.Object::FindObjectsByType<CandleInteractable>(UnityEngine.FindObjectsSortMode)", hasThis: false);
    Call(scan, "TableCandles", "HasCollider");
    foreach (var path in new[] { scan, Method("Relight", "Ready"), Method("ServiceAlerts", "Notify"), Method("TaskBook", "Candles") })
        Call(path, "Relight", "get_Required");
    var use = Method("Relight", "CanUse");
    Call(use, "Relight", "Lighter");
    Calls(use, "PickUpInteractable PlayerController::get_HeldObject()");
    Calls(use, "PlayerController PickUpInteractable::get_HeldBy()");
    var sender = Calls(receive, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    var held = Calls(receive, use.FullName, hasThis: false)[0];
    var match = Call(receive, "ServiceGoals", "ReadAndMatchActor");
    var flame = Calls(receive, "System.Void Unity.Netcode.NetworkVariable`1<System.Boolean>::set_Value(!0)")[0];
    Require(sender.Previous?.Operand is FieldReference { Name: "SenderClientId" } &&
        Call(receive, "GoalLock", "get_Until").Offset < flame.Offset && sender.Offset < held.Offset && held.Offset < match.Offset &&
        Call(receive, "ServiceGoals", "InReach").Offset < match.Offset && match.Offset < flame.Offset &&
        flame.Previous?.Previous?.Operand is FieldReference { DeclaringType.Name: "CandleInteractable", Name: "IsOnVar" } &&
        flame.Offset < Call(receive, "Relight", "set_Status").Offset,
        "Verify the sender, carried item and reach before changing the native flame and advancing the task.");
    var notice = Call(receive, "ServiceAlerts", "Report");
    Require(receive.Body.Instructions.Any(i => i.Offset < notice.Offset && i.Operand is "ratlab.candle.relight" &&
        i.Previous?.Operand is 1008 && i.Previous.Previous?.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S &&
        i.Previous.Previous.Operand is Instruction skip && skip.Offset > notice.Offset &&
        i.Previous.Previous.Previous?.Operand is MethodReference { DeclaringType.Name: "Relight", Name: "get_Required" } &&
        i.Previous.Previous.Previous.Previous?.Operand is MethodReference { DeclaringType.Name: "Relight", Name: "get_Status" }),
        "Notify the chef only when the last required candle goes out.");
    var finish = Method("ServiceGoals", "Tick");
    Call(finish, "Relight", "get_Last");
    Call(finish, "Relight", "get_Done");
    Call(Method("ServiceTask", "FindNearest"), "Relight", "Nearest");
    Call(Method("ServiceTask", "Reset"), "ServiceTask", "ResetStations");
    // 正式局仍用四字节进度。点灯占首字节高四位，割袋和餐巾各占第三字节的四位。
    var pack = Call(Method("ServiceTask", "Tick"), "TaskProgress", "PackMatch");
    foreach (var (field, owner, slot, shift) in new[]
    {
        ("Relight", "Relight", 5, 4), ("Flour", "FlourTask", 2, 16), ("Napkins", "NapkinTask", 3, 20)
    })
    {
        Call(Method("ServiceTask", "ResetStations"), owner, "Reset");
        Call(Method("ServiceTask", "Status"), "TaskProgress", field);
        Require(Argument(pack, slot).Operand is MethodReference source && source.FullName == Method(owner, "get_Status").FullName &&
            Method("TaskProgress", field).Body.Instructions.Any(i => i.OpCode.Code == Code.Shr && LoadInt(i.Previous) == shift &&
                LoadInt(i.Next) == 15 && i.Next.Next.OpCode.Code == Code.And),
            $"Recheck the live {field} progress field at bit {shift}.");
    }
}

static void CheckTaskLocations(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches, Hook place, Hook text, Hook update)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // RoomHints 依赖两条不同的原版路径。任务书另起地点行，短清单只替换现有括号。
    const string translate = "System.String Extensions::TranslateEnum<Location>(T)";
    var card = Calls(update.Original, text.Original.FullName, 2, hasThis: false)[1];
    var location = Calls(update.Original, place.Original.FullName, hasThis: false)[0];
    var inline = Calls(text.Original, place.Original.FullName, hasThis: false)[0];
    Require(card.Offset < location.Offset && location.Offset < Calls(update.Original, translate, hasThis: false)[0].Offset &&
        update.Original.Body.Instructions.Any(i => i.Offset < card.Offset && i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { FullName: "System.Boolean PlanElement::textCreated" } &&
            i.Previous?.OpCode.Code == Code.Ldc_I4_1) &&
        inline.Previous?.Previous?.Operand is " <size=70%>(" && inline.Next == Calls(text.Original, translate, hasThis: false)[0] &&
        inline.Next.Next?.Operand is ")</size>", "Recheck the native card and short-list location formats.");
    var todo = game.GetType("GameScreen").Methods.Single(m => m.Name == "GetGoalsText");
    const string goals = "System.Collections.Generic.List`1<GameGoal> GameManager::GetCurrentGoals()";
    var item = Calls(todo, text.Original.FullName, hasThis: false)[0];
    Require(Calls(todo, goals)[0].Offset < item.Offset && item.Previous?.OpCode.Code == Code.Ldc_I4_1 &&
        item.Previous.Previous?.OpCode.Code == Code.Ldc_I4_1, "The short list must request brief titles with locations.");

    // 房间身份取自已落地的站点。坐标变换与可选地图提供的本机译名都不能重写地点枚举。
    var map = Method("RestaurantMap", "RoomName");
    var label = Method("Restaurant", "RoomLabel");
    // 日志与任务都按本端实际布局归类，第三方布局也走同一个查询。
    Call(Method("PerfMeter", "Map"), "RestaurantMap", "get_Current");
    Require(Call(map, "RestaurantMap", "get_Current").Offset <
        Calls(map, "System.String RatLab.API.IRestaurantLayout::RoomName(Location)")[0].Offset &&
        Call(label, "RestaurantMap", "RoomName").Offset <
        Calls(label, "System.String Extensions::TranslateEnum<Location>(!!0)", hasThis: false)[0].Offset,
        "Ask the current layout for a local label and keep the native translation as fallback.");
    var room = Method("Restaurant", "Room");
    Require(room.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "Sites" }) &&
        !room.Body.Instructions.Any(i => i.Operand is MethodReference { DeclaringType.Name: "RestaurantMap" }),
        "Use the station's stable room even when its furniture moves.");
    var hint = RequireHook(patches, place.Original.FullName, "HarmonyPostfix", "Restaurant", hasThis: false);
    Require(Call(hint.Handler, "Restaurant", "RevealedSite").Offset < Call(hint.Handler, "Restaurant", "Room").Offset,
        "Only reveal the starting room of an active station.");
    Calls(Method("RestaurantMap", "AlternateStation"), AlternateStation);
    Call(Method("Restaurant", "TryPlace"), "RestaurantMap", "AlternateStation");
    Call(Method("Restaurant", "ClueHint"), "RestaurantMap", "AlternateStation");
    Call(Method("Restaurant", "ClueText"), "Restaurant", "NoteRoom");
    var materialHint = Method("TaskBook", "MaterialHint");
    Calls(Method("Restaurant", "ClueText"), materialHint.FullName, hasThis: false);
    Call(materialHint, "Restaurant", "RoomLabel");
    Require(Call(label, "RestaurantMap", "RoomName").Previous?.OpCode.Code == Code.Ldc_I4_0 &&
        Call(Method("TaskBook", "OvenText"), "RestaurantMap", "RoomName").Previous?.OpCode.Code == Code.Ldc_I4_1 &&
        Call(Method("ServiceAlerts", "Notify"), "RestaurantMap", "RoomName").Previous?.OpCode.Code == Code.Ldc_I4_1,
        "Only oven labels and alerts may use the annex name. Keep other station labels in their original rooms.");
    CheckAnnexOven(plugin);

    var next = Method("TaskBook", "NextRoom");
    var show = Method("TaskBook", "ShowRoom");
    var heist = Method("TaskBook", "HeistRooms");
    Call(place.Handler, "TaskBook", "NextRoom");
    Call(show, "ServiceTask", "Revealed");
    // 短清单句尾和任务书另起的那行分开写，两处都要先看这项任务有没有揭晓。
    var where = Method("TaskBook", "Where");
    var clue = Method("TaskBook", "Clue");
    Call(text.Handler, "TaskBook", "Where");
    Call(text.Handler, "TaskBook", "Clue");
    Require(show.Body.Instructions.Any(i => i.Operand is FieldReference
    { FullName: "Unity.Netcode.NetworkVariable`1<GameState> GameManager::CurrentGameState" }) &&
        new[] { where, clue }.All(path => Call(path, "TaskBook", "ShowRoom").Offset < Call(path, "TaskBook", "HeistRooms").Offset) &&
        Call(clue, "TaskBook", "ShowRoom").Offset < Call(clue, "TaskBook", "OvenText").Offset &&
        Call(next, "TaskBook", "ShowRoom").Offset < Call(next, "ServiceTask", "Status").Offset &&
        Call(heist, "Seating", "Site").Previous?.OpCode.Code == Code.Ldc_I4_3,
        "Check progress after reveal and locate the ring from its original station slot.");
    Call(next, "TaskBook", "HeistRooms");
    Call(heist, "Restaurant", "Room");
    Calls(heist, place.Original.FullName, 2, hasThis: false);
    Calls(where, label.FullName, 6, hasThis: false);
    Calls(clue, label.FullName, 3, hasThis: false);
    // 烧纸和点回蜡烛与换过房间的原版任务共用起点判断。
    Calls(clue, materialHint.FullName, 2, hasThis: false);
    Call(Method("ServiceTask", "Status"), "ServiceHeist", "get_Status");
    // GoalIsActive 会重填短清单正在枚举的列表。
    foreach (var path in new[] { text.Handler, hint.Handler, next, show, heist, where, clue, Method("Restaurant", "RevealedSite"),
        Method("ServiceTask", "Revealed"), Method("ServiceHeist", "get_Status") })
    {
        Calls(path, "System.Boolean GameManager::GoalIsActive(GameGoal)", 0);
        Calls(path, goals, 0);
    }
}

static void CheckAnnexOven(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];
    const string api = "RatLab.API.IRestaurantLayout::";
    const int bit = 0x1000;
    var plan = Method("Seating", "Plan");
    Require(plan.Body.Instructions.Any(i => i.Operand is int mask && mask == ~bit && i.Next?.OpCode.Code == Code.And &&
        i.Next.Next?.OpCode.Code == Code.Ldc_I4_3 && i.Next.Next.Next?.OpCode.Code == Code.Shr) &&
        Method("Seating", "AnnexOven").Body.Instructions.Any(i => i.Operand is bit && i.Next?.OpCode.Code == Code.And),
        "The annex bit must not affect the base station plan or the three altar bits.");
    foreach (string method in new[] { "Valid", "Site", "Draw" })
        Calls(Method("Seating", method), plan.FullName, hasThis: false);
    Call(Method("Session", "ValidMatch"), "Seating", "Valid");
    var draw = Method("Restaurant", "Draw");
    Require(Call(draw, "RestaurantMap", "get_SupportsAnnexOven").Offset < Call(draw, "Seating", "Draw").Offset,
        "Check support for the annex before drawing the oven location.");

    var move = Method("Restaurant", "MoveAnnexOven");
    var attempt = Call(move, "RestaurantMap", "MoveAnnexOven");
    var commit = Call(move, "Seating", "SetOven");
    Require(attempt.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
        attempt.Next.Next?.OpCode.Code == Code.Ldc_I4_0 && attempt.Next.Next.Next?.OpCode.Code == Code.Ret &&
        attempt.Offset < commit.Offset && commit.Previous?.OpCode.Code == Code.Ldc_I4_1 &&
        commit.Next?.OpCode.Code == Code.Stsfld && commit.Next.Operand is FieldReference { Name: "_layout" } &&
        Calls(Method("RestaurantMap", "MoveAnnexOven"), AnnexMove)[0].Previous?.Previous?.Operand is 1001,
        "Publish the annex bit only after the map provider has moved the oven for goal 1001.");
    var replace = Method("Restaurant", "Replace");
    Require(Call(replace, "Seating", "SetOven").Previous?.OpCode.Code == Code.Ldc_I4_0 &&
        Calls(replace, move.FullName, hasThis: false)[0].Offset < Call(replace, "RestaurantMap", "Bind").Offset,
        "Start with a plain plan and wait for annex readiness if the first placement fails.");
    var apply = Method("Restaurant", "Apply");
    Require(Calls(apply, move.FullName, hasThis: false)[0].Offset < Calls(apply, replace.FullName, hasThis: false)[0].Offset,
        "A late oven placement must have its own path before replacing the base layout.");
    var late = Method("RestaurantMap", "PlaceOven");
    Require(Call(late, "Seating", "SetOven").Offset < Calls(late, apply.FullName, hasThis: false)[0].Offset,
        "On annex readiness, retry placement through the normal layout owner.");
    foreach (var (method, eventName) in new[] { ("Bind", "add_AnnexReady"), ("Clear", "remove_AnnexReady") })
    {
        var subscription = Method("RestaurantMap", method);
        Calls(subscription, $"System.Void {api}{eventName}(System.Action)");
        Require(subscription.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldftn &&
            i.Operand is MethodReference handler && handler.FullName == late.FullName),
            $"Use the same delayed oven callback in RestaurantMap.{method}.");
    }
    var name = Method("RestaurantMap", "RoomName");
    Require(Call(name, "Seating", "AnnexOven").Offset < Calls(name, $"System.String {api}get_AnnexOvenRoomName()")[0].Offset,
        "Do not use the annex label until the oven has moved.");
    Call(Method("TaskBook", "DisplayRevision"), "Seating", "AnnexOven");
}

static void CheckMinimap(ModuleDefinition game, ModuleDefinition plugin)
{
    var camera = game.GetType("MinimapCamera");
    MethodDefinition Native(string name) => camera.Methods.Single(m => m.Name == name);
    var schedule = Native("ScheduleMinimapUpdate");
    var apply = plugin.GetType("RatLab.Advanced.Restaurant").Methods.Single(m => m.Name == "Apply");
    var queued = Calls(apply, schedule.FullName)[0];
    Require(Calls(apply, "System.Void UnityEngine.Physics::SyncTransforms()", hasThis: false)[0].Offset < queued.Offset &&
        queued.Offset < Calls(apply, "System.Void GameScreen::InitializePlanElements()")[0].Offset &&
        queued.Offset < Calls(apply, "System.Void GameScreen::UpdateTodo()")[0].Offset,
        "After moving stations, sync transforms, queue the map and invalidate both task lists.");
    Calls(Native("Instance_LanguageChanged"), schedule.FullName);
    Calls(plugin.GetType("RatLab.Advanced.LocalView").Methods.Single(m => m.Name == "Receive"), schedule.FullName);
    // 平面图和鼠窝共用原版相机。调度应使下一次延时绘制生效，不直接改画面。
    var render = Native("UpdateMinimap");
    var update = Native("Update");
    var redraw = Calls(update, render.FullName)[0];
    Require(schedule.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { FullName: "System.Boolean MinimapCamera::updated" } &&
        i.Previous?.OpCode.Code == Code.Ldc_I4_0) &&
        schedule.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { FullName: "System.Single MinimapCamera::time" } && i.Previous?.Operand is 0f) &&
        update.Body.Instructions.Any(i => i.Operand is .1f && i.Offset < redraw.Offset) &&
        Calls(render, "!!0 UnityEngine.Component::GetComponent<UnityEngine.Camera>()")[0].Next ==
            Calls(render, "System.Void UnityEngine.Camera::Render()")[0],
        "Recheck the native minimap refresh delay and render camera.");
}

// 原版吹烛和开关阀门都只传一个角色引用。补丁先查实际发送者，再核对引用。
static MethodDefinition CheckActorRequest(MethodDefinition dispatch, string name, MethodDefinition verify)
{
    const string read = "System.Void Unity.Netcode.FastBufferReader::ReadValueSafe<Unity.Netcode.NetworkBehaviourReference>" +
        "(!!0&,Unity.Netcode.FastBufferWriter/ForNetworkSerializable)";
    var service = verify.Module.GetType("RatLab.Advanced.ServiceGoals");
    var matches = service.Methods.Single(m => m.Name == "ReadAndMatchActor");
    Calls(matches, read);
    var type = dispatch.DeclaringType;
    var rpc = type.Methods.Single(m => m.FullName == $"System.Void {type.Name}::{name}(Unity.Netcode.NetworkBehaviourReference)");
    Calls(type.Methods.Single(m => m.Name == "CompleteInstantInteraction"), rpc.FullName);
    var match = Calls(verify, matches.FullName, hasThis: false)[0];
    Require(Calls(dispatch, read)[0].Offset < Calls(dispatch, rpc.FullName)[0].Offset &&
        verify.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "SenderClientId" }) &&
        Calls(verify, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0].Offset < match.Offset,
        $"Recheck the sender and player reference for {rpc.FullName}.");
    return rpc;
}

// 只放行两对经核对的前后缀。试验版的开关、交互条件和提示不能跟着进入正式包。
static HashSet<Hook> CheckValveKicks(ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    var closing = Method("ValveKick", "Closing");
    var position = Calls(closing, "System.Int32 Unity.Netcode.FastBufferReader::get_Position()")[0];
    var check = Call(closing, "ServiceGoals", "ReadAndMatchActor");
    var restore = Calls(closing, "System.Void Unity.Netcode.FastBufferReader::Seek(System.Int32)")[0];
    Require(Call(closing, "TaskKick", "CanKick").Offset < check.Offset &&
        Call(closing, "ServiceGoals", "InReach").Offset < check.Offset && position.Offset < check.Offset &&
        ReadsSaved(position.Next, restore.Previous) &&
        closing.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally &&
            h.TryStart.Offset <= check.Offset && check.Offset < h.TryEnd.Offset &&
            h.HandlerStart.Offset <= restore.Offset && restore.Offset < h.HandlerEnd.Offset),
        "After checking a valve request, restore the reader for the native toggle even on rejection.");
    var loss = Method("ValveKick", "Loss");
    var amount = Calls(loss, "System.Single RatLab.Advanced.TaskKickRules::Loss(System.Single,System.Int32)", hasThis: false)[0];
    Require(Call(loss, "Session", "get_Epoch").Offset < amount.Offset && Call(loss, "TaskKick", "CanKick").Offset < amount.Offset &&
        Call(loss, "TaskKick", "Count").Offset < amount.Offset, "Recheck this round and task before reducing valve progress.");

    const string input = "(Unity.Netcode.NetworkBehaviour,Unity.Netcode.FastBufferReader,Unity.Netcode.__RpcParams)";
    var allowed = new HashSet<Hook>();
    foreach (var (target, toggle, kind) in new[]
    {
        ("OpenFaucetInteractable::__rpc_handler_1907421309", "ToggleOpenFaucetServerRpc", "Water"),
        ("BeerTapInteractable::__rpc_handler_3004362759", "ToggleOpenServerRpc", "Beer")
    })
    {
        string signature = "System.Void " + target + input;
        var before = RequireHook(patches, signature, "HarmonyPrefix", "ValveKick", hasThis: false, handler: "Before" + kind);
        var after = RequireHook(patches, signature, "HarmonyPostfix", "ValveKick", hasThis: false, handler: "After" + kind);
        var rpc = CheckActorRequest(before.Original, toggle, closing);
        Calls(rpc, "System.Void Unity.Netcode.NetworkVariable`1<System.Boolean>::set_Value(!0)");
        CheckObservation(before.Handler, after.Handler);
        Calls(before.Handler, closing.FullName, hasThis: false);
        var write = kind == "Water" ?
            Calls(after.Handler, "System.Void Unity.Netcode.NetworkVariable`1<System.Single>::set_Value(!0)")[0] :
            after.Handler.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld &&
                i.Operand is FieldReference { FullName: "System.Single BeerTapGoal::TimeOpenAmount" });
        Require((kind != "Water" || Argument(write, 1).Previous.Operand is FieldReference { Name: "FillAmountVar" }) &&
            Calls(after.Handler, loss.FullName, hasThis: false)[0].Offset < write.Offset &&
            write.Offset < Call(after.Handler, "TaskKick", "Record").Offset,
            $"Only record the {kind} kick after writing reduced progress.");
        allowed.Add(before);
        allowed.Add(after);
    }
    return allowed;
}

static void CheckTaskKick(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    var gate = Method("TaskKick", "CanKick");
    Call(gate, "Plugin", "get_TaskKickEnabled");
    Call(gate, "GoalLock", "get_Checking");
    Call(gate, "GoalLock", "get_Until");
    Call(gate, "TarotGoal", "get_Settling");
    var revealed = Call(gate, "ServiceTask", "Revealed");
    Require(revealed.Offset < Call(gate, "PaperTask", "get_Done").Offset &&
        revealed.Offset < Calls(gate, "System.Boolean GameManager::GoalIsCompleteNow(GameGoal)")[0].Offset,
        "Only inspect completion after the task is revealed. Paper uses the host's live count.");

    var draw = Method("KickPrompt", "Draw");
    Calls(Method("LocalView", "Draw"), draw.FullName, hasThis: false);
    Calls(draw, "System.String InputController::GetActionDisplayString(InteractionKey)");
    Calls(draw, "System.Boolean InputController::GetInteractionEndTriggered(InteractionKey)");
    Calls(draw, "System.Boolean RatLab.Advanced.CounterKick::CanKick(UnityEngine.Component)", hasThis: false);
    var finish = Method("KickAction", "Finish");
    var completed = Calls(draw, finish.FullName, hasThis: false)[0];
    Require(Call(draw, "KickPrompt", "Busy").Offset <
        Calls(draw, "System.Boolean InputController::GetInteractionStartTriggered(InteractionKey)")[0].Offset &&
        Calls(draw, "System.Double UnityEngine.Time::get_unscaledTimeAsDouble()", hasThis: false)[0].Offset < completed.Offset,
        "Time the hold locally after checking that the stock interaction is idle.");
    // 一秒前后的按键和发包数由烟测对照。成品中只允许完成读条这一条提交路径。
    var request = Method("Session", "RequestKick");
    var send = Calls(finish, request.FullName, hasThis: false)[0];
    var previous = Calls(finish, "System.Boolean RatLab.Advanced.CounterKick::CanKick(UnityEngine.Component,System.Byte&)",
        hasThis: false)[0];
    Require(previous.Offset < send.Offset &&
        !plugin.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand == finish && i != completed || i.Operand == request && i != send),
        "Only a completed hold may submit a kick. Starting or cancelling must stay local.");
    Call(Method("LocalView", "ResetInteractions"), "KickPrompt", "Reset");
    Call(Method("Session", "EndMatch"), "TaskKick", "Reset");

    var receive = Method("KickAction", "Receive");
    var aim = Calls(receive, "UnityEngine.Component RatLab.Advanced.CounterKick::Aim(ChefController,UnityEngine.Vector3)",
        hasThis: false)[0];
    var station = Call(receive, "KickAction", "Station");
    var commit = Call(receive, "CounterKick", "TryKick");
    Require(Calls(receive, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0].Offset <
        Call(receive, "KickAction", "Eligible").Offset &&
        Call(receive, "DuelAim", "ValidView").Offset < aim.Offset &&
        aim.Offset < station.Offset && station.Offset < commit.Offset &&
        Argument(commit, 1).OpCode.Code == Code.Ldarg_1,
        "Recheck the chef, view and aimed station on the host and pass the reported previous count to the task.");
    var loss = Method("CounterKick", "Loss");
    Require(Call(loss, "TaskKick", "CanKick").Offset <
        Calls(loss, "System.Int32 RatLab.Advanced.TaskKickRules::Loss(System.Int32,System.Int32)", hasThis: false)[0].Offset,
        "Recheck goal eligibility before reducing a counter.");
    var apply = Method("CounterKick", "TryKick");
    var count = Call(apply, "TaskKick", "Count");
    var paper = Call(apply, "PaperTask", "Rewind");
    var record = Call(apply, "TaskKick", "Record");
    var counters = Calls(apply, "System.Void Unity.Netcode.NetworkVariable`1<System.Int32>::set_Value(!0)", 2);
    var text = Calls(apply, "System.Void Unity.Netcode.NetworkVariable`1<Unity.Collections.FixedString64Bytes>::set_Value(!0)", 2);
    Require(count.Offset < paper.Offset && count.Offset < counters[0].Offset && count.Offset < text[0].Offset,
        "Read the task's current kick count before changing progress.");
    // 题面和输入框使用同一字段类型，仅核对 set_Value 的次数发现不了写反。
    static string? Field(Instruction setter) => (Argument(setter, 1).Previous.Operand as FieldReference)?.Name;
    Require(Field(counters[0]) == "RingTimesVar" && Field(counters[1]) == "CurrentPuzzleIndexVar" &&
        Field(text[0]) == "CurrentInputVar" && Field(text[1]) == "PuzzleTextVar" &&
        paper.Offset < record.Offset && counters[0].Offset < record.Offset &&
        text[0].Offset < counters[1].Offset && counters[1].Offset < Calls(apply, "System.String ComputerPuzzle::GetText()")[0].Offset &&
        text[1].Offset < record.Offset,
        "Rewind paper or bell progress, or clear the old input and sync the earlier puzzle before counting the kick.");
    Call(Method("TaskKick", "Record"), "Session", "SendKickCounts");
    Call(FromHost(plugin, opening: false), "TaskKick", "Receive");

    // 次数只送厨师。手动破坏成功时，房主和各客机都在本机的机关位置播放一次。
    var sound = Method("Session", "SabotageSound");
    var announce = Calls(receive, sound.FullName, hasThis: false)[0];
    Require(commit.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        commit.Next.Operand is Instruction skip && skip.Offset > announce.Offset,
        "Skip the sabotage sound when the manual kick fails.");
    Call(sound, "Session", "PostAll");
    Call(sound, "KickSound", "Play");
    Call(FromHost(plugin, opening: false), "KickSound", "Play");
    Calls(Method("KickSound", "Play"), "System.Void Extensions::Play(FMODUnity.EventReference,UnityEngine.Vector3)", hasThis: false);
}

static void CheckHeist(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    MethodDefinition Heist(string name) => Method("ServiceHeist", name);
    var goals = game.GetType("GameGoal").Fields;
    Require(goals.Single(f => f.Name == "StealRing").Constant is 5 &&
        goals.Single(f => f.Name == "StealReservedSign").Constant is 10,
        "Recheck native goal IDs for the ring and reserved sign.");
    var steal = RequireHook(patches, "System.Boolean StealInteractable::CanBeInteractedBy(PlayerController)",
        "HarmonyTranspiler", "ServiceHeist");
    var ring = RequireHook(patches, "System.Boolean RingInteractable::CanBeInteractedBy(PlayerController)",
        "HarmonyTranspiler", "ServiceHeist");
    Calls(ring.Handler, steal.Handler.FullName, hasThis: false);
    const string code = "System.Collections.Generic.IEnumerable`1<HarmonyLib.CodeInstruction>";
    Calls(steal.Handler, $"{code} HarmonyLib.Transpilers::MethodReplacer({code},System.Reflection.MethodBase,System.Reflection.MethodBase)",
        hasThis: false);
    var available = Heist("Available");
    Require(available.IsStatic && available.FullName == "System.Boolean RatLab.Advanced.ServiceHeist::Available(GameManager,GameGoal)" &&
        steal.Handler.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldstr).Select(i => i.Operand)
            .SequenceEqual(new[] { "GoalIsActive", "Available" }) &&
        Calls(available, "System.Boolean GameManager::GoalIsActive(GameGoal)")[0].Offset <
        Calls(available, Heist("get_Visible").FullName, hasThis: false)[0].Offset,
        "Keep stock goal handling and replace just the goal check on both pickup paths.");
    var visible = Heist("get_Visible");
    Calls(visible, Method("ServiceTask", "Selected").FullName, hasThis: false);
    Calls(visible, Method("ServiceTask", "Revealed").FullName, hasThis: false);
    var prepare = Heist("TryPrepare");
    Calls(prepare, "System.Boolean GameManager::ChosenGoalsContains(GameGoal)", 2);
    Calls(Method("ServiceTask", "DrawCore"), prepare.FullName, 2, hasThis: false);
    var pause = Method("GoalLock", "Paused");
    Require(Calls(pause, "PlayerController PickUpInteractable::get_HeldBy()")[0].Offset <
        Calls(pause, Heist("Owns").FullName, hasThis: false)[0].Offset, "Allow the carrier to drop either item during a lock.");

    // 原版的两种戒指实现都按碰撞盒判定入窝。任务只合并原生判定，不接管星数或计分。
    var nest = Heist("ReadNest");
    foreach (var (type, count) in new[] { ("StealInteractable", 2), ("RingInteractable", 1) })
    {
        var inside = game.GetType(type).Methods.Single(m => m.Name == "IsInNest");
        Calls(inside, "!!0 UnityEngine.Component::GetComponent<Nest>()");
        Calls(nest, inside.FullName, count);
    }
    var tick = Heist("Tick");
    Calls(Method("ServiceGoals", "Tick"), tick.FullName, hasThis: false);
    Calls(tick, nest.FullName, hasThis: false);
    Calls(tick, "PlayerController IGameGoalObject::get_CompletedBy()");
    Require(tick.Body.Instructions.Any(i => i.Operand is FieldReference
    { FullName: "PlayerController PickUpInteractable::LastHeldBy" }) &&
        !tick.Body.Instructions.Any(i => i.Operand is MemberReference { DeclaringType.Name: "GameManager" }),
        "Attribute the final delivery to a carrier and leave settlement to the native goal loop.");
}

// 正式程序集与练习房、离线冒烟的编译清单不同。直接检查交付物中的类型和实际注册目标。
static void CheckTaskFeatures(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Native(string type, string name) => game.GetType(type).Methods.Single(m => m.Name == name);
    MethodDefinition Local(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);

    foreach (string name in new[] { "ComputerVariants", "ComputerQuestions", "BottleWeight", "WireShuffle", "SafeSum",
        "ServicePour", "MeteredPour", "ServiceSinks", "FaucetHold", "TablePair", "DiningTable" })
        Require(plugin.GetType("RatLab.Advanced." + name) == null, $"Practice-only {name} must stay out of Advanced.");
    Require(!plugin.Resources.Any(r => r.Name == "RatLab.pour.tsv"), "Keep the experimental pour strings out of Advanced.");
    // 共用类型保留正式入口，不能把试验专用的分部类一并打包。
    foreach (var (type, methods) in new[]
    {
        ("ServiceTask", new[] { "get_Experimental", "DrawExperimental", "ExperimentalProgress" }),
        ("TaskProgress", new[] { "Pack", "Valid", "Doors", "Pour" }),
        ("TaskBook", new[] { "TrialText", "Pour", "Sinks" }),
        ("ServiceGoals", new[] { "CanUseDoors", "FindDoors", "ReadDoors" }),
        ("TableCandles", new[] { "Table", "get_Selected", "Scan", "BlowTrial", "OfferTrial" }),
        ("LocalView", new[] { "ApplyWires" })
    })
        foreach (var method in plugin.GetType("RatLab.Advanced." + type).Methods)
            Require(!methods.Contains(method.Name), $"Trial-only {method.FullName} must stay out of Advanced.");
    var valves = CheckValveKicks(plugin, patches);
    foreach (var patch in patches.Where(p => !valves.Contains(p)))
        Require(patch.Original.DeclaringType.Name is not ("PostIt" or "SafeButtonInteractable" or
            "BigRotatingDoorInteractable" or "BeerTapInteractable" or "AlcoholInteractable" or "OpenFaucetInteractable") &&
            patch.Original.FullName is not ("System.Void Computer::GeneratePuzzles()" or
                "System.Single PushableBottle::get_InteractionTime()" or "System.String PushableBottle::GetText(PlayerController)" or
                "System.String PushableBottle::GetStatusBarText()"), $"Keep native task behavior for {patch.Original.FullName}.");

    const string guard = "System.Boolean RatLab.Advanced.Plugin::TaskEnabled(RatLab.Advanced.TaskFeatures)";
    var receive = Local("LocalView", "Receive");
    var phone = Local("LocalView", "ApplyPhone");
    var features = plugin.GetType("RatLab.Advanced.TaskFeatures");
    Require(features.Fields.Single(f => f.Name == "Cables").Constant is (ushort)1 &&
        features.Fields.Single(f => f.Name == "Bottle").Constant is (ushort)2 &&
        features.Fields.Single(f => f.Name == "Notes").Constant is (ushort)4 &&
        features.Fields.Single(f => f.Name == "Phone").Constant is (ushort)8 &&
        features.Fields.Single(f => f.Name == "CageCheck").Constant is (ushort)16 &&
        features.Fields.Single(f => f.Name == "FastPoison").Constant is (ushort)32 &&
        features.Fields.Single(f => f.Name == "PoisonTraps").Constant is (ushort)64 &&
        features.Fields.Single(f => f.Name == "TaskKick").Constant is (ushort)128 &&
        features.Fields.Single(f => f.Name == "Paper").Constant is (ushort)256 &&
        features.Fields.Single(f => f.Name == "All").Constant is (ushort)511 &&
        LoadInt(Calls(Local("Plugin", "get_TaskKickEnabled"), "RatLab.Advanced.TaskFeatures RatLab.Advanced.Session::get_Features()",
            hasThis: false)[0].Next) == 128 &&
        Calls(phone, guard, hasThis: false)[0].Previous?.OpCode.Code == Code.Ldc_I4_8 &&
        Local("Plugin", "get_Features").Body.Instructions.Any(i => i.OpCode.Code == Code.And &&
            LoadInt(i.Previous) == (8 | 16 | 256)), "Only phone, cage timing and paper may pass the live feature mask.");
    var begin = Local("Session", "BeginMatch");
    // 开局和收到纯任务首帧时要同时拒绝开笼判定、快速下药和给鼠夹抹药。
    foreach (var gate in new[] { begin, Local("Session", "ValidTasks") })
    {
        var branch = gate.Body.Instructions.Single(i => i.Operand is (sbyte)(16 | 32 | 64) && i.Next.OpCode.Code == Code.And).Next.Next;
        var nonzero = branch.OpCode.Code switch
        {
            Code.Brtrue or Code.Brtrue_S => branch.Operand as Instruction,
            Code.Brfalse or Code.Brfalse_S => branch.Next,
            _ => null
        };
        Require(nonzero is { OpCode.Code: Code.Ldc_I4_0, Next.OpCode.Code: Code.Ret },
            $"Task-only matches must reject all three role bits in {gate.FullName}.");
    }
    Calls(begin, phone.FullName, hasThis: false);
    Calls(receive, phone.FullName, hasThis: false);
    var dial = Local("PhoneDial", "Apply");
    var reset = Local("PhoneDial", "Reset");
    Calls(phone, dial.FullName, hasThis: false);
    var note = Calls(dial, Local("PhoneClue", "ShowNumber").FullName, hasThis: false)[0];
    Calls(reset, Local("PhoneClue", "ClearNumber").FullName, hasThis: false);
    const string wanted = "System.String PhoneInteractable::WantedNumber";
    const string secret = "System.String PhoneInteractable::SecretNumber";
    Require(Calls(dial, Local("PhoneNumber", "Draw").FullName, hasThis: false)[0].Offset < note.Offset &&
        note.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S && note.Next.Next?.OpCode.Code == Code.Ldc_I4_0 &&
        note.Next.Next.Next?.OpCode.Code == Code.Ret &&
        dial.Body.Instructions.Any(i => i.Offset > note.Offset && i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { FullName: wanted }) &&
        reset.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { FullName: wanted }) &&
        !plugin.Types.SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { FullName: secret }),
        "Show the new note before replacing the wanted number, restore it on reset and preserve the secret number.");
    foreach (string number in new[] { wanted, secret })
        Require(Native("PhoneInteractable", "Update").Body.Instructions.Any(i => LoadsField(i, number) &&
            LoadsField(i.Previous?.Previous, "System.String PhoneInteractable::InputtedCode") &&
            i.Next?.Operand is MethodReference { Name: "op_Equality" }),
            $"Recheck native phone input comparison against {number}.");
    var colors = game.GetType("CableColor").Fields.Where(f => f.HasConstant).OrderBy(f => Convert.ToInt32(f.Constant));
    Require(colors.Select(f => $"{f.Name}={f.Constant}").SequenceEqual(new[] { "Red=0", "Blue=1", "Green=2", "Purple=3" }),
        "Recheck the four native cable colors.");
    var cut = Native("CutCableInteractable", "TryCutCableServerRpc");
    var check = Calls(cut, "System.Boolean ElectricalBox::IsCorrectCable(CableColor)")[0];
    Require(LoadsField(check.Previous, "CableColor CutCableInteractable::Cable") &&
        check.Offset < Calls(cut, "System.Void CutCableInteractable::BitThroughClientRpc(System.Boolean)")[0].Offset &&
        Native("CutCableInteractable", "BitThroughClientRpc").Body.Instructions.Any(i =>
            LoadsField(i, "UnityEngine.GameObject CutCableInteractable::BrokenCable")),
        "Native cutting must check the wire's own color and switch its broken geometry.");

    var duration = Native("PushableBottle", "get_InteractionTime");
    Require(duration.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld &&
        i.Operand is FieldReference { FullName: "System.Single GameDifficultySettings::PushBottleTime" }) &&
        Native("PushableBottle", "get_ResetOnStart").Body.Instructions.First().OpCode.Code == Code.Ldc_I4_0,
        "Bottle time must use the current difficulty and preserve progress across interactions.");
    Calls(Native("Interactable", "StartTimedInteractionServerRpc"), "System.Boolean Interactable::get_ResetOnStart()");
    Calls(Native("Interactable", "LateUpdate"), "System.Single Interactable::get_InteractionTime()", 2);
    Calls(Native("PushableBottle", "CompleteStatusInteraction"),
        "System.Void PushableBottle::PushBottleServerRpc(Unity.Netcode.NetworkBehaviourReference)");

    var submit = Calls(Native("SafeButtonInteractable", "CompleteInstantInteraction"),
        "System.Void SafeInteractable::AddToCodeServerRpc(Unity.Netcode.NetworkBehaviourReference,System.String)")[0];
    Require(LoadsField(submit.Previous, "System.String SafeButtonInteractable::Number"),
        "Safe input must still submit the native key digit.");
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
    var screen = Result("System.Void ScoreScreen::EnterScreen()", "HarmonyPostfix");
    var message = Result("System.Void GameScreen::ShowGameEndMessage(GameResult)", "HarmonyPostfix");
    var refresh = Result("System.Void ScoreScreen::Update()", "HarmonyTranspiler");
    // 局末横幅用 RPC 参数，记分榜每帧用同步结果。两处都只改原版副标题。
    foreach (var source in new[] { message, refresh })
    {
        var translated = Calls(source.Original, "System.String Extensions::TranslateEnum<GameResult>(T)", hasThis: false)[0];
        Require(LoadsField(translated.Previous?.Previous, $"TMPro.TextMeshProUGUI {source.Original.DeclaringType.Name}::GameEndSubtitle") &&
            translated.Previous?.OpCode.Code == (source == message ? Code.Ldarg_1 : Code.Ldloc_0) &&
            translated.Next?.Operand is MethodReference { FullName: "System.Void TMPro.TMP_Text::set_text(System.String)" },
            $"{source.Original.FullName}: expected the translated result to populate the subtitle.");
    }
    Calls(screen.Original, bonus.Original.FullName, 2);
    Require(bonus.Handler.Parameters.Any(p => p.Name == "hasBonus" && p.ParameterType.IsByReference),
        "The mole's bonus must be adjustable.");
    // 内鬼的行按「每份鼠成绩依次加一行」从末尾数出来。原版改了加行的次数或位置，就会挪错人。
    Calls(screen.Original, "ScoreRow ScoreBoard::AddRow()", 1);
    var addRow = screen.Original.DeclaringType.Module.GetType("ScoreBoard").Methods.Single(m => m.Name == "AddRow");
    Require(addRow.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "RowsParent" } &&
        i.Next?.Operand is MethodReference { Name: "SetParentClean" }),
        "Each score row must still be appended to the end of its table.");
    var won = Calls(bonus.Handler, "System.Boolean GameManager::IsRatWin(GameResult)", hasThis: false)[0];
    Require(won.Next?.OpCode.Code == Code.Ldc_I4_0 && won.Next.Next?.OpCode.Code == Code.Ceq &&
        won.Next.Next.Next?.OpCode.Code == Code.Stind_I1, "The mole's victory bonus must follow the chef.");

    var manager = victory.Original.DeclaringType;
    var end = manager.Methods.Single(m => m.Name == "EndGame");
    var state = Calls(end, "System.Void Unity.Netcode.NetworkVariable`1<GameState>::set_Value(!0)")[0];
    var result = Calls(end, "System.Void Unity.Netcode.NetworkVariable`1<GameResult>::set_Value(!0)")[0];
    var announce = Calls(end, "System.Void GameManager::SetToEndGameScreenClientRpc(GameResult)")[0];
    Require(state.Offset < result.Offset && result.Offset < announce.Offset,
        "Recheck when the mole identity is saved relative to GameEnd, the result and the end message.");
    Calls(((MethodReference)announce.Operand).Resolve(), message.Original.FullName);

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
    var visible = vision.Methods.Single(m => m.Name == "Visible");
    var mole = vision.Methods.Single(m => m.Name == "VisibleMole");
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
    Require(Calls(seen, CanLocate, hasThis: false)[0].Previous.OpCode.Code == Code.Ldc_I4_0,
        "A report must not reveal a rat inside a tube.");
    Calls(seen, visible.FullName);
    Calls(mole, visible.FullName);
    Calls(visible, clear.FullName, hasThis: false);
    Calls(visible, "System.Boolean HideInObjectHelper::VisibleToCamera(UnityEngine.Vector3)");
    Calls(visible, "System.Boolean RatLab.Advanced.MoleView::OnScreen(System.Single,System.Single,System.Single," +
        "System.Single,System.Single,System.Single,System.Single)", hasThis: false);
    Calls(clear, "System.Int32 UnityEngine.Physics::RaycastNonAlloc(UnityEngine.Vector3,UnityEngine.Vector3," +
        "UnityEngine.RaycastHit[],System.Single,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);

    var outline = plugin.GetType("RatLab.Advanced.ScoutVision").Methods.Single(m => m.Name == "ShowMole");
    var hud = plugin.GetType("RatLab.Advanced.NativeHud").Methods.Single(m => m.Name == "Draw");
    Calls(hud, outline.FullName, hasThis: false);
    Calls(outline, mole.FullName, hasThis: false);
    var scan = outline.DeclaringType.Methods.Single(m => m.Name == "Show");
    var draw = outline.DeclaringType.Methods.Single(m => m.Name == "Draw");
    var scouting = plugin.GetType("RatLab.Advanced.LocalView").Methods.Single(m => m.Name == "Scouting");
    Calls(scan, scouting.FullName, hasThis: false);
    // 侦察和离体共用遮罩。只有剪影通过复核，才能把鼠身交给任务标记。
    // NativeHud.Draw has one single-source ScoutVision.Show call. The old
    // contract counted the pre-RoleAPI duplicate path and became stale after
    // the Mole/Scout silhouette merge.
    var show = Calls(hud, scan.FullName, hasThis: false).Single();
    var objectives = hud.DeclaringType.Methods.Single(m => m.Name == "ShowObjectives");
    var pins = Calls(hud, objectives.FullName, 2, hasThis: false);
    Require(pins[0].Previous?.OpCode.Code == Code.Ldnull &&
        show.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        show.Next.Operand is Instruction skip && skip == pins[1].Previous &&
        show.Next.Next?.Next is { Operand: VariableDefinition viewer } store &&
        store.OpCode.Code is Code.Stloc or Code.Stloc_S && skip.Operand == viewer,
        "Only a successful scout silhouette may supply a viewer to the objective marker.");
    // 只有主动离体或具备死后还魂资格的幽灵可看见候选。按键时房主仍须复核距离和遮挡。
    MethodDefinition Projection(string name) => plugin.GetType("RatLab.Advanced.Projection").Methods.Single(m => m.Name == name);
    var access = Projection("CanSeeVessels");
    var available = Projection("CanInhabit");
    var vessels = outline.DeclaringType.Methods.Single(m => m.Name == "DrawVessels");
    Require(Calls(scan, access.FullName, hasThis: false)[0].Offset < Calls(scan, vessels.FullName, hasThis: false)[0].Offset &&
        Calls(vessels, available.FullName, hasThis: false)[0].Offset < Calls(vessels, draw.FullName, hasThis: false)[0].Offset,
        "Check projection ownership and recheck each vessel before drawing its silhouette.");
    Calls(access, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()", 2);
    Calls(access, Projection("CanReturnAfterDeath").FullName, hasThis: false);
    Calls(access, "System.Double Unity.Netcode.NetworkTime::get_Time()");
    Calls(available, "System.Boolean RatLab.Advanced.Puppet::IsShell(RatController)", hasThis: false);
    Calls(available, "System.Boolean RatController::get_IsHeldByChef()");
    Calls(available, "RatEnterable RatController::get_EnteredObject()");
    var destination = Projection("Destination");
    Calls(Projection("TryReturn"), destination.FullName, hasThis: false);
    Calls(destination, Projection("CanReturnAfterDeath").FullName, hasThis: false);
    var paths = Calls(destination, "System.Boolean RatLab.Advanced.RatStatus::ClearPath(PlayerController,RatController)", 2,
        hasThis: false);
    var candidate = Calls(destination, available.FullName, hasThis: false)[0];
    Require(paths[0].Offset < candidate.Offset && candidate.Offset < paths[1].Offset,
        "Prioritize the original body, then check eligible nearby vessels with a clear path.");
    Calls(draw, "System.Void UnityEngine.SkinnedMeshRenderer::BakeMesh(UnityEngine.Mesh,System.Boolean)");
    Calls(draw, "System.Void UnityEngine.Rendering.CommandBuffer::DrawMesh(UnityEngine.Mesh,UnityEngine.Matrix4x4," +
        "UnityEngine.Material,System.Int32,System.Int32)");
    Require(!draw.Body.Instructions.Any(i => i.Operand is MethodReference m &&
        m.Name is "set_forceRenderingOff" or "set_shadowCastingMode" or "set_enabled" or "set_sharedMaterials"),
        "The scout draws a private silhouette without changing the chef's world renderers.");

    var shepherd = plugin.GetType("RatLab.Advanced.Shepherd");
    var request = plugin.GetType("RatLab.Advanced.MoleRoleView").Methods.Single(m => m.Name == "OnPress");
    Calls(request, read.FullName, hasThis: false);
    var session = plugin.GetType("RatLab.Advanced.Session");
    var submit = session.Methods.Single(m => m.Name == "RequestReport");
    Calls(request, submit.FullName, hasThis: false);
    var host = plugin.GetType("RatLab.Advanced.Plugin").Methods.Single(m => m.Name == "RequestReport");
    foreach (var route in new[] { submit, session.Methods.Single(m => m.Name == "FromPlayer") })
        Calls(route, host.FullName, hasThis: false);
    var report = shepherd.Methods.Single(m => m.Name == "Report");
    var source = Calls(host, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    Require(source.Offset < Calls(host, report.FullName, hasThis: false)[0].Offset,
        "Resolve the sender's current body before checking the sighting.");
    var validate = Calls(report, create.FullName, hasThis: false)[0];
    var canFund = shepherd.Methods.Single(m => m.Name == "CanFundReport");
    var funds = Calls(report, canFund.FullName, hasThis: false)[0];
    var hungry = Calls(report, "System.Void RatLab.Advanced.MoleRole::ReportHungry()")[0];
    var threshold = Calls(canFund, "System.Boolean RatLab.Advanced.SwapRules::CanPay(System.Single,System.Single)",
        hasThis: false)[0];
    var spend = Calls(report, ChefSpend)[0];
    var debit = Calls(report, "System.Void Unity.Netcode.NetworkVariable`1<System.Single>::set_Value(!0)")[0];
    var filter = Calls(report, seen.FullName)[0];
    const string hunger = "Unity.Netcode.NetworkVariable`1<System.Single> RatController::HungerAmountVar";
    Require(validate.Offset < funds.Offset && funds.Offset < hungry.Offset && hungry.Offset < filter.Offset &&
        canFund.Body.Instructions.Any(i => LoadsField(i, hunger)) && threshold.Previous.Operand is .5f &&
        spend.Offset < debit.Offset && debit.Previous.OpCode.Code == Code.Sub && debit.Previous.Previous.Operand is .5f &&
        report.Body.Instructions.Any(i => i.Offset > spend.Offset && i.Offset < debit.Offset && LoadsField(i, hunger)),
        "Check the reporting mole's fullness before scanning and charge 50 percentage points once with the cooldown.");

    var empty = report.Body.Instructions.Single(i => i.Operand is MethodReference { Name: "get_Count" } &&
        i.Previous.Operand is FieldReference { Name: "Spotted" });
    var self = Calls(report, "UnityEngine.Vector3 UnityEngine.Transform::get_position()", 2)[1];
    Require(filter.Offset < empty.Offset && empty.Offset < self.Offset && self.Offset < spend.Offset &&
        empty.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && empty.Next.Operand is Instruction skipSelf &&
        skipSelf.Offset > self.Offset && skipSelf.Offset < spend.Offset &&
        report.Body.Instructions.Any(i => i.Offset > empty.Offset && i.Offset < spend.Offset &&
            i.Operand is MethodReference { Name: "get_NetworkObjectId" } && i.Previous.OpCode.Code == Code.Ldarg_0),
        "Add the reporting mole's own position only when no other rat was spotted.");
    var sends = Calls(report, "System.Void RatLab.Advanced.Session::Emit(RatLab.Advanced.Cast,System.Nullable`1<System.UInt64>)",
        count: 2, hasThis: false);
    var send = sends[0];
    var copy = sends[1];
    Require(debit.Offset < send.Offset && send.Offset < copy.Offset &&
        report.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Previous?.OpCode.Code == Code.Ldc_I4_8 &&
            i.Operand is FieldReference { FullName: "RatLab.Advanced.EffectKind RatLab.Advanced.Cast::Kind" }) &&
        send.Previous?.OpCode.Code == Code.Newobj && send.Previous.Previous?.OpCode.Code == Code.Ldsfld &&
        send.Previous.Previous.Operand is FieldReference { FullName: "System.UInt64 RatLab.Advanced.Shepherd::_chef" },
        "Send Echo only to the recruiting chef after charging the report.");
    Require(copy.Previous?.OpCode.Code == Code.Newobj &&
        copy.Previous.Previous?.Operand is MethodReference { FullName: "System.UInt64 RatLab.Advanced.Plugin::Seat(PlayerController)" } &&
        copy.Previous.Previous.Previous?.OpCode.Code == Code.Ldarg_0,
        "Send the matching position only to the reporting rat's seat.");
    var effects = plugin.GetType("RatLab.Advanced.FieldEffects").Methods.Single(m => m.Name == "Play");
    Calls(effects, "System.Void RatLab.Advanced.NativeHud::MoleMark(RatLab.Advanced.Cast)", hasThis: false);
}

static void CheckShepherdJump(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];
    Instruction Jump(MethodDefinition from, string name) =>
        Call(from, "ShepherdJump", name);
    static bool IfFalse(Instruction test, Instruction target) =>
        test.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && test.Next.Operand == target;
    const string heldRat = "RatController ChefController::get_HeldRat()";
    const string heldObject = "PickUpInteractable PlayerController::get_HeldObject()";
    var kinds = plugin.GetType("RatLab.Advanced.EffectKind").Fields;
    Require(kinds.Single(f => f.HasConstant && f.Constant is 16).Name == "ShepherdJump" &&
        plugin.GetType("RatLab.Advanced.ShepherdSwap") == null,
        "Event 16 now carries only a shepherd jump or its blocked response.");
    var report = Method("Shepherd", "Report");
    var close = Jump(report, "CloseWindow");
    var seen = Calls(report, Method("MoleVision", "Seen").FullName)[0];
    var mark = Jump(report, "Mark");
    Require(seen.Offset < close.Offset && close.Offset < mark.Offset && mark.Offset < Jump(report, "Open").Offset &&
        report.Body.Instructions.Any(i => i.Offset > seen.Offset && i.Offset < close.Offset &&
            i.Operand is MethodReference { FullName: "UnityEngine.Vector3 UnityEngine.Transform::get_position()" }),
        "Scan visible body snapshots before closing any previous window and opening the replacement.");
    // 抱鼠只走策反。空手和双向持有的道具均可申请跳转，房主与接收端共用这条判定。
    var begin = Method("Shepherd", "Begin");
    var request = Jump(begin, "Try");
    var recruit = Call(begin, "Shepherd", "CanRecruitHeld");
    Require(Calls(begin, heldRat)[0].Offset < request.Offset && request.Next?.OpCode.Code == Code.Ret &&
        request.Previous.Previous.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
        request.Previous.Previous.Operand == recruit.Previous,
        "Route a held rat to recruitment and never fall through to a jump.");
    var carry = Method("ShepherdJump", "CanCarry");
    var rat = Calls(carry, heldRat)[0];
    var held = Call(carry, "PropPickup", "Held");
    Require(Calls(carry, heldObject)[0].Offset < held.Offset &&
        rat.Next.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
        rat.Next.Next.Operand is Instruction { OpCode.Code: Code.Ldc_I4_0 } &&
        carry.Body.Instructions.Any(i => i.Offset > rat.Offset && i.Offset < held.Offset &&
            i.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Operand is Instruction { OpCode.Code: Code.Ldc_I4_1 }) &&
        held.Next.OpCode.Code == Code.Ret,
        "Reject a held rat, allow empty hands and require confirmed ownership for a carried item.");
    var ready = Method("ShepherdJump", "Ready");
    var eligible = Jump(ready, "CanCarry");
    Require(eligible.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
        eligible.Next.Next is { OpCode.Code: Code.Ldc_I4_0, Next.OpCode.Code: Code.Ret } &&
        eligible.Offset < Jump(ready, "Until").Offset && eligible.Offset < Jump(ready, "Revealing").Offset,
        "Require the same carrying rules before both host and owner readiness checks.");
    Jump(Method("Shepherd", "Receive"), "Observe");
    Jump(Method("FieldEffects", "Play"), "Apply");
    var attempt = Method("ShepherdJump", "Try");
    var landing = Method("ShepherdLanding", "Try");
    var choose = Calls(attempt, landing.FullName, hasThis: false)[0];
    var order = attempt.Body.Instructions.Single(i => i.Operand is MethodReference { Name: "Sort" });
    var compare = ((MethodReference)attempt.Body.Instructions.Single(i => i.OpCode.Code == Code.Ldftn).Operand).Resolve();
    Calls(compare, "System.Single UnityEngine.Vector3::get_sqrMagnitude()", 2);
    Calls(compare, "System.Int32 System.UInt64::CompareTo(System.UInt64)");
    var checkReady = Jump(attempt, "Ready");
    var busy = Call(attempt, "RatStatus", "Interacting");
    Require(checkReady.Offset < busy.Offset && busy.Offset < order.Offset &&
        IfFalse(checkReady, busy.Next.Next) &&
        busy.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        busy.Next.Next is { OpCode.Code: Code.Ldc_I4_0, Next.OpCode.Code: Code.Ret },
        "Check availability and interactions before selecting a landing.");
    Require(order.Offset < choose.Offset &&
        Calls(attempt, "UnityEngine.Vector3 UnityEngine.Transform::get_position()")[0].Offset < order.Offset &&
        choose.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S,
        "Order saved marks by current chef distance, break ties by body ID and skip unsafe landings.");
    Calls(landing, "System.Boolean UnityEngine.Physics::Linecast(UnityEngine.Vector3,UnityEngine.Vector3," +
        "UnityEngine.RaycastHit&,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    var fits = Method("ShepherdLanding", "Fits");
    Calls(landing, fits.FullName, hasThis: false);
    Calls(fits, "System.Int32 UnityEngine.Physics::OverlapCapsuleNonAlloc(UnityEngine.Vector3,UnityEngine.Vector3," +
        "System.Single,UnityEngine.Collider[],System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    foreach (string hazard in new[] { "DeathZone", "TeleportTube" })
        Calls(fits, $"!!0 UnityEngine.Component::GetComponentInParent<{hazard}>()");

    // 失败只发定向提示，保留窗口。成功只由厨师的拥有端移动，一并对齐两臂和视角。
    var send = Calls(attempt, Method("Session", "Emit").FullName, hasThis: false)[0];
    Require(send.Previous?.OpCode.Code == Code.Newobj &&
        send.Previous.Previous?.Operand is MethodReference { Name: "get_OwnerClientId" } &&
        send.Previous.Previous.Previous?.OpCode.Code == Code.Ldarg_0 &&
        attempt.Body.Instructions.Any(i => i.Operand is (sbyte)16 && i.Next?.Operand is FieldReference
        { FullName: "RatLab.Advanced.EffectKind RatLab.Advanced.Cast::Kind" }) &&
        attempt.Body.Instructions.Any(i => i.Offset < choose.Offset && i.Operand is -1f &&
            i.Next?.Operand is FieldReference { Name: "Yaw" }) &&
        attempt.Body.Instructions.Any(i => i.Offset > choose.Offset && i.OpCode.Code == Code.Rem &&
            i.Previous?.Operand is 360f && i.Next?.Operand is FieldReference { Name: "Yaw" }) &&
        attempt.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "Actor" } &&
            i.Previous.Operand is FieldReference { DeclaringType.Name: "Pair", Name: "ChefId" } &&
            i.Previous.Previous.Operand is FieldReference { DeclaringType.Name: "ShepherdJump", Name: "_pair" }) &&
        attempt.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "Start" } &&
            i.Previous.Operand is FieldReference { DeclaringType.Name: "ShepherdJump", Name: "_until" }),
        "Address the chef and preserve the original chef body and report deadline for both outcomes.");
    var valid = Method("Session", "ValidCast");
    Calls(Method("Session", "Emit"), valid.FullName, hasThis: false);
    Calls(FromHost(plugin, opening: false), valid.FullName, hasThis: false);
    var checks = valid.Body.Instructions;
    var blocked = checks.Single(i => i.Operand is -1f && i.Previous?.Operand is FieldReference { Name: "Yaw" });
    Require(checks.Any(i => i.Offset < blocked.Offset && i.Operand is FieldReference { Name: "Start" } &&
            i.Next?.Operand is 0d) &&
        checks.Any(i => i.Offset < blocked.Offset && i.Operand is MethodReference { Name: "ValidTime" }) &&
        checks.Any(i => i.Offset > blocked.Offset && i.Operand is 360f &&
            i.Next?.OpCode.Code is Code.Bge_Un or Code.Bge_Un_S or Code.Blt or Code.Blt_S) &&
        new[] { "X", "Y", "Z" }.All(axis => checks.Any(i => i.Offset > blocked.Offset &&
            i.Operand is FieldReference f && f.Name == axis && i.Next?.Operand is 0f)),
        "Validate a positive deadline and a facing below 360 degrees, or a blocked jump with zero coordinates.");
    var pending = attempt.Body.Instructions.Single(i => i.Operand is FieldReference { Name: "_pending" });
    var consumed = Jump(attempt, "CloseWindow");
    Require(pending.Offset < consumed.Offset && attempt.Body.Instructions.Any(i =>
        i.Offset > choose.Offset && i.Offset < pending.Offset && i.OpCode.Code is Code.Blt_Un or Code.Blt_Un_S &&
        i.Previous?.Operand is 0f && i.Previous.Previous.Operand is FieldReference { Name: "Yaw" } &&
        i.Operand is Instruction retry && retry.Offset > consumed.Offset),
        "A blocked landing must skip both approval and closing the window.");

    // 申请过期和换报点都不能撤回已经批准的传送。换人、死亡和重置则要一起撤回。
    static bool ClearsPending(Instruction i) => i.OpCode.Code == Code.Ldsflda &&
        i.Operand is FieldReference { Name: "_pending" } && i.Next.OpCode.Code == Code.Initobj;
    var tick = Method("ShepherdJump", "Tick");
    var reset = Method("ShepherdJump", "Close");
    var window = Method("ShepherdJump", "CloseWindow");
    var time = Calls(Method("ShepherdJump", "get_Current"), "System.Double Unity.Netcode.NetworkTime::get_Time()")[0];
    Require(time.Next.Operand is FieldReference { Name: "_until" } && time.Next.Next.OpCode.Code == Code.Clt &&
        IfFalse(Jump(tick, "get_Current"), Jump(tick, "CloseWindow")) &&
        !window.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "_pending" }) &&
        reset.Body.Instructions.Single(ClearsPending).Offset < Jump(reset, "CloseWindow").Offset,
        "Expire the report at its deadline. Only a full reset may also cancel the approved landing.");
    foreach (var source in new[] { report, attempt, tick, window })
        Calls(source, reset.FullName, 0, hasThis: false);
    var apply = Method("ShepherdJump", "Apply");
    var land = Method("ShepherdJump", "Land");
    Jump(attempt, "Land");
    var approved = Jump(apply, "Close");
    var recheck = Jump(apply, "CanCarry");
    var interacting = Call(apply, "RatStatus", "Interacting");
    var reveal = Jump(apply, "Revealing");
    Require(Calls(apply, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()")[0].Offset < approved.Offset &&
        approved.Offset < recheck.Offset && recheck.Offset < interacting.Offset &&
        IfFalse(recheck, interacting.Next.Next) &&
        interacting.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && interacting.Next.Next.OpCode.Code == Code.Ret &&
        new[] { "Actor", "Start", "Yaw" }.All(field => apply.Body.Instructions.Any(i =>
            i.Operand is FieldReference { DeclaringType.Name: "Cast" } f && f.Name == field)),
        "Consume an approved jump, but stop before movement and feedback if carrying or interaction changed.");
    Require(apply.Body.Instructions.Any(i => i.Offset < approved.Offset && i.OpCode.Code is Code.Blt_Un or Code.Blt_Un_S &&
            i.Previous.Operand is 0f && i.Operand == interacting.Next.Next.Next) &&
        interacting.Offset < reveal.Offset && reveal.Offset < Jump(apply, "Land").Offset &&
        reveal.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && reveal.Next.Next.OpCode.Code == Code.Ret,
        "A blocked response must skip closing the window and only reach feedback for a current report.");
    var move = Method("DuelView", "MoveChef");
    var teleport = Calls(land, move.FullName, hasThis: false)[0];
    var item = Calls(land, heldObject)[0];
    var confirm = Call(land, "PropPickup", "Held");
    var align = Calls(land, "System.Void PickUpInteractable::HardSetPosition()")[0];
    var feedback = Call(land, "NativeHud", "ShepherdJumped");
    Require(new[] { "X", "Y", "Z", "Yaw" }.All(field => land.Body.Instructions.Any(i => i.Offset < teleport.Offset &&
        i.Operand is FieldReference { DeclaringType.Name: "Cast" } f && f.Name == field)) &&
        land.Body.Instructions.Any(i => i.Offset < item.Offset && i.OpCode.Code is Code.Blt_Un or Code.Blt_Un_S &&
            i.Previous.Operand is 0f && i.Operand == align.Next) &&
        item.Offset < teleport.Offset && teleport.Offset < confirm.Offset && confirm.Offset < align.Offset &&
        IfFalse(confirm, align.Next) && align.Offset < feedback.Offset &&
        land.Body.Instructions.Any(i => i.Offset > align.Offset && i.Offset < feedback.Offset &&
            i.Operand is FieldReference { Name: "Yaw" } && i.Next.Operand is 0f),
        "On success realign only the still-held item after moving. A blocked jump gives feedback only.");

    // 厨师拥有端实际落地后才发截止时间。房主只为匹配的回执广播一次烟雾和音效。
    var receipt = Calls(land, Method("IRoleWire", "Send").FullName)[0];
    var positions = Calls(land, "UnityEngine.Vector3 UnityEngine.Transform::get_position()", 2);
    Require(positions[0].Offset < teleport.Offset && teleport.Offset < positions[1].Offset &&
        positions[1].Offset < receipt.Offset && receipt.Offset < confirm.Offset &&
        positions[0].Next.Next.Operand is MethodReference { DeclaringType.Name: "Vector3", Name: "op_Equality" } &&
        positions[1].Next.Next.Operand is MethodReference { DeclaringType.Name: "Vector3", Name: "op_Inequality" } &&
        receipt.Previous.Operand is GenericInstanceMethod { Name: "Pack" } pack &&
        pack.GenericArguments.Single().MetadataType == MetadataType.Double &&
        receipt.Previous.Previous.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "Start" },
        "Acknowledge the approved deadline only after the chef moved to the destination.");
    var arrival = Method("ShepherdJump", "Confirm");
    var receive = Method("ShepherdRole", "OnReceive");
    var confirmed = Jump(receive, "Confirm");
    var read = arrival.Body.Instructions.Single(i =>
        i.Operand is GenericInstanceMethod { DeclaringType.Name: "RoleSignal", Name: "Read" });
    var route = arrival.Body.Instructions.Single(i => i.Operand is FieldReference { Name: "Item3" } &&
        i.Previous.Operand is FieldReference { Name: "_pending" });
    var clear = arrival.Body.Instructions.Single(ClearsPending);
    Require(Calls(arrival, Method("ShepherdJump/Pair", "get_Valid").FullName)[0].Offset < read.Offset &&
        new[] { "get_OwnerId", "get_Player" }.All(name => arrival.Body.Instructions.Any(i => i.Offset < read.Offset &&
            i.Operand is MethodReference { DeclaringType.Name: "RoleSignal" } m && m.Name == name)) &&
        ((GenericInstanceMethod)read.Operand).GenericArguments.Single().MetadataType == MetadataType.Double &&
        read.Next.Operand is FieldReference { Name: "_pending" } && read.Next.Next.Operand is FieldReference { Name: "Item2" } &&
        read.Next.Next.Next.OpCode.FlowControl == FlowControl.Cond_Branch &&
        read.Offset < route.Offset && route.Offset < clear.Offset &&
        confirmed.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        receive.Body.Instructions.Any(i => i.Offset > confirmed.Offset &&
            i.Operand is GenericInstanceMethod { Name: "SignalAll" } signal &&
            signal.GenericArguments.Single().Name == "Route"),
        "Match the original pair, sender and deadline, then consume the receipt to broadcast the approved route once.");

    var target = Method("NativeHud", "TickShepherdTarget");
    var panel = Method("ShepherdView", "Status");
    Jump(Method("Shepherd", "CanJump"), "Ready");
    var hands = Calls(target, heldRat)[0];
    var canJump = Call(target, "Shepherd", "CanJump");
    Require(target.Body.Instructions.Any(i => i.Offset < canJump.Offset && i.Operand is ParameterDefinition { Name: "interacting" } &&
            i.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && i.Next.Operand is Instruction { OpCode.Code: Code.Ldc_I4_0 }) &&
        canJump.Offset < hands.Offset && hands.Offset < Call(target, "HudCueRules", "ShepherdCalloutKey").Offset &&
        panel.Body.Instructions.Any(i => i.Operand is MethodReference { FullName: heldRat } &&
            i.Next.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
            i.Next.Next.Operand is Instruction { Operand: "shepherd.jump-hands" } &&
            i.Next.Next.Next.Operand is "shepherd.jump-busy") &&
        !new[] { begin, carry, ready, attempt, apply, target, panel }.SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference { Name: "get_IsHoldingItem" }) &&
        !new[] { begin, ready, attempt, apply }.SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference { FullName: heldObject }),
        "Shepherd prompts and jump guards must distinguish a held rat from a legitimate pickup.");
    var methods = attempt.DeclaringType.Methods.Concat(landing.DeclaringType.Methods).Where(m => m.HasBody);
    Require(!methods.Append(target).Append(panel).SelectMany(m => m.Body.Instructions).Any(i =>
        i.Operand is FieldReference { Name: "HungerAmountVar" } or
            MethodReference { Name: "CanFundReport" or "CanFundJump" or "PayJump" }),
        "Only the report costs food. Jump attempts, prompts and receipts are independent of fullness.");
    Require(!methods.SelectMany(m => m.Body.Instructions).Any(i => i.Operand is MethodReference m && m.Name is
        "DropForMove" or "Drop" or "DropServerRpc" or "MoveRat" or "MoveToCageClientRpc" or "TeleportTo" or "set_position"),
        "Do not move or disarm the mole, or bypass the shared chef teleporter.");
    var native = Calls(move, "System.Void PlayerController::TeleportTo(UnityEngine.Vector3,UnityEngine.Quaternion)")[0];
    var visuals = Calls(move, "System.Void UnityEngine.Transform::SetPositionAndRotation(UnityEngine.Vector3,UnityEngine.Quaternion)")[0];
    var arms = Calls(move, Method("DuelView", "SnapArms").FullName, hasThis: false)[0];
    var camera = Calls(move, Method("DuelView", "SnapCamera").FullName, hasThis: false)[0];
    Require(native.Offset < visuals.Offset && visuals.Offset < arms.Offset && arms.Offset < camera.Offset &&
        new[] { "Visuals", "BodyTargetTransform", "CameraPositionTransform", "LeftArmTransform", "RightArmTransform" }
            .All(field => move.Body.Instructions.Any(i => i.Operand is FieldReference { DeclaringType.Name: "ChefController" } f &&
                f.Name == field)), "Keep chef movement, visuals, torso, both arms and camera aligned.");
    var positionArms = Method("DuelView", "SnapArms");
    var snap = move.DeclaringType.Methods.Single(m => m.Name.Contains("g__Snap|", StringComparison.Ordinal));
    Calls(positionArms, snap.FullName, 2, hasThis: false);
    Calls(snap, "System.Void UnityEngine.Rigidbody::set_position(UnityEngine.Vector3)");
    Calls(snap, "System.Void UnityEngine.Rigidbody::set_linearVelocity(UnityEngine.Vector3)");
    foreach (var component in new[] { move, snap, Method("DuelView", "SnapCamera") })
        Calls(component, Method("DuelView", "SnapNetwork").FullName, hasThis: false);
}

static void CheckRoleEffects(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);

    // 真鼠起点只广播一次，收件端负责生成和更新整组假身。
    var start = Method("FieldEffects", "TryDecoy");
    var ready = Calls(start, Method("DecoyGroup", "CanStart").FullName, hasThis: false)[0];
    var emit = Method("Session", "Emit").FullName;
    Require(ready.Offset < Calls(start, emit, hasThis: false)[0].Offset,
        "Check a valid decoy route before broadcasting the group.");
    foreach (string phase in new[] { "Play", "LateUpdate" })
        Calls(Method("FieldEffects", phase), Method("DecoyGroup", "Follow").FullName);

    var listen = Method("Listening", "Resolve");
    Calls(listen, Method("Listen", "Footstep").FullName, hasThis: false);
    Calls(listen, emit, hasThis: false);

    Calls(Method("NativeHud", "Draw"), Method("ScoutAlert", "Draw").FullName, hasThis: false);
    Calls(Method("ScoutAlert", "Draw"), Method("LocalView", "FullyHidden").FullName, hasThis: false);
}

static int LoadInt(Instruction load)
{
    int compact = (int)load.OpCode.Code - (int)Code.Ldc_I4_0;
    return load.OpCode.Code is Code.Ldc_I4 or Code.Ldc_I4_S ? Convert.ToInt32(load.Operand) :
        compact is >= 0 and <= 8 ? compact : -1;
}

static void CheckSkillBalance(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    static int Number(Instruction load) => LoadInt(load);
    // 取编译后的共享参数原始默认值与范围。
    var defaults = Method("Tuning", "get_Defaults").Body.Instructions;
    foreach (var (field, value) in new[]
    {
        ("ChefCd", 30), ("CageCd", 60)
    })
    {
        var load = defaults.Single(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference f && f.Name == field).Previous;
        Require(Number(load) == value, $"Expected {field} = {value} in the delivered shared defaults.");
    }
    var ranges = Method("SkillRanges", ".cctor").Body.Instructions;
    foreach (var (key, min, max, step) in new[]
    {
        ("ChefCd", 5, 120, 1), ("CageCd", 5, 180, 1)
    })
    {
        var ctor = ranges.Single(i => i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference f && f.Name == key).Previous;
        Require(ctor.OpCode.Code == Code.Newobj && Number(ctor.Previous) == step &&
            Number(ctor.Previous.Previous) == max && Number(ctor.Previous.Previous.Previous) == min,
            $"Check the range and step for {key} in the delivered settings.");
    }
    var report = Method("ShepherdRole", ".cctor").Body.Instructions.Single(i => i.OpCode.Code == Code.Stsfld &&
        i.Operand is FieldReference { Name: "ReportCd" }).Previous;
    Require(report.OpCode.Code == Code.Newobj && Argument(report, 0).Operand is "report-cd" &&
        Number(Argument(report, 1)) == 45, "Use a 45-second base for the mole's report cooldown.");
    var jobDraw = plugin.GetType("RatLab.Advanced.JobDraw");
    foreach (var (kind, pool) in new[] { ("Job", "Cards"), ("ChefStyle", "StyleRats") })
    {
        var enabled = jobDraw.Methods.Single(m => m.Name == "EnabledByDefault" && m.Parameters[0].ParameterType.Name == kind);
        Require(enabled.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldsfld && i.Operand is FieldReference f && f.Name == pool) &&
            enabled.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "ContainsKey" }) &&
            !enabled.Body.Instructions.Any(i => i.OpCode.FlowControl == FlowControl.Cond_Branch),
            $"Enable the entire registered {kind} pool by default.");
    }
    var begin = Method("Listen", "Begin");
    foreach (var (entry, timing, follow) in new[]
    {
        ("Begin", "TryBegin", Code.Ldc_I4_0), ("Follow", "TryFollow", Code.Ldc_I4_1)
    })
    {
        var attempt = Method("Listen", timing);
        Calls(Method("Listening", entry), attempt.FullName);
        Require(Calls(attempt, begin.FullName)[0].Previous.OpCode.Code == follow,
            $"Start the correct listen timer from Listening.{entry}.");
    }
    var advance = Method("Listen", "Advance");
    foreach (var (caller, field) in new[]
    {
        (begin, "Windup"), (begin, "FollowWindup"), (begin, "ScanSeconds"), (begin, "FollowWindow"),
        (advance, "ScanSeconds"), (advance, "RootSeconds"), (advance, "MarkerSeconds")
    })
        Require(caller.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld &&
                i.Operand is FieldReference { DeclaringType.Name: "ListenTimings" } f && f.Name == field),
            $"Read ListenTimings.{field} in Listen.{caller.Name}.");
    var again = Method("EchoChef", "OnAgain");
    Require(again.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldsfld &&
            i.Operand is FieldReference { DeclaringType.Name: "EchoChef", Name: "ExtraCooldown" }),
        "Add EchoChef.ExtraCooldown on a second strike.");

    // Bind 的 setter 后是显示倍率。按 setter 实际写入的字段核对。
    var bound = new HashSet<string>();
    foreach (var ctor in Method("SkillOptions", ".ctor").Body.Instructions.Where(i => i.OpCode.Code == Code.Newobj &&
        i.Operand is MethodReference { DeclaringType.FullName: "System.Action`1<System.Byte>" }))
    {
        var setter = ((MethodReference)ctor.Previous.Operand).Resolve();
        var write = setter.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { DeclaringType.FullName: "RatLab.Advanced.Tuning" });
        string key = ((FieldReference)write.Operand).Name;
        var limit = ctor.Previous.Previous.Previous;
        Require(limit.Operand is FieldReference { DeclaringType.Name: "SkillRanges" } range && range.Name == key &&
            limit.Previous?.Operand is FieldReference { DeclaringType.Name: "Tuning" } initial && initial.Name == key,
            $"Bind {key} to the matching default and range.");
        Require(bound.Add(key), $"Bind {key} only once.");
    }
    // Tuning 只保留仍有共享滑条的字段，不留已搬进职业类的占位字节。
    var tuningFields = plugin.GetType("RatLab.Advanced.Tuning").Fields.Where(f => !f.IsStatic).Select(f => f.Name).ToHashSet();
    Require(tuningFields.SetEquals(bound),
        $"Every Tuning field must have a matching SkillOptions slider: {string.Join(", ", tuningFields.Except(bound).Concat(bound.Except(tuningFields)))}.");
    // 每个数值行都把默认值交给设置板。漏传就看不出改过，也恢复不了。
    var row = Method("SkillOptions/Slider", "Draw").Body.Instructions.Single(i => i.Operand is MethodReference
    { DeclaringType.FullName: "RatLab.API.Panel", Name: "Step" });
    Require(row.Previous.Previous.Operand is FieldReference { Name: "_initial" } || row.Previous.Operand is FieldReference { Name: "_initial" },
        "Pass each default to the board so that it can show and undo a change.");
}

static void CheckHunt(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);

    // 原版交互、搬笼和复位先选目标。追猎只观察 Use 的起按，不能跳过原版处理。
    var prepare = RequireHook(patches, "System.Void PlayerController::PerformInteractions()", "HarmonyPrefix", "CloakGuard");
    var interact = Method("Hunt", "Interact");
    var offer = Calls(prepare.Handler, interact.FullName, hasThis: false)[0];
    Require(prepare.Handler.ReturnType.MetadataType == MetadataType.Void &&
        Calls(prepare.Handler, Method("CageMove", "OfferBody").FullName, hasThis: false)[0].Offset < offer.Offset &&
        Calls(prepare.Handler, Method("TrapSnare", "OfferCarryReset").FullName, hasThis: false)[0].Offset < offer.Offset,
        "Check the track only after the regular candidates and leave PerformInteractions in control.");
    var available = Method("LocalView", "CanInspectTrail");
    Calls(available, "System.Boolean ChefController::get_IsHoldingItem()");
    var current = Calls(available, "Interactable PlayerController::GetCurrentInteractable()")[0];
    var key = Calls(available, "InteractionKey Interactable::get_InteractionKey()")[0];
    Require(Convert.ToInt32(game.GetType("InteractionKey").Fields.Single(f => f.Name == "Use").Constant) == 0 &&
        available.Body.Instructions.Any(i => i.Offset > current.Offset && i.Offset < key.Offset &&
            LoadsField(i, "System.Collections.Generic.List`1<Interactable> PlayerController::PossibleInteractables")) &&
        key.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S && key.Next.Next?.OpCode.Code == Code.Ldc_I4_0,
        "An existing interaction or a native Use candidate must take precedence over analysis.");
    var use = Calls(interact, "System.Boolean InputController::GetInteractionStartTriggered(InteractionKey)")[0];
    Require(use.Previous?.OpCode.Code == Code.Ldc_I4_0 &&
        Calls(interact, Method("Hunt", "get_CanAnalyze").FullName, hasThis: false)[0].Offset < use.Offset &&
        Calls(interact, available.FullName, hasThis: false)[0].Offset < use.Offset,
        "Accept the bound Use action only for a previously offered track.");
    var press = Method("HunterView", "OnPress");
    Require(press.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "get_Active" }) &&
        !press.Body.Instructions.Any(i => i.Operand is MethodReference { DeclaringType.Name: "Hunt" }),
        "Sprint must respect an active hunt without analyzing a track.");

    var trail = Method("TrailView", "Draw");
    var ray = Calls(trail, "UnityEngine.Ray UnityEngine.Camera::ViewportPointToRay(UnityEngine.Vector3)")[0];
    var score = Calls(trail, Method("TrailRules", "AnalysisScore").FullName, hasThis: false)[0];
    var wall = Calls(trail, "System.Boolean UnityEngine.Physics::Linecast(UnityEngine.Vector3,UnityEngine.Vector3," +
        "UnityEngine.RaycastHit&,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false)[0];
    Require(ray.Offset < score.Offset && score.Offset < wall.Offset &&
        wall.Next?.OpCode.Code is Code.Brtrue or Code.Brtrue_S && wall.Next.Operand is Instruction skip &&
        trail.Body.Instructions.Any(i => i.Offset > wall.Offset && i.Offset < skip.Offset &&
            i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { Name: "_aimed" }),
        "An obstructed print must not be selected by the crosshair.");
    var draw = Method("Hunt", "Draw");
    Calls(draw, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()");
    var aim = Calls(draw, Method("TrailView", "get_Aimed").FullName, hasThis: false)[0];
    var recheck = Calls(draw, available.FullName, hasThis: false)[0];
    var detectable = Calls(draw, Method("HuntSource", "Detectable").FullName, hasThis: false)[0];
    var started = Calls(draw, Method("NativeHud", "AnalysisStarted").FullName, hasThis: false)[0];
    Require(aim.Offset < recheck.Offset && recheck.Offset < detectable.Offset && detectable.Offset < started.Offset,
        "Recheck aim, native interactions and the trail owner before committing an analysis.");
    var marker = Method("Hunt", "Report");
    var schedule = Method("TrailRules", "TryReport");
    Calls(marker, Method("Hunter", "get_ReportInterval").FullName, hasThis: false);
    Calls(marker, Method("Hunter", "get_MarkerSeconds").FullName, hasThis: false);
    Require(Calls(marker, schedule.FullName, hasThis: false)[0].Offset <
        Calls(marker, Method("NativeHud", "HuntMarker").FullName, hasThis: false)[0].Offset,
        "Schedule each hunter marker with the configured interval and expiry before drawing it.");
    var hint = Method("NativeHud", "DrawRole");
    Require(hint.Body.Instructions.Any(i => i.Operand is "Interact_Use") &&
        hint.Body.Instructions.Any(i => i.Operand is "hunter.analyze-action"), "Show the bound Use key for Analyze track.");
}

static void CheckHuntPressure(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // 开追猎时只缩短一次主冷却。伤势和追猎压力共用同一份实际冲刺支出。
    var use = Method("Hunter", "OnUse");
    var reduction = Call(use, "HuntRules", "CooldownReduction");
    var setWait = use.Body.Instructions.Single(i => i.Operand is MethodReference { Name: "set_Wait" });
    Require(Call(use, "Hunt", "Begin").Offset < reduction.Offset && reduction.Offset < setWait.Offset,
        "Apply the hunter's starting tier reduction once after beginning the hunt.");
    var tick = Method("Hunter", "OnTick");
    Require(Call(tick, "Hunt", "Tick").Offset < Call(tick, "Plugin", "Refresh").Offset,
        "Broadcast immediately when the live hunt count or deadline changes.");
    var sprint = Method("Hunt", "SpendSprint");
    var cost = Call(sprint, "HuntRules", "Spend");
    Require(new[] { "TrapMeters", "HuntTier", "HuntUntil" }.All(name => sprint.Body.Instructions.Any(i =>
        i.Offset < cost.Offset && i.Operand is FieldReference { DeclaringType.Name: "Frame" } field && field.Name == name)),
        "Combine injury and active hunt pressure before charging the native sprint expenditure.");
    Call(Method("Hunt", "Tick"), "Hunter", "get_PressurePerRat");
    Call(sprint, "Hunter", "get_PressurePerRat");
    Call(Method("Hunt", "Draw"), "HuntRules", "TrackSeconds");
    Call(Method("Hunt", "Boost"), "Hunter", "get_BaseSpeed");
    Call(Method("Hunt", "Boost"), "HuntRules", "Speed");

    // 开猎前的档位只发给追猎者本人，不能写入实时档位或登记耗饥对象。
    var write = Method("Hunt", "Write");
    var preview = Call(write, "Hunt", "Count");
    var tier = Call(write, "Hunt", "get_Tier");
    var timer = Calls(write, Method("Hunt", "get_Until").FullName, 2, hasThis: false)[1];
    var job = write.Body.Instructions.Single(i => i.Operand is FieldReference { Name: "Job" });
    var style = write.Body.Instructions.Single(i => i.Operand is FieldReference { Name: "Style" });
    Require(timer.Next.Operand is 0d && timer.Next.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S &&
        timer.Next.Next.Operand == tier && job.Next.OpCode.Code == Code.Ldc_I4_4 &&
        job.Next.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S && job.Next.Next.Operand == tier &&
        style.Next.OpCode.Code == Code.Ldc_I4_4 && style.Next.Next.OpCode.Code is Code.Beq or Code.Beq_S &&
        style.Next.Next.Operand == preview.Previous.Previous && preview.Previous.OpCode.Code == Code.Ldnull &&
        preview.Next.Operand is FieldReference { DeclaringType.Name: "Frame", Name: "HuntTier" } &&
        !write.Body.Instructions.Any(i => i.OpCode.Code == Code.Stsfld || i.Operand is MethodReference { Name: "set_Tier" }),
        "Only an idle Hunter chef may preview the live count, without starting hunger drain.");
    foreach (var method in new[] { Method("HuntSound", "Reset"), Method("LocalView", "Draw") })
    {
        var test = Call(method, "HuntRules", "Silent");
        Require(method.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "HuntUntil" } &&
            i.Next.Operand is 0d && i.Next.Next.OpCode.Code is Code.Ble_Un or Code.Ble_Un_S &&
            i.Offset < test.Offset && i.Next.Next.Operand is Instruction skip && skip.Offset > test.Offset),
            $"An idle tier cannot start the silence cue in {method.FullName}.");
    }

    var silent = Method("LocalView", "HunterSilenced");
    Require(Call(silent, "HuntRules", "Silent").Offset < Calls(silent, "System.Double Unity.Netcode.NetworkTime::get_Time()")[0].Offset &&
        silent.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "HuntUntil" }),
        "Limit hunter silence to the current chef's active server timer.");
    var sound = Method("BreathAudio", "AudioSilenced");
    Call(sound, "LocalView", "FullyHidden");
    Calls(sound, silent.FullName, hasThis: false);
    foreach (string route in new[] { "PlayFootstep", "CurrentSilenced" })
        Calls(Method("BreathAudio", route), sound.FullName, hasThis: false);
    foreach (string route in new[] { "ScareDistance", "SetThreat" })
        Call(Method("BreathAudio", route), "BreathAudio", "CurrentSilenced");
    var bell = Method("HuntSound", "Tick");
    Calls(Method("LocalView", "Draw"), bell.FullName, hasThis: false);
    Require(Calls(bell, silent.FullName, hasThis: false)[0].Offset <
        Calls(bell, "System.Void Extensions::Play(FMODUnity.EventReference,UnityEngine.Vector3)", hasThis: false)[0].Offset &&
        !bell.Body.Instructions.Any(i => i.Operand is MethodReference { DeclaringType.Name: "BellInteractable" }),
        "Play the hunter's cue without interacting with the task bell.");
}

static void CheckChefChoice(ModuleDefinition plugin)
{
    var styles = plugin.GetType("RatLab.Advanced.ChefStyle").Fields;
    Require(styles.Single(f => f.Name == "Hunter").Constant is 4 && styles.Single(f => f.Name == "None").Constant is 5 &&
        styles.Single(f => f.Name == "Gunslinger").Constant is 6 && styles.Single(f => f.Name == "Exile").Constant is 7 &&
        styles.Single(f => f.Name == "Gambler").Constant is 8 && styles.Count(f => f.IsLiteral) == 9 &&
        plugin.GetType("RatLab.Advanced.EffectKind").Fields.Single(f => f.Name == "ChefChoice").Constant is 15,
        "Opening offers use event 15. Keep the existing style codes and use 8 for Gambler.");
    var entry = plugin.GetType("RatLab.Advanced.Plugin");
    var request = entry.Methods.Single(m => m.Name == "RequestChoice");
    var session = plugin.GetType("RatLab.Advanced.Session");
    foreach (var route in new[] { "RequestChoice", "FromPlayer" })
        Calls(session.Methods.Single(m => m.Name == route), request.FullName, hasThis: false);
    var actor = Calls(request, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    var skills = plugin.GetType("RatLab.Advanced.ChefSkills");
    var choose = skills.Methods.Single(m => m.Name == "Choose");
    Require(actor.Offset < Calls(request, choose.FullName, hasThis: false)[0].Offset,
        "Resolve the requesting chef on the host before committing the choice.");
    var choice = plugin.GetType("RatLab.Advanced.ChefChoice");
    var select = choice.Methods.Single(m => m.Name == "Select");
    var offer = Calls(select, "System.Void RatLab.Advanced.Session::Emit(RatLab.Advanced.Cast,System.Nullable`1<System.UInt64>)",
        hasThis: false)[0];
    Require(offer.Previous?.OpCode.Code == Code.Newobj && offer.Previous.Previous?.Operand is MethodReference
    { Name: "get_OwnerClientId" }, "Only the current chef may receive the opening offer.");
    var effects = plugin.GetType("RatLab.Advanced.FieldEffects");
    Calls(effects.Methods.Single(m => m.Name == "Play"), choice.Methods.Single(m => m.Name == "Receive").FullName,
        hasThis: false);
    var hud = plugin.GetType("RatLab.Advanced.ChefChoiceHud");
    Calls(plugin.GetType("RatLab.Advanced.NativeHud").Methods.Single(m => m.Name == "Draw"),
        hud.Methods.Single(m => m.Name == "Draw").FullName, hasThis: false);
}

static bool ReadsSaved(Instruction store, Instruction load) => (store.OpCode.Code, load.OpCode.Code) switch
{
    (Code.Stloc_0, Code.Ldloc_0) or (Code.Stloc_1, Code.Ldloc_1) or
    (Code.Stloc_2, Code.Ldloc_2) or (Code.Stloc_3, Code.Ldloc_3) => true,
    (Code.Stloc or Code.Stloc_S, Code.Ldloc or Code.Ldloc_S) => store.Operand == load.Operand,
    _ => false
};

// 从调用处往回数，找到第 index 个实参开始求值的那条指令。实例方法的第 0 个是 this。
static Instruction Argument(Instruction call, int index)
{
    static int Pops(Instruction i) => i.OpCode.StackBehaviourPop switch
    {
        StackBehaviour.Pop0 => 0,
        StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref => 1,
        StackBehaviour.Varpop when i.Operand is MethodReference m =>
            m.Parameters.Count + (m.HasThis && i.OpCode.Code != Code.Newobj ? 1 : 0),
        StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8 or
            StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref => 3,
        _ => 2
    };
    static int Pushes(Instruction i) => i.OpCode.StackBehaviourPush switch
    {
        StackBehaviour.Push0 => 0,
        StackBehaviour.Push1_push1 => 2,
        StackBehaviour.Varpush => i.Operand is MethodReference { ReturnType.MetadataType: MetadataType.Void } ? 0 : 1,
        _ => 1
    };
    int missing = Pops(call);
    var start = call;
    while (missing > index)
    {
        start = start.Previous;
        missing += Pops(start) - Pushes(start);
    }
    return start;
}

// switch 的每个编号各走哪一段。连着的编号编成跳转表，零散的编成逐个相等比较，两种都收。
static Dictionary<int, Instruction[]> Cases(MethodDefinition method, Func<Instruction, bool> selector)
{
    var starts = new Dictionary<int, Instruction>();
    foreach (var i in method.Body.Instructions)
        if (i.OpCode.Code is Code.Beq or Code.Beq_S && selector(i.Previous.Previous))
            starts.Add(LoadInt(i.Previous), (Instruction)i.Operand);
        // 编号很少时，最后一个改成不相等就跳走，接着往下就是它那一段。
        else if (i.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S && selector(i.Previous.Previous))
            starts.Add(LoadInt(i.Previous), i.Next);
        else if (i.Operand is Instruction[] table)
        {
            bool shifted = i.Previous.OpCode.Code == Code.Sub;
            if (!selector(shifted ? i.Previous.Previous.Previous : i.Previous))
                continue;
            for (int n = 0; n < table.Length; n++)
                // 表里空着的编号和默认分支一样，直接返回。
                if (table[n].OpCode.Code != Code.Ret)
                    starts.Add((shifted ? LoadInt(i.Previous.Previous) : 0) + n, table[n]);
        }
    var heads = starts.Values.ToHashSet();
    return starts.ToDictionary(s => s.Key, s => method.Body.Instructions.SkipWhile(i => i != s.Value)
        .TakeWhile(i => i == s.Value || !heads.Contains(i)).ToArray());
}

// 客机收房主消息的两个重载。带局次编号的那个还管进局，另一个只在对局中用。
static MethodDefinition FromHost(ModuleDefinition plugin, bool opening) =>
    plugin.GetType("RatLab.Advanced.Session").Methods.Single(m => m.Name == "FromHost" &&
        opening == (m.Parameters[0].ParameterType.MetadataType == MetadataType.UInt32));

// 长度不再区分消息。写错种类、发错方向或两端读写顺序不同，编译都能过，所以把每种消息的两端逐项对上。
static void CheckMessages(ModuleDefinition plugin)
{
    var session = plugin.GetType("RatLab.Advanced.Session");
    MethodDefinition Method(string name) => session.Methods.Single(m => m.Name == name);
    var codes = plugin.GetType("RatLab.Advanced.Message").Fields.Where(f => f.HasConstant).ToArray();
    Require(codes.All(f => f.Constant is byte) && codes.Select(f => f.Constant).Distinct().Count() == codes.Length,
        "Each Message needs its own one-byte code.");
    var names = codes.ToDictionary(f => (int)(byte)f.Constant, f => f.Name);
    Require(names.GetValueOrDefault(22) == "Kick" && names.GetValueOrDefault(23) == "KickCounts" &&
        names.GetValueOrDefault(24) == "Kitchen" && names.GetValueOrDefault(25) == "SabotageSound",
        "Expected Kick, KickCounts, Kitchen and SabotageSound as messages 22 through 25.");

    // 正文依次写了或读了哪些类型。Rest 和 ReadNumbers 接着读同一个包，要展开算。
    static IEnumerable<string> Items(IEnumerable<Instruction> code) => code.Select(i => i.Operand).OfType<MethodReference>()
        .SelectMany(call => call.Name switch
        {
            "WriteValueSafe" or "ReadValueSafe" => new[] { ((GenericInstanceMethod)call).GenericArguments.Single().FullName },
            "WriteByteSafe" or "ReadByteSafe" => new[] { "System.Byte" },
            "WriteBytesSafe" or "ReadBytesSafe" => new[] { "System.Byte[]" },
            _ when call.DeclaringType.Name == "Session" && call.Parameters.Any(p => p.ParameterType.Name == "FastBufferReader") =>
                Items(call.Resolve().Body.Instructions),
            _ => Enumerable.Empty<string>()
        });
    static string Body(IEnumerable<Instruction> code) => string.Join(", ", Items(code));
    static bool ToHost(Instruction recipient) => LoadInt(recipient) == 0 && recipient.Next.OpCode.Code == Code.Conv_I8;

    var sent = new HashSet<(int Kind, bool ToHost, string Body)>();
    var methods = session.NestedTypes.Prepend(session).SelectMany(t => t.Methods).Where(m => m.HasBody).ToArray();
    static IEnumerable<Instruction> Own(MethodDefinition method, params string[] called) => method.Body.Instructions
        .Where(i => i.Operand is MethodReference { DeclaringType.Name: "Session" or "RoleWire" } m && called.Contains(m.Name));
    var packer = Method("Packet");
    var sender = Method("SendPacket");
    foreach (var method in methods.Where(m => m != sender))
    {
        foreach (var call in Own(method, "SendPacket"))
            sent.Add((LoadInt(Argument(call, 1)), ToHost(Argument(call, 0)),
                ((GenericInstanceMethod)call.Operand).GenericArguments.Single().FullName));
        foreach (var call in Own(method, "Packet"))
        {
            // 先拼好包再交给别人发的，去调用它的地方找收件人。
            var posts = (method.ReturnType.Name == "FastBufferWriter" ? methods.Where(m => Own(m, method.Name).Any()) : new[] { method })
                .SelectMany(m => Own(m, "Post", "PostAll")).ToArray();
            Require(posts.Length > 0, $"{method.FullName} builds a message without sending it.");
            foreach (var exit in posts)
                sent.Add((LoadInt(Argument(call, 0)), ((MethodReference)exit.Operand).Name == "Post" && ToHost(Argument(exit, 0)),
                    Body(method.Body.Instructions.SkipWhile(i => i != call))));
        }
    }
    var read = session.Methods.Where(m => m.Name is "FromPlayer" or "FromHost").SelectMany(m => Cases(m, i =>
        {
            int slot = i.OpCode.Code switch
            {
                Code.Ldarg_0 => 0,
                Code.Ldarg_1 => 1,
                Code.Ldarg_2 => 2,
                _ => -1
            };
            return slot >= 0 && m.Parameters[slot].ParameterType.Name == "Message";
        }).Select(c => (Kind: c.Key, ToHost: m.Name == "FromPlayer", Body: Body(c.Value)))).ToArray();
    string Show(IEnumerable<(int Kind, bool ToHost, string Body)> messages) => string.Join("; ", messages.Select(m =>
        $"{names.GetValueOrDefault(m.Kind, m.Kind.ToString())} to {(m.ToHost ? "the host" : "clients")} [{m.Body}]"));
    Require(sent.SetEquals(read), $"Read every message exactly as it is written. Only sent: {Show(sent.Except(read))}. " +
        $"Only read: {Show(read.Except(sent))}.");
    Require(names.GetValueOrDefault(20) == "Paper" && sent.Contains((20, true, "RatLab.Advanced.PaperRequest")) &&
        sent.Contains((20, false, "")), "Paper carries the actor to the host and no payload back to clients.");
    Require(sent.Contains((25, false, "System.UInt64")) && !sent.Any(m => m.Kind == 25 && m.ToHost),
        "Only the host may broadcast the station ID for the sabotage sound.");
    Require(read.Select(m => (m.Kind, m.ToHost)).Distinct().Count() == read.Length &&
        names.Keys.ToHashSet().SetEquals(read.Select(m => m.Kind)), "Handle every Message once on each side that receives it.");
    // 各入口只发自己那一种。按键和职业数据走 IRoleWire，由 CheckPresses 核对。
    foreach (var (route, kind) in new[]
    {
        ("Send", "State"), ("SendTasks", "Tasks"), ("Emit", "Effect"), ("SendGamble", "Gamble"), ("SendTarot", "Card"),
        ("RequestChoice", "Choice"), ("RequestReport", "Report"), ("RequestExile", "Exile"), ("ReadyGamble", "Ready"),
        ("RequestCare", "Care"), ("RequestSnare", "Snare"), ("RequestCage", "Cage"), ("RequestPaper", "Paper"),
        ("PaperPulled", "Paper"), ("ReportSight", "Sight"), ("RelaySight", "Sight"),
        ("RequestKick", "Kick"), ("SendKickCounts", "KickCounts"), ("RequestKitchen", "Kitchen"),
        ("SabotageSound", "SabotageSound")
    })
    {
        var calls = Own(Method(route), "SendPacket", "Packet").ToArray();
        Require(calls.Length > 0 && calls.All(i => names[LoadInt(Argument(i, ((MethodReference)i.Operand).Name == "Packet" ? 0 : 1))] == kind),
            $"Session.{route} must send {kind}.");
    }

    // 包头固定是局次编号和种类。HeadBytes 少算一个字节，写正文时就会越界抛错。
    var handle = Method("Handle");
    var dispatch = Calls(handle, Method("FromPlayer").FullName, hasThis: false)[0];
    Require(Body(packer.Body.Instructions) == "System.UInt32, System.Byte" &&
        Body(handle.Body.Instructions.TakeWhile(i => i != dispatch)) == Body(packer.Body.Instructions) &&
        session.Fields.Single(f => f.Name == "HeadBytes").Constant is sizeof(uint) + sizeof(byte),
        "Start every message with its epoch and one kind byte.");
    foreach (bool opening in new[] { true, false })
        Calls(handle, FromHost(plugin, opening).FullName, hasThis: false);

    // 加载时先到的消息留到进局后按原来的顺序补处理，新来的排在它们后面。
    var receive = Method("Receive");
    var replay = Method("HandleEarly");
    Calls(replay, handle.FullName, hasThis: false);
    Calls(Method("Poll"), replay.FullName, hasThis: false);
    Require(Method("Poll").Body.Instructions.Any(i => i.OpCode.Code == Code.Ldftn && i.Operand == receive) &&
        Calls(receive, replay.FullName, hasThis: false)[0].Offset < Calls(receive, handle.FullName, hasThis: false)[0].Offset,
        "Handle early messages before the one that just arrived.");

    // 发送只有两个出口，都走同一条可靠有序通道。只有数值可能超过单包上限，才用分片。
    const string deliver = "System.Void Unity.Netcode.CustomMessagingManager::SendNamedMessage(System.String," +
        "System.UInt64,Unity.Netcode.FastBufferWriter,Unity.Netcode.NetworkDelivery)";
    var post = Method("Post");
    var postAll = Method("PostAll");
    var one = Calls(post, deliver)[0];
    var all = Calls(postAll, deliver)[0];
    Require(Argument(one, 2).OpCode.Code == Code.Ldarg_0 && LoadInt(Argument(one, 4)) == 3 &&
        Argument(all, 4).OpCode.Code == Code.Ldarg_1 && methods.SelectMany(m => Own(m, "PostAll"), (m, call) => (m, call))
            .All(p => LoadInt(Argument(p.call, 1)) == (p.m.Name == "Numbers" ? 4 : 3)),
        "Unicast to the intended recipient and keep every message reliable and in order.");
    var channels = plugin.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
        .Where(i => i.Operand is MethodReference { DeclaringType.Name: "CustomMessagingManager" }).ToArray();
    const string messaging = "System.Void Unity.Netcode.CustomMessagingManager::";
    Calls(Method("Poll"), messaging + "RegisterNamedMessageHandler(System.String," +
        "Unity.Netcode.CustomMessagingManager/HandleNamedMessageDelegate)");
    Calls(Method("Close"), messaging + "UnregisterNamedMessageHandler(System.String)");
    Require(channels.Length == 4 &&
        channels.All(i => Argument(i, 1).Operand as string == AdvancedChannel),
        "Register, send and unregister on the versioned match channel only.");
    var build = Calls(sender, packer.FullName, hasThis: false)[0];
    var payload = Calls(sender, "System.Void Unity.Netcode.FastBufferWriter::WriteValueSafe<T>" +
        "(!!0&,Unity.Netcode.FastBufferWriter/ForStructs)")[0];
    var leave = Calls(sender, post.FullName, hasThis: false)[0];
    Require(build.Offset < payload.Offset && payload.Offset < leave.Offset && Argument(build, 0).OpCode.Code == Code.Ldarg_1 &&
        Argument(leave, 0).OpCode.Code == Code.Ldarg_0, "Pass the kind and recipient through SendPacket unchanged.");

    CheckLayouts(plugin, sent.SelectMany(m => m.Body.Split(", ")).Where(n => n.StartsWith("RatLab.", StringComparison.Ordinal)));
}

// 正文结构按内存原样收发。逐个核对字段的先后、类型和枚举宽度，再要求紧排，长度和偏移随之确定，不另写数字。
static void CheckLayouts(ModuleDefinition plugin, IEnumerable<string> messages)
{
    var layouts = new Dictionary<string, string>
    {
        ["StateMessage"] = "UInt64 Role,Frame Frame",
        // 中间夹着几个单字节字段，漏掉 Pack = 1 后面会整体错位。
        ["Frame"] = "UInt64 Actor,Double BoostUntil,Phase:Int32 Phase,Job:Int32 Job,Single EscapeLock,Single Wait,Single GripLock," +
            "Single Cooldown,Cue:Int32 Cue,Int32 Sequence,Single X,Single Y,Single Z,Double CueUntil,UInt64 WispActorPlusOne," +
            "Single Energy,ChefStyle:Int32 Style,Int32 Layout," +
            "Int32 Struggle,Single MoveWait,Int32 CageSite,UInt64 CloakActor,Double CloakAt,CloakPhase:Byte Cloak," +
            "Int32 TaskProgress,Double RotationAt,Byte CarryBoost,UInt64 PuppetActor,UInt64 PuppetShell,Double GoalLockUntil," +
            "UInt64 MoleOwnerPlusOne,Double HuntUntil,Byte HuntTier,Single TrapMeters,TaskFeatures:UInt16 Features,DuelState Duel," +
            "ExileState Exile,Double GunRecallUntil,Byte CageMultiplier",
        ["DuelState"] = "DuelPhase:Byte Phase,UInt64 Chef,UInt64 Rat,UInt64 Gun,Double Until,Single ChefX,Single ChefY," +
            "Single ChefZ,Single ChefYaw,Single RatX,Single RatY,Single RatZ,Single RatYaw,Byte Ammo",
        ["ExileState"] = "ExileKind:Byte Kind,UInt32 Seed,UInt64 Chef,UInt64 Rat,Double Until,Single RatX,Single RatY," +
            "Single RatZ,Single RatYaw",
        // 纯任务包没有职业字段。幽影、召回和饥饿倍率的还原值由双端探针核对。
        ["TaskFrame"] = "Phase:Int32 Phase,UInt64 Actor,Int32 Layout,Int32 TaskProgress,Double GoalLockUntil,TaskFeatures:UInt16 Features",
        ["Cast"] = "EffectKind:Int32 Kind,UInt64 Actor,Double Start,Single X,Single Y,Single Z,Single Yaw",
        ["GambleNotice"] = "UInt32 Turn,Double Until,UInt64 Actor,GambleSide:Byte Side,Byte Bowl,GambleResult:Int32 Result," +
            "UInt64 Left,UInt64 Middle,UInt64 Right",
        ["TarotResult"] = "UInt64 Caster,UInt64 Target,Double Until,TarotCard:Byte Card,TarotCard:Byte Reveal,UInt64 Partner,SByte ShareDelta",
        ["PressMessage"] = "UInt64 Role,Double At,Single X,Single Y,Single Z,Single Dx,Single Dy,Single Dz,UInt64 TargetPlusOne",
        ["DuelRequest"] = "UInt64 Target,Single X,Single Y,Single Z,Single Dx,Single Dy,Single Dz,Byte Shot,Double Until",
        ["MoleView"] = "UInt64 Actor,Single Yaw,Single Pitch,Single Distance,Single Fov,Single Aspect",
        ["ExileReport"] = "UInt64 Rat,Double Until,ExileEvent:Byte Event,Byte Misses",
        ["GambleReady"] = "UInt32 Turn,UInt64 Actor",
        ["CareRequest"] = "UInt64 Actor,UInt64 Target,Double Start,Byte Action,Byte Detail",
        ["SnareRequest"] = "UInt64 Actor,UInt32 Turn,Byte Direction",
        ["CageReport"] = "UInt64 Actor,UInt64 Door,Byte Result",
        ["KitchenRequest"] = "Byte Action,UInt64 Actor,UInt64 Target,UInt64 Held",
        ["PaperRequest"] = "UInt64 Actor",
        ["KickRequest"] = "Byte Previous,UInt64 Target,Single X,Single Y,Single Z",
        ["KickCounts"] = "Byte Bell,Byte Computer,Byte Paper",
        ["ScoutSignal"] = "UInt64 Chef,UInt64 Rat,Double SampledAt,Byte Seen"
    };
    // 数值全是单字节，先后由 CheckTuning 对着设置核对。
    var seen = new HashSet<string> { "Tuning" };
    string Name(TypeReference type)
    {
        if (type.IsPrimitive)
            return type.Name;
        var definition = type.Resolve();
        if (definition.IsEnum)
            return $"{type.Name}:{definition.Fields.Single(f => !f.IsStatic).FieldType.Name}";
        Visit(definition);
        return type.Name;
    }
    void Visit(TypeDefinition type)
    {
        Require(type.IsNotPublic && type.IsValueType && type.IsSequentialLayout && type.PackingSize == 1 && type.ClassSize <= 0,
            $"Unexpected wire type: {type.FullName}");
        if (!seen.Add(type.Name))
            return;
        string fields = string.Join(",", type.Fields.Where(f => !f.IsStatic).Select(f => $"{Name(f.FieldType)} {f.Name}"));
        Require(layouts.TryGetValue(type.Name, out var expected) && fields == expected,
            $"Recheck the wire order of {type.Name}: {fields}");
    }
    foreach (string message in messages)
    {
        var type = plugin.GetType(message);
        Require(type.Interfaces.Any(i => i.InterfaceType.FullName == "Unity.Netcode.INetworkSerializeByMemcpy"),
            $"{message} must be copied byte for byte.");
        Visit(type);
    }
    // 决斗里的每一枪装在 Send 的数据里，不直接当正文。
    Visit(plugin.GetType("RatLab.Advanced.DuelRequest"));
    Require(layouts.Keys.All(seen.Contains), "Drop the layout of a struct that is no longer sent: " +
        string.Join(", ", layouts.Keys.Where(n => !seen.Contains(n))));
}

static void CheckTuning(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);

    var tuning = plugin.GetType("RatLab.Advanced.Tuning");
    Require(plugin.GetType("RatLab.Advanced.Session").Fields.Any(f => f.Name == "Channel" && f.Constant is AdvancedChannel),
        $"Recheck the match channel {AdvancedChannel}.");
    // 和便携测试独立核对共享参数的线上顺序与实际读者。
    var cooldown = plugin.GetType("RatLab.Advanced.ChefCooldown");
    var expected = new (string Field, MethodDefinition Reader)[]
    {
        ("ChefCd", cooldown.Methods.Single(m => m.Name == ".ctor" && m.Parameters.Count == 1)),
        ("CageCd", Method("CageMove", "TryMove"))
    };
    var fields = tuning.Fields.Where(f => !f.IsStatic).ToArray();
    Require(fields.All(f => f.FieldType.MetadataType == MetadataType.Byte) &&
        fields.Select(f => f.Name).SequenceEqual(expected.Select(e => e.Field)),
        "Tuning must contain only the two shared single-byte chef settings in wire order.");
    var valid = Method("SkillRanges", "Valid");
    foreach (var field in fields)
        Require(valid.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld && i.Operand is FieldReference item &&
            item.FullName == field.FullName && i.Previous.Previous?.Operand is FieldReference { DeclaringType.Name: "SkillRanges" } range &&
            range.Name == field.Name && i.Next?.Operand is MethodReference { DeclaringType.Name: "SkillRange", Name: "Contains" }),
            $"Validate {field.Name} against its matching setting range.");
    const string current = "RatLab.Advanced.Tuning RatLab.Advanced.Tuning::Current";
    foreach (var (field, method) in expected)
    {
        Require(method.Body.Instructions.Any(i => i.OpCode.Code is Code.Ldsfld or Code.Ldsflda &&
                i.Operand is FieldReference { FullName: current }) &&
            method.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld &&
                i.Operand is FieldReference { DeclaringType.Name: "Tuning" } f && f.Name == field),
            $"Use this round's {field} in {method.DeclaringType.Name}.{method.Name}.");
    }
    // 牧羊人的报点基准单独设置，和其他流派一样按开局鼠数缩放。
    var report = Method("Shepherd", "Start");
    var clock = report.Body.Instructions.Single(i => i.OpCode.Code == Code.Newobj &&
        i.Operand is MethodReference { FullName: "System.Void RatLab.Advanced.ChefCooldown::.ctor(System.Int32,System.Int32)" });
    var duration = Calls(Method("Jobs", "StateFor"), Method("Shepherd", "get_ReportDuration").FullName, hasThis: false)[0];
    Require(report.Body.Instructions.Any(i => i.Offset < clock.Offset &&
            i.Operand is FieldReference { DeclaringType.Name: "ShepherdRole", Name: "ReportCd" } &&
            i.Next.Operand is MethodReference { DeclaringType.Name: "RoleSheet", Name: "Of" }) &&
        clock.Next.Operand is FieldReference { Name: "_report" } &&
        duration.Next.Operand is FieldReference { DeclaringType.Name: "Frame", Name: "Cooldown" },
        "Use the shepherd's own report cooldown and send its full duration to the mole.");
    var host = Calls(Method("Plugin", "StartMatch"), Method("HostOptions", "get_Skills").FullName)[0];
    var writer = plugin.GetType("RatLab.Advanced.Session").NestedTypes.Single(t => t.Name == "RoleWire")
        .Methods.Single(m => m.Name == "Numbers");
    Require(host.Next?.OpCode.Code == Code.Stsfld && host.Next.Operand is FieldReference { FullName: current } &&
        Argument(Calls(writer, "System.Void Unity.Netcode.FastBufferWriter::WriteValueSafe<RatLab.Advanced.Tuning>" +
            "(!!0&,Unity.Netcode.FastBufferWriter/ForStructs)")[0], 1).Operand is FieldReference { FullName: current },
        "Capture the host's settings at match start and send them as the round's numbers.");
    // 数值每局只发一次，漏发的客机永远进不了局。先发全员的首份状态，再按局次编号补这一次。
    var broadcast = Method("Plugin", "Broadcast");
    var launch = Method("RoleRuntime", "Launch");
    var once = Calls(broadcast, launch.FullName, hasThis: false).Single();
    Require(plugin.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions, (m, i) => (m, i))
        .Single(x => x.i.Operand is MethodReference { DeclaringType.Name: "IRoleWire", Name: "Numbers" }).m == launch,
        "Only launching the roles sends the round's numbers.");
    Require(Calls(broadcast, Method("Session", "Send").FullName, hasThis: false)[0].Offset < once.Offset &&
        broadcast.Body.Instructions.Any(i => i.Offset < once.Offset && i.OpCode.Code == Code.Ldsfld &&
            i.Operand is FieldReference { Name: "_opened" } && i.Next.Operand is MethodReference { Name: "get_Epoch" } &&
            i.Next.Next.OpCode.Code is Code.Beq or Code.Beq_S && i.Next.Next.Operand == once.Next) &&
        broadcast.Body.Instructions.Any(i => i.Offset < once.Offset && i.OpCode.Code == Code.Stsfld &&
            i.Operand is FieldReference { Name: "_opened" } && i.Previous.Operand is MethodReference { Name: "get_Epoch" }),
        "Send the round's numbers exactly once, after everyone's first state.");
    var opening = FromHost(plugin, opening: true);
    var numbers = Calls(opening, "System.Void Unity.Netcode.FastBufferReader::ReadValueSafe<RatLab.Advanced.Tuning>" +
        "(!!0&,Unity.Netcode.FastBufferWriter/ForStructs)")[0];
    var inRange = Calls(opening, valid.FullName, hasThis: false)[0];
    var keep = opening.Body.Instructions.Single(i => i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { Name: "_firstNumbers" });
    Require(numbers.Offset < inRange.Offset && inRange.Offset < keep.Offset && inRange.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        inRange.Next.Operand is Instruction reject && reject.Offset > keep.Offset, "Check the host's settings before keeping them.");
    // 进局时先用一起到的数值核对首份状态，再安装，最后才交给界面和各职业。
    var receive = Method("LocalView", "Receive");
    var arrive = Method("Session", "Arrive");
    var ready = Calls(arrive, Method("Session", "ValidRoles").FullName, hasThis: false)[0];
    var install = arrive.Body.Instructions.Single(i => i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { FullName: current });
    var show = Calls(arrive, receive.FullName, hasThis: false)[0];
    var rolesArg = Argument(ready, 2);
    var rolesLocal = rolesArg.OpCode.Code switch
    {
        Code.Ldloc_0 => arrive.Body.Variables[0],
        Code.Ldloc_1 => arrive.Body.Variables[1],
        Code.Ldloc_2 => arrive.Body.Variables[2],
        Code.Ldloc_3 => arrive.Body.Variables[3],
        Code.Ldloc or Code.Ldloc_S => rolesArg.Operand as VariableDefinition,
        _ => null
    };
    Require(rolesLocal?.VariableType.Name == "List`1" &&
        ready.Offset < Calls(arrive, Method("Session", "Open").FullName, hasThis: false)[0].Offset &&
        Calls(arrive, Method("Session", "Open").FullName, hasThis: false)[0].Offset < install.Offset && install.Offset < show.Offset &&
        show.Offset < arrive.Body.Instructions.Single(i => i.Operand is MethodReference { Name: "OnNumbers" }).Offset,
        "Install the received settings between opening the round and showing its first state.");
    var defaults = receive.Body.Instructions.Single(i => i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { FullName: current });
    Require(defaults.Previous.Operand is MethodReference { Name: "get_Defaults" } &&
        plugin.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && m.Body.Instructions.Any(i =>
            i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { FullName: current })).ToHashSet()
            .SetEquals(new[] { Method("Tuning", ".cctor"), Method("Plugin", "StartMatch"), arrive, receive }),
        "Settings change only when a round opens and return to the defaults when it closes.");
    // Off 分支的每项清理独立执行。新局安装本轮参数后，在这里直接清掉上次的牌面和决斗。
    var run = Method("Cleanup", "Run");
    Require(run.HasThis && run.FullName == "System.Void RatLab.Advanced.Cleanup::Run(System.Action)" &&
        Calls(run, "System.Void System.Action::Invoke()")[0].Previous.OpCode.Code == Code.Ldarg_1,
        "Cleanup.Run must invoke its supplied action once.");
    var closed = Calls(receive, Method("Cleanup", "Finish").FullName)[0];
    Require(defaults.Offset < closed.Offset && closed.Next.OpCode.Code == Code.Ret,
        "Restore the defaults and stop after closing a round.");
    foreach (var (type, name, onOpen) in new[]
    {
        ("LocalView", "ResetCards", true), ("DuelView", "Clear", true), ("MoleEyes", "Reset", true),
        ("PhoneDial", "Reset", false)
    })
    {
        var cleanup = Method(type, name);
        var direct = Calls(receive, cleanup.FullName, onOpen ? 1 : 0, hasThis: false);
        Require(CleanupCall(receive, cleanup, run).Offset < closed.Offset && direct.All(i => i.Offset > closed.Offset),
            $"Keep shutdown and new-round calls separate for {cleanup.FullName}.");
    }
    foreach (string view in new[] { "DuelView", "Exile" })
        Require(closed.Offset < Calls(receive, Method(view, "Receive").FullName, hasThis: false)[0].Offset,
            $"Hand the challenge to {view} only while the round is open.");
    // 首份状态比本局数值先到。子弹数只能按滑条登记的上限查，两处写的是同一个数，也不能读 Tuning.Current。
    const int maxShots = 6;
    Calls(Method("Session", "ValidDuel"), Method("DuelState", "get_Valid").FullName);
    var shots = Method("Gunslinger", ".cctor").Body.Instructions.Single(i => i.Operand is "shots");
    Require(plugin.GetType("RatLab.Advanced.DuelState").Fields.Single(f => f.Name == "MaxShots").Constant is (byte)maxShots &&
        new[] { shots.Next, shots.Next.Next, shots.Next.Next.Next }.Select(LoadInt).SequenceEqual(new[] { 4, 1, maxShots }) &&
        new[] { ("DuelState", "Ammo"), ("DuelRequest", "Shot") }.All(limit => Method(limit.Item1, "get_Valid").Body.Instructions.Any(i =>
            i.Operand is FieldReference f && f.Name == limit.Item2 && LoadInt(i.Next) == maxShots)) &&
        new[] { "ValidRoles", "ValidDuel", "ValidStruggle" }.All(name => !Method("Session", name).Body.Instructions.Any(i =>
            i.Operand is FieldReference { FullName: current })),
        "Validate the first state against the most shots a host can set.");
}

static Instruction CleanupCall(MethodDefinition receive, MethodDefinition cleanup, MethodDefinition run)
{
    var pointers = receive.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldftn && i.Operand == cleanup).ToArray();
    Require(cleanup.IsStatic && pointers.Length == 1 && pointers[0].Previous.OpCode.Code == Code.Ldnull &&
        pointers[0].Next.OpCode.Code == Code.Newobj &&
        pointers[0].Next.Operand is MethodReference { FullName: "System.Void System.Action::.ctor(System.Object,System.IntPtr)" },
        $"Expected one static cleanup delegate for {cleanup.FullName}.");
    var call = pointers[0].Next.Next;
    // C# 10 直接传入新委托。新版编译器也可缓存它，命中时须从同一字段跳到同一处 Run。
    if (call.OpCode.Code == Code.Dup && call.Next.OpCode.Code == Code.Stsfld)
    {
        var branch = pointers[0].Previous.Previous.Previous;
        Require(branch.Previous.Previous.OpCode.Code == Code.Ldsfld && branch.Previous.Previous.Operand == call.Next.Operand &&
            branch.Previous.OpCode.Code == Code.Dup && branch.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
            branch.Next.OpCode.Code == Code.Pop && branch.Operand == call.Next.Next,
            $"The cached {cleanup.FullName} delegate must reach the same cleanup call.");
        call = call.Next.Next;
    }
    Require(call.OpCode.Code is Code.Call or Code.Callvirt && call.Operand == run,
        $"Pass {cleanup.FullName} directly to Cleanup.Run.");
    return call;
}

static void CheckActionMessages(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);

    foreach (var (packet, route, handler) in new[]
    {
        ("KitchenRequest", "RequestKitchen", Method("Session", "ReceiveKitchen")),
        ("CareRequest", "RequestCare", Method("TrapSnare", "Receive")),
        ("SnareRequest", "RequestSnare", Method("CaughtTrap", "Answer")),
        ("CageReport", "RequestCage", Method("CageCheck", "Report")),
        ("KickRequest", "RequestKick", Method("KickAction", "Receive")),
        ("GambleReady", "ReadyGamble", Method("Plugin", "ReadyGamble")),
        ("GambleNotice", "SendGamble", Method("GambleView", "Receive")),
        ("TarotResult", "SendTarot", Method("Tarot", "Receive"))
    })
    {
        var send = Method("Session", route);
        bool notice = packet is "GambleNotice" or "TarotResult";
        var receive = notice ? FromHost(plugin, opening: false) : Method("Session", "FromPlayer");
        var valid = Method(packet, "get_Valid");
        var read = Calls(receive, $"System.Void Unity.Netcode.FastBufferReader::ReadValueSafe<RatLab.Advanced.{packet}>" +
            "(!!0&,Unity.Netcode.FastBufferWriter/ForStructs)")[0];
        var checkedRead = Calls(receive, valid.FullName)[0];
        var checkedSend = Calls(send, valid.FullName)[0];
        var remote = send.Body.Instructions.Single(i => i.Operand is GenericInstanceMethod { Name: "SendPacket" } m &&
            m.GenericArguments.Single().Name == packet);
        Require(read.Offset < checkedRead.Offset && checkedRead.Offset < Calls(receive, handler.FullName, hasThis: false)[0].Offset &&
            checkedSend.Offset < Calls(send, handler.FullName, hasThis: false)[0].Offset && checkedSend.Offset < remote.Offset,
            $"Validate {packet} before sending, local delivery and remote handling.");
        if (notice)
            Require(Calls(send, Method("Session", "CanSend").FullName, hasThis: false)[0].Offset < checkedSend.Offset &&
                Argument(remote, 0).OpCode.Code == Code.Ldarg_0,
                $"Deliver {packet} only to the selected recipient.");
    }

    var kinds = plugin.GetType("RatLab.Advanced.EffectKind").Fields;
    foreach (var (kind, value) in new[] { ("SnarePrompt", 24), ("WardenEnd", 25), ("WardenHold", 26), ("Away", 27), ("DuelWarning", 31) })
        Require(kinds.Single(f => f.Name == kind).Constant is int code && code == value,
            $"Expected event {value} for {kind}.");
}

// 瞄准、抽牌、披物和决斗挑战共用一种按键消息，房主再按职业转给各自的入口。字段对应和数值边界由便携测试逐项核对。
static void CheckPresses(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);

    // 房主本人的按键直接处理，客机的才发出去。收到的先核对时刻、位置和朝向。
    var dispatch = Method("Session", "OnPress");
    var submit = plugin.GetType("RatLab.Advanced.Session").NestedTypes.Single(t => t.Name == "RoleWire")
        .Methods.Single(m => m.Name == "Press");
    var local = Calls(submit, dispatch.FullName, hasThis: false)[0];
    var remote = submit.Body.Instructions.Single(i => i.Operand is GenericInstanceMethod { Name: "SendPacket" } m &&
        m.GenericArguments.Single().Name == "PressMessage");
    var guest = submit.Body.Instructions.Single(i => i.Operand is FieldReference { Name: "_host" }).Next;
    Require(Calls(submit, Method("Session", "get_Roles").FullName, hasThis: false)[0].Offset < guest.Offset &&
        guest.OpCode.Code is Code.Brfalse or Code.Brfalse_S && guest.Offset < local.Offset &&
        guest.Operand is Instruction target && target.Offset > local.Offset && target.Offset <= remote.Offset,
        "Handle the host's own press locally and send a client's press to the host.");
    var receive = Method("Session", "FromPlayer");
    var valid = Calls(receive, Method("PressMessage", "Valid").FullName)[0];
    var accept = Calls(receive, dispatch.FullName, hasThis: false)[0];
    Require(Calls(receive, "System.Void Unity.Netcode.FastBufferReader::ReadValueSafe<RatLab.Advanced.PressMessage>" +
            "(!!0&,Unity.Netcode.FastBufferWriter/ForStructs)")[0].Offset < valid.Offset && valid.Offset < accept.Offset &&
        valid.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && valid.Next.Operand is Instruction reject && reject.Offset > accept.Offset,
        "Validate the received press before dispatch.");

    // 只有明确接收拉扯的职业才累计抱持中的按键。其它职业即使被抱着按键，
    // 也不能污染同一张 Grips 表，或被误当成普通挣扎。
    var heldPress = plugin.GetType("RatLab.Advanced.RoleRuntime").Methods.Single(m =>
        m.Name == "Press" && m.Parameters.Count == 2);
    var tugGate = heldPress.Body.Instructions.Single(i => i.Operand is MethodReference
    { DeclaringType.Name: "RoleGate", Name: "TakesTug" });
    var countPress = heldPress.Body.Instructions.Single(i => i.Operand is MethodReference
    { DeclaringType.Name: "RoleRuntime", Name: "CountPress" });
    Require(tugGate.Offset < countPress.Offset,
        "Gate held-press counting by RoleGate.TakesTug before touching the struggle counter.");

    // 所有已搬走的老鼠按键都直接进 Inbox，Session.OnPress 不再按 Job 分发旧入口。
    Require(!dispatch.Body.Instructions.Any(i => i.Operand is MethodReference
    { DeclaringType.Name: "RoleKeys", Name: "Job" }),
        "Every rat press must route to RoleInbox rather than legacy Job dispatch.");

    // 其余按键和职业数据原样交给地基。枪手的挑战是一次按键，本人先瞄准，射中了才带着目标发出去。
    Instruction Handed(MethodDefinition from, string name) => from.Body.Instructions.Single(i =>
        i.Operand is MethodReference { DeclaringType.Name: "IRoleInbox" } m && m.Name == name);
    Handed(dispatch, "OnPress");
    foreach (var route in new[] { receive, submit.DeclaringType.Methods.Single(m => m.Name == "Send") })
        Handed(route, "OnSend");
    var pressed = Method("GunslingerView", "OnPress");
    var aimed = Calls(pressed, Method("DuelAim", "TryRequest").FullName, hasThis: false)[0];
    var chosen = Calls(pressed, "Unity.Netcode.NetworkObject Unity.Netcode.NetworkBehaviour::get_NetworkObject()")[0];
    Require(aimed.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && aimed.Next.Operand is Instruction found &&
        aimed.Offset < chosen.Offset && found.Offset <= chosen.Offset && chosen.Next.OpCode.Code == Code.Stind_Ref &&
        Calls(Method("DuelAim", "TryView"), Method("DuelRequest", "get_Valid").FullName).Length == 1,
        "Check the chef's aim, then send a challenge as a press that names the rat.");
    // 决斗里的每一枪走职业数据，收发用同一个代号。
    static Instruction Shot(MethodDefinition from, string type, string name) => from.Body.Instructions.Single(i =>
        i.Operand is GenericInstanceMethod m && m.Name == name && m.DeclaringType.Name == type &&
        m.GenericArguments.Single().Name == "DuelRequest");
    var shot = Shot(Method("GunslingerView", "Shoot"), "RoleView", "Send");
    var gun = Method("Gunslinger", "OnReceive");
    var read = Shot(gun, "RoleSignal", "Read");
    var code = gun.Body.Instructions.Single(i => i.OpCode.Code is Code.Beq or Code.Beq_S or Code.Bne_Un or Code.Bne_Un_S);
    var checkedShot = Calls(gun, Method("DuelRequest", "get_Valid").FullName)[0];
    var hit = Calls(gun, Method("Duel", "Fire").FullName, hasThis: false)[0];
    Require(code.Offset < read.Offset && read.Offset < checkedShot.Offset && checkedShot.Offset < hit.Offset &&
        LoadInt(code.Previous) == LoadInt(Argument(shot, 1)) && LoadInt(code.Previous) > 0 &&
        checkedShot.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && checkedShot.Next.Operand is Instruction drop &&
        drop.Offset > hit.Offset, "Read and validate the gunslinger's shot under the same code it was sent with.");
    Calls(gun, "ChefController RatLab.API.RoleLogic::get_Chef()");
}

static void CheckCardActions(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    const string clock = "System.Double Unity.Netcode.NetworkTime::get_Time()";
    var jobs = plugin.GetType("RatLab.Advanced.Job").Fields;
    Require(jobs.Single(f => f.Name == "Wildcard").Constant is 12 && jobs.Single(f => f.Name == "Wisp").Constant is 13 &&
        jobs.Single(f => f.Name == "Tarot").Constant is 14 && jobs.Count(f => f.IsLiteral) == 15,
        "Keep the existing job codes and assign 14 to Tarot.");
    // Puppeteer 和 Tarot 均已迁移到 Role API。按键统一从 LocalView 进入 RoleRuntime，再由
    // RoleRun 执行具体 RoleLogic，不能继续要求旧 Jobs.UsePuppet/UseTarot 路径。
    Calls(Method("Puppeteer", "OnUse"), Method("Puppet", "TryStart").FullName, hasThis: false);
    var tarotReader = Method("TarotReader", "OnUse");
    Calls(tarotReader, Method("Tarot", "Draw").FullName, hasThis: false);
    Calls(tarotReader, Method("Tarot", "LastDraw").FullName, hasThis: false);
    Require(plugin.GetTypes().Where(t => t.FullName.StartsWith("RatLab.Advanced.RoleRun", StringComparison.Ordinal))
            .SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference { Name: "RunUse" }),
        "Route registered Tarot input through RoleRuntime and RoleRun instead of a legacy Jobs entry.");
    // 首死塔罗师按本局数值单独计时。其他幽灵技能仍只放成一次。
    var press = Method("RoleRun", "Press");
    var timer = Method("RoleRun", "get_GhostClock").FullName;
    var write = Method("RoleRuntime", "Write");
    var ready = Calls(press, Method("RoleClock", "Ready").FullName)[0];
    Require(tarotReader.DeclaringType.Interfaces.Any(i => i.InterfaceType.Name == "IGhostCooldown") &&
        Calls(press, timer)[0].Offset < ready.Offset &&
        Calls(press, Method("RoleRun", "get_LastChance").FullName)[0].Offset < ready.Offset &&
        Calls(write, timer)[0].Offset < Calls(write, Method("RoleClock", "get_Wait").FullName)[0].Offset &&
        Method("RoleClock", "ForGhost").Body.Instructions.Any(i => i.OpCode.Code == Code.Newobj &&
            i.Operand is MethodReference { DeclaringType.Name: "RoleClock" } && i.Previous.Operand is FieldReference { Name: "_now" } &&
            Argument(i, 0).OpCode.Code == Code.Ldarg_1),
        "Use a separate first-death timer with the round's role settings and clock for both Tarot input and the HUD.");
    CheckTarotDraw(plugin);

    // 起手只放圈，半秒后才按原位置选鼠。进场收完整冷却，放空或中断另算。
    var use = Method("Gambler", "OnUse");
    var tick = Method("Gambler", "OnTick");
    var start = Method("Gamble", "Start");
    Calls(use, start.FullName, 0, hasThis: false);
    var drop = Call(use, "ExileRing", "Drop");
    var expired = Calls(tick, Method("ExileRing", "Expired").FullName)[0];
    var enter = Calls(tick, "System.Boolean RatLab.Advanced.Gamble::Start(RatLab.Advanced.Gambler,UnityEngine.Bounds," +
        "System.Int32,System.Int32,UnityEngine.Vector3&)", hasThis: false)[0];
    const string wait = "System.Void RatLab.API.RoleLogic::set_Wait(System.Single)";
    var spend = Calls(tick, wait)[0];
    Require(drop.Previous?.Operand is .5d && drop.Previous.Previous?.Operand is MethodReference { FullName: clock } &&
        Calls(use, wait)[0].Previous?.Operand is 0f && expired.Offset < enter.Offset && start.Parameters[4].IsOut &&
        Argument(enter, 1).Next?.Operand is FieldReference { Name: "_origin" } &&
        enter.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S && enter.Next.Operand is Instruction refused &&
        refused.Offset > spend.Offset && spend.Previous?.Operand is MethodReference { Name: "get_Cooldown" },
        "Draw from the original ring after half a second and spend the full cooldown only on successful entry.");
    var miss = Method("Gambler", "Miss");
    var misses = Calls(tick, miss.FullName, 2);
    var personal = Calls(miss, "System.Single RatLab.API.RoleLogic::get_Cooldown()")[0];
    var shortWait = Calls(miss, wait)[0];
    Require(misses[0].Offset < enter.Offset && misses[1].Offset > spend.Offset &&
        personal.Next.Operand is 6f && personal.Next.Next.OpCode.Code == Code.Div && personal.Next.Next.Next == shortWait &&
        shortWait.Offset < Calls(miss, Method("Gambler", "CancelRing").FullName)[0].Offset,
        "Interruptions and empty rings charge one sixth of the gambler's own cooldown before clearing the warning.");
    var signal = Method("Gambler", "Signal");
    foreach (var source in new[] { use, tick, Method("Gambler", "CancelRing") })
        Calls(source, signal.FullName);
    var effects = Method("FieldEffects", "Play");
    var ring = Call(effects, "AimFx", "Play");
    Require(plugin.GetType("RatLab.Advanced.EffectKind").Fields.Single(f => f.Name == "GambleRing").Constant is 32 &&
        effects.Body.Instructions.Any(i => i.Offset < ring.Offset && LoadInt(i) == 32) &&
        signal.Body.Instructions.Any(i => i.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "Kind" } &&
            LoadInt(i.Previous) == 32), "Send and display the wager ring as effect 32.");
    Call(signal, "Session", "Emit");
    Call(Method("AimFx", "Play"), "Gambler", "get_RingRadius");
    Call(Method("GamblerView", "get_CanCast"), "AimFx", "GambleLit");
    Calls(Method("GamblerView", "OnPress"), Method("GamblerView", "get_CanCast").FullName);
    Require(Call(tick, "Gamble", "Tick").Previous.Operand is MethodReference { FullName: clock },
        "Expire the wager on the server clock.");
    Call(Method("Gambler", "OnEnd"), "Gamble", "Reset");
    Require(Call(start, "DuelGuard", "Release").Offset < Calls(start, Method("Gambler", "Pull").FullName, 2)[0].Offset,
        "Occupy both participants only after the rat let go of its item.");
    Calls(Method("Gamble", "Finish"), Method("Gamble/Match", "Release").FullName);
    Calls(Method("Gamble/Match", "Release"), Method("Gambler", "Return").FullName, 2);
    foreach (var (type, name) in new[]
    {
        ("Movement", "Paused"), ("Movement", "Before"), ("ChefMovement", "Before"),
        ("PuppetView", "Emote"), ("PuppetView", "Look"), ("CloakGuard", "PrepareInteractions"),
        ("CloakGuard", "Allowed"), ("DuelGun", "Drop"), ("DuelGuard", "Enter"),
        ("RatStatus", "OnFoot"), ("Swap", "Movable"), ("Jobs", "TryUse")
    })
        Calls(Method(type, name), "System.Boolean RatLab.Advanced.Gamble::Contains(PlayerController)", hasThis: false);

    var reset = Method("LocalView", "ResetCards");
    Call(reset, "GambleView", "Clear");
    Call(reset, "TarotHud", "Reset");
    var receive = Method("Tarot", "Receive");
    Require(Calls(receive, clock)[0].Offset < Call(receive, "TarotHud", "Show").Offset,
        "Reject expired Tarot results before showing a card.");
}

static void CheckTarotDraw(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];
    static bool ResultField(Instruction i, string name) =>
        i.Operand is FieldReference { DeclaringType.Name: "TarotResult" } field && field.Name == name;

    // 笼内可用职业由 RoleInfo.AllowWhile 决定。输入先经过 RoleRuntime 的
    // 通用情形门禁，再交给 Tarot 自己的 Ready/Draw，不能再依赖旧 Jobs.CageBlocks。
    Call(Method("LocalView", "PressRole"), "LocalView", "Ready");
    Call(Method("LocalView", "Ready"), "RoleRuntime", "Blocked");
    var ready = Method("Tarot", "Ready");
    Call(ready, "RatStatus", "Free");
    var aim = Method("Tarot", "Aim");
    var draw = Method("Tarot", "Draw");
    Call(aim, "Tarot", "Ready");
    Require(Call(draw, "Tarot", "Ready").Offset < Call(draw, "Tarot", "Recipient").Offset,
        "Check the caster before resolving the requested body.");
    // 塔罗师和傀儡师共用本机的准星射线，房主只复核请求指定的目标。
    var aimed = Method("InteractionReach", "AimedBody");
    var ray = Call(aimed, "HitQuery", "Cast");
    var tag = Calls(aimed, "System.Boolean UnityEngine.Component::CompareTag(System.String)")[0];
    var range = Argument(ray, 3);
    Require(range.OpCode.Code == Code.Ldarg_0 && range.Next.Operand is FieldReference
    { FullName: "System.Single RatController::MaxInteractDistance" } &&
        ray.Previous.Operand is 0f && ray.Offset < tag.Offset && tag.Previous.Operand is "GunHitbox" &&
        tag.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S,
        "Only a direct ray hit on the rat's gun hitbox may select a body for Tarot or a disguise.");
    // 原版射程只用来找鼠身，贴身距离另按两鼠的实际半径和间隙计算。
    var nearby = Method("InteractionReach", "Nearby");
    var bounds = Calls(nearby, "UnityEngine.Bounds UnityEngine.Collider::get_bounds()", 2);
    var contact = Method("InteractionReach", "ContactDistance");
    var reach = Calls(nearby, contact.FullName, hasThis: false)[0];
    var centers = Calls(nearby, "UnityEngine.Vector3 UnityEngine.Bounds::get_center()", 2);
    var distance = Calls(nearby, "System.Single UnityEngine.Vector3::get_sqrMagnitude()")[0];
    Require(bounds.All(i => i.Previous.Operand is FieldReference
    { FullName: "UnityEngine.CharacterController PlayerController::CharacterController" }) &&
        bounds[0].Previous.Previous.OpCode.Code == Code.Ldarg_0 && bounds[1].Previous.Previous.OpCode.Code == Code.Ldarg_1 &&
        ReadsSaved(bounds[0].Next, reach.Previous.Previous) && ReadsSaved(bounds[1].Next, reach.Previous) &&
        centers[1].Offset < distance.Offset && ReadsSaved(reach.Next, distance.Next) &&
        ReadsSaved(reach.Next, distance.Next.Next) && distance.Next.Next.Next.OpCode.Code == Code.Mul,
        "Compare the squared distance between the two controller centers with their squared contact distance.");
    var radii = Calls(contact, "UnityEngine.Vector3 UnityEngine.Bounds::get_extents()", 2);
    var gap = contact.DeclaringType.Fields.Single(f => f.Name == "ContactGap").Constant;
    var sum = radii[1].Next.Next;
    Require(radii[0].Previous.Operand == contact.Parameters[0] && radii[1].Previous.Operand == contact.Parameters[1] &&
        radii.All(i => i.Next.Operand is FieldReference { FullName: "System.Single UnityEngine.Vector3::x" }) &&
        sum.OpCode.Code == Code.Add && object.Equals(sum.Next.Operand, gap) && sum.Next.Next.OpCode.Code == Code.Add,
        "Add each body's horizontal radius once and include the shared contact gap.");
    Call(Method("Tarot", "InReach"), "RatStatus", "ClearPath");
    Require(Calls(aim, aimed.FullName, hasThis: false)[0].Offset < Calls(aim, nearby.FullName, hasThis: false)[0].Offset,
        "Resolve the aimed Tarot body before checking its distance.");
    Calls(Method("Tarot", "Recipient"), aimed.FullName, 0, hasThis: false);
    foreach (var select in new[] { aim, Method("Tarot", "Recipient") })
        Require(select.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldarg_0 && i.Next.OpCode.Code == Code.Ret) &&
            Calls(select, nearby.FullName, hasThis: false)[0].Offset < Call(select, "Tarot", "InReach").Offset,
            $"Allow self-draw and verify ally distance, eligibility and line of sight in {select.FullName}.");
    foreach (var gate in new[] { ready, aim, draw, Method("Tarot", "Recipient"), Method("RatStatus", "Free") })
        Require(!gate.Body.Instructions.Any(i => i.Operand is MethodReference method &&
            (method.DeclaringType.Name, method.Name) is ("RatStatus", "CanLocate") or ("RatController", "IsInCage")),
            $"Keep the self-draw path available inside the cage in {gate.FullName}.");

    var cards = plugin.GetType("RatLab.Advanced.TarotCard").Fields.Where(f => f.IsLiteral).OrderBy(f => f.Constant);
    string[] names =
    [
        "None", "Sun", "Moon", "WheelUp", "WheelDown", "Tower", "HangedMan", "Fool", "Lovers",
        "Death", "Devil", "World", "Magician", "Star", "Hierophant", "Angel"
    ];
    Require(cards.Select(f => (f.Name, Convert.ToInt32(f.Constant))).SequenceEqual(names.Select((name, code) => (name, code))),
        "Preserve the fifteen v53 card identities, including the Fool's separate reveal.");
    const string pick = "!1 System.Func`2<System.Int32,System.Int32>::Invoke(!0)";
    var roll = Method("TarotRules", "Draw");
    var ticket = Calls(roll, pick)[0];
    var face = Method("TarotRules", "Reveal");
    var odds = Method("TarotOdds", "CardAt");
    static bool Defaults(Instruction i) => i.OpCode.Code == Code.Ldsfld &&
        i.Operand is FieldReference { DeclaringType.Name: "TarotOdds", Name: "Default" };
    Require(roll.Parameters.Count == 2 && roll.Parameters[1].ParameterType.FullName == "RatLab.Advanced.TarotOdds" &&
        roll.Body.Instructions[0].OpCode.Code == Code.Ldarg_1 && roll.Body.Instructions[2].OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
        roll.Body.Instructions[2].Operand == ticket.Previous.Previous &&
        Defaults(ticket.Previous.Previous.Previous) && ticket.Previous.Operand is (sbyte)100 &&
        ticket.Next == Calls(roll, odds.FullName)[0] && Calls(face, pick)[0].Previous.Operand is (sbyte)14 &&
        !face.Body.Instructions.Any(i => i.Operand is MemberReference m && m.DeclaringType?.Name == "TarotOdds"),
        "Use one ticket from the locked hundred-point distribution and a separate uniform Fool face.");
    Call(Method("TarotOdds", ".cctor"), "TarotRules", "CardAt");
    // 只沿发行件的整数范围分支查表，不载入插件。编译器可调整判断次序。
    var table = Method("TarotRules", "CardAt").Body.Instructions;
    int FaceAt(int value)
    {
        var cursor = table[0];
        for (int steps = 0; steps < table.Count; steps++)
        {
            if (cursor.OpCode.Code is Code.Br or Code.Br_S)
            {
                cursor = (Instruction)cursor.Operand;
                continue;
            }
            if (cursor.Next.OpCode.Code is Code.Stloc_0 or Code.Ret)
                return LoadInt(cursor);
            Require(cursor.OpCode.Code == Code.Ldarg_0, $"Unexpected Tarot ticket test at {cursor}.");
            int left = value;
            cursor = cursor.Next;
            if (cursor.Next.OpCode.Code == Code.Sub)
            {
                left -= LoadInt(cursor);
                cursor = cursor.Next.Next;
            }
            int right = LoadInt(cursor);
            var test = cursor.Next;
            bool jump = test.OpCode.Code switch
            {
                Code.Bgt or Code.Bgt_S => left > right,
                Code.Blt or Code.Blt_S => left < right,
                Code.Ble or Code.Ble_S => left <= right,
                Code.Ble_Un or Code.Ble_Un_S => (uint)left <= (uint)right,
                _ => throw new InvalidDataException($"Unexpected Tarot ticket branch {test}.")
            };
            cursor = jump ? (Instruction)test.Operand : test.Next;
        }
        throw new InvalidDataException("Cyclic Tarot ticket test.");
    }
    int[] order = [14, 9, 7, 15, 11, 1, 2, 3, 4, 5, 6, 8, 10, 12, 13];
    int[] weights = [2, 2, 4, 2, 2, 6, 6, 12, 10, 3, 8, 12, 3, 16, 12];
    Require(Enumerable.Range(0, 100).Select(FaceAt).SequenceEqual(order.SelectMany((n, i) => Enumerable.Repeat(n, weights[i]))),
        "Recheck all one hundred default Tarot tickets.");
    var lastRule = Method("TarotRules", "LastDraw");
    var lastTicket = Calls(lastRule, pick)[0];
    var angelOdds = Calls(lastRule, Method("TarotOdds", "get_Item").FullName)[0];
    Require(LoadInt(lastTicket.Previous) == 100 && lastTicket.Next.OpCode.Code == Code.Ldarg_1 &&
        lastTicket.Next.Next == angelOdds.Previous && LoadInt(angelOdds.Previous) == 15 &&
        angelOdds.Next.OpCode.Code is Code.Blt or Code.Blt_S && angelOdds.Next.Operand is Instruction win &&
        LoadInt(win) == 15 && win.Next.OpCode.Code == Code.Ret &&
        LoadInt(angelOdds.Next.Next) == 7 && angelOdds.Next.Next.Next.OpCode.Code == Code.Ret,
        "Only this match's Angel percentage may revive the dead reader. Every other ticket is a Fool.");
    Calls(Method("TarotOdds", "TryCreate"), "System.Object System.Array::Clone()");
    var readOdds = Method("HostOptions", "get_CardOdds");
    var snapshot = Method("TarotOptions", "Snapshot");
    Calls(readOdds, snapshot.FullName);
    Call(snapshot, "TarotOdds", "TryCreate");
    var start = Method("Plugin", "StartMatch");
    var exit = Method("Plugin", "Exit");
    var store = Method("Plugin", "set_CardOdds");
    var save = Calls(start, store.FullName, hasThis: false)[0];
    var reset = Calls(exit, store.FullName, hasThis: false)[0];
    var backing = store.Body.Instructions.Single(i => i.OpCode.Code == Code.Stsfld).Operand as FieldReference;
    Require(store.IsPrivate && save.Previous == Calls(start, readOdds.FullName)[0] &&
        save.Previous.Previous.Operand is FieldReference { Name: "_settings" } &&
        save.Offset < Call(start, "Jobs", "Start").Offset && Defaults(reset.Previous) && backing != null &&
        Method("Plugin", "get_CardOdds").Body.Instructions[0] is { OpCode.Code: Code.Ldsfld, Operand: FieldReference read } &&
        read.FullName == backing.FullName,
        "Capture the host odds before assigning roles and restore defaults when the match ends.");
    foreach (var method in plugin.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
        foreach (var instruction in method.Body.Instructions)
        {
            if (instruction.Operand is MethodReference call && call.FullName == store.FullName)
                Require(instruction == save || instruction == reset, $"Unexpected live Tarot odds update in {method.FullName}.");
            if (instruction.OpCode.Code is Code.Stsfld or Code.Ldsflda && instruction.Operand is FieldReference field &&
                field.FullName == backing!.FullName)
                Require(method == store || (method.DeclaringType == store.DeclaringType && method.Name == ".cctor" &&
                    Defaults(instruction.Previous)), $"Unexpected Tarot odds storage in {method.FullName}.");
        }
    var initial = Call(draw, "TarotRules", "Draw");
    var locked = Call(draw, "Plugin", "get_CardOdds");
    var apply = Method("Tarot", "Apply");
    var attempt = Calls(draw, apply.FullName, hasThis: false)[0];
    var redraw = Method("TarotOdds", "Redraw");
    var retry = Calls(draw, redraw.FullName)[0];
    var reveal = Call(draw, "TarotRules", "Reveal");
    Require(ReadsSaved(locked.Next, initial.Previous) && ReadsSaved(locked.Next, retry.Previous.Previous.Previous) &&
        new[] { initial.Previous.Previous, retry.Previous.Previous }.All(i =>
            i.Operand is FieldReference { DeclaringType.Name: "Tarot", Name: "Pick" }) &&
        initial.Offset < attempt.Offset && attempt.Offset < retry.Offset && retry.Offset < reveal.Offset &&
        apply.Parameters[1].ParameterType.FullName == "RatLab.Advanced.TarotResult&" && apply.Parameters[2].IsOut &&
        draw.Body.Instructions.Any(i => i.Offset > attempt.Offset && i.Offset < retry.Offset &&
            i.OpCode.Code == Code.Shl && i.Next.OpCode.Code == Code.Or) &&
        draw.Body.Instructions.Any(i => i.Offset > retry.Offset && i.Offset < reveal.Offset &&
            i.OpCode.Code == Code.Ldc_I4_0 && i.Next.OpCode.Code == Code.Ret),
        "Try once per eligible card with the same locked odds. Return false when no redraw remains.");
    var reroll = Calls(redraw, pick)[0];
    Require(redraw.Body.Instructions.Any(i => i.Operand is 128 && i.Next.OpCode.Code == Code.Or) &&
        reroll.Offset < Calls(redraw, Method("TarotOdds", "Select").FullName)[0].Offset &&
        redraw.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldc_I4_0 && i.Next.OpCode.Code == Code.Ret),
        "Redraw only from the remaining weights, excluding the Fool and returning None for an empty pool.");
    Require(Call(apply, "RatStatus", "DropForMove").Offset < Calls(apply, "System.Void GameManager::ShowAlertClientRpc(UnityEngine.Vector3)")[0].Offset,
        "Drop the Tower target's item before the alert.");
    Calls(apply, "System.Void RatController::ReviveClientRpc()", 0);
    const string bodyId = "System.UInt64 Unity.Netcode.NetworkBehaviour::get_NetworkObjectId()";
    var revive = Method("TarotAngel", "Revive");
    var revived = Call(apply, "TarotAngel", "Revive");
    var shared = Method("TarotAngel", "ReviveGhost");
    var openingRat = Method("Jobs", "OpeningRat");
    Calls(revive, shared.FullName, hasThis: false);
    Calls(shared, "System.Void GameManager::ReviveGhostRatServerRpc(Unity.Netcode.NetworkBehaviourReference)");
    var openingCall = Calls(revive, openingRat.FullName, hasThis: false)[0];
    var openingControlled = Calls(revive, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    Require(openingCall.Offset < openingControlled.Offset,
        "Filter Angel candidates to the opening rat roster before looking up controlled ghosts.");
    Require(revive.ReturnType.FullName == "RatController" && revived.Next.OpCode.Code == Code.Stind_Ref &&
        apply.Body.Instructions.Any(i => i.Offset > revived.Offset && i.Operand is MethodReference { FullName: bodyId } &&
        i.Previous.OpCode.Code == Code.Ldind_Ref && i.Previous.Previous.OpCode.Code == Code.Ldarg_2 &&
        i.Next.OpCode.Code == Code.Stfld && ResultField(i.Next, "Partner")),
        "Use the revived rat's new body ID as the Angel partner.");
    Call(apply, "Tarot", "Kill");
    var kill = Method("Tarot", "Kill");
    Require(Call(kill, "RatStatus", "DropForMove").Offset < Calls(kill, "System.Void RatController::KillMeServerRpc()")[0].Offset,
        "Death must release the recipient's item before invoking the native death path.");
    Call(apply, "TarotCage", "Move");
    Call(apply, "TarotCage", "Open");
    var open = Method("TarotCage", "Open");
    Require(!open.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "IsInCage" }) &&
        open.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "GetRatReport" }),
        "The Hierophant checks the cage's occupants, not the recipient's location.");
    var destination = Call(apply, "Tarot", "Travel");
    var travel = Method("Tarot", "Travel");
    Call(travel, "TarotLanding", "NearChef");
    var friend = Call(travel, "Tarot", "Partner");
    var star = Call(travel, "TarotLanding", "NearRat");
    var magician = Call(travel, "Swap", "Exchange");
    var other = Calls(travel, bodyId)[0];
    Require(destination.Previous.OpCode.Code == Code.Ldflda && ResultField(destination.Previous, "Partner") &&
        travel.Parameters.Last().IsOut && ReadsSaved(friend.Next, other.Previous) &&
        star.Offset < other.Offset && magician.Offset < other.Offset && other.Next.OpCode.Code == Code.Stind_I8,
        "Only a successful Star or Magician move may record the selected partner's body ID.");
    Call(apply, "TarotGoal", "Complete");
    Call(Method("GoalLock", "CheckGoal"), "TarotGoal", "For");
    Call(Method("ServiceTask", "GetObjectForGoal"), "TarotGoal", "For");
    var pair = Call(apply, "Tarot", "Partner");
    var change = Call(apply, "TarotRules", "ShareDelta");
    Require(apply.Body.Instructions.Any(i => i.Offset > pair.Offset && i.Offset < change.Offset &&
        i.OpCode.Code == Code.Stfld && ResultField(i, "Partner")) &&
        change.Next.OpCode.Code == Code.Stfld && ResultField(change.Next, "ShareDelta"),
        "Include the matched body and the target's signed change in the reveal.");
    foreach (string field in new[] { "Card", "Reveal", "Target", "Partner", "ShareDelta" })
        Require(Method("TarotResult", "get_Valid").Body.Instructions.Any(i => ResultField(i, field)),
            $"Validate TarotResult.{field} before accepting the reveal.");

    // 内鬼只在胜负上跟厨师一队。收牌按身体，牌效按活鼠，不能再按内鬼席位过滤。
    var gates = draw.DeclaringType.Methods.Where(m => m.Name == "CanView").ToArray();
    var audience = gates.Single(m => m.Parameters.Count == 1);
    var localAudience = gates.Single(m => m.Parameters.Count == 2 && m.Parameters[1].ParameterType.FullName == "RatLab.Advanced.Frame&");
    Require(audience.Body.Instructions.Where(i => i.OpCode.Code == Code.Isinst)
        .Select(i => ((TypeReference)i.Operand).Name).ToHashSet().SetEquals(new[] { "RatController", "GhostController" }) &&
        audience.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "get_IsSpawned" }),
        "Only spawned rats and ghosts may see Tarot results, including the mole.");
    Require(!draw.DeclaringType.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i =>
        i.Operand is MethodReference { DeclaringType.Name: "Shepherd", Name: "IsMole" } or
            FieldReference { DeclaringType.Name: "Frame", Name: "MoleOwnerPlusOne" }),
        "Do not filter the mole out of Tarot recipients, card effects or Lovers partners.");
    Call(apply, "Tarot", "Live");
    Call(Method("Tarot", "InReach"), "Tarot", "Live");
    Call(Method("Tarot", "Live"), "RatStatus", "CurrentBody");
    var publish = Method("Tarot", "Publish");
    var publishDraw = Calls(draw, publish.FullName, hasThis: false)[0];
    var last = Method("Tarot", "LastDraw");
    var final = Calls(last, lastRule.FullName, hasThis: false)[0];
    var rescue = Calls(last, shared.FullName, hasThis: false)[0];
    var lastIds = Calls(last, bodyId, 2);
    var controlled = Calls(last, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    Require(last.Parameters.Single().ParameterType.Name == "GhostController" &&
        controlled.Offset < final.Offset && controlled.Previous.Operand is MethodReference { Name: "get_OwnerClientId" } &&
        Call(last, "Projection", "get_Spirit").Offset < final.Offset &&
        ReadsSaved(Call(last, "Plugin", "get_CardOdds").Next, final.Previous) &&
        final.Previous.Previous.Operand is FieldReference { DeclaringType.Name: "Tarot", Name: "Pick" } &&
        LoadInt(final.Next) == 15 && final.Next.Next.OpCode.Code is Code.Beq or Code.Beq_S &&
        final.Next.Next.Operand == rescue.Previous && rescue.Previous.OpCode.Code == Code.Ldarg_0 &&
        rescue.Offset < Calls(last, publish.FullName, hasThis: false)[0].Offset &&
        !last.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "Redraw" or "Apply" }),
        "The dead reader uses locked Angel odds and publishes once without trying ordinary card effects.");
    Require(lastIds[0].Previous.OpCode.Code == Code.Ldarg_0 &&
        new[] { "Caster", "Target" }.All(name => last.Body.Instructions.Any(i =>
            ResultField(i, name) && ReadsSaved(lastIds[0].Next, i.Previous))) &&
        last.Body.Instructions.Any(i => ResultField(i, "Reveal") && LoadInt(i.Previous) == 15) &&
        ReadsSaved(rescue.Next, lastIds[1].Previous) && ResultField(lastIds[1].Next, "Partner"),
        "The original ghost draws for itself. Only the new body may be the Angel partner.");
    var send = Call(publish, "Session", "SendTarot");
    var peers = publish.Body.Instructions.Single(i => i.Operand is MethodReference
    { DeclaringType.Name: "NetworkManager", Name: "get_ConnectedClientsIds" });
    var body = Calls(publish, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    var filter = Calls(publish, audience.FullName, hasThis: false)[0];
    var recipient = send.Previous.Previous;
    var owner = Calls(publish, "System.UInt64 Unity.Netcode.NetworkBehaviour::get_OwnerClientId()")[0];
    Require(attempt.Previous.Operand is VariableDefinition slot && publishDraw.Previous.Previous.Operand == slot &&
        publish.Parameters[0].ParameterType.Name == "RatController" && owner.Previous.OpCode.Code == Code.Ldarg_0 &&
        owner.Next.OpCode.Code == recipient.OpCode.Code &&
        owner.Next.Operand == recipient.Operand && owner.Next.Next.OpCode.Code is Code.Beq or Code.Beq_S &&
        owner.Next.Next.Operand is Instruction fresh && fresh.OpCode.Code == Code.Ldarg_0 && fresh.Next == filter,
        "Only the revived rat's owner may use its new body in the Tarot audience check.");
    Require(reveal.Offset < publishDraw.Offset && peers.Offset < body.Offset && body.Offset < filter.Offset &&
        body.Previous.OpCode.Code == recipient.OpCode.Code && body.Previous.Operand == recipient.Operand &&
        filter.Offset < send.Offset && filter.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        filter.Next.Operand is Instruction skip && skip.Offset > send.Offset &&
        publish.Body.Instructions.Any(i => i.Offset > send.Offset &&
            i.OpCode.FlowControl == FlowControl.Cond_Branch && i.Operand is Instruction loop &&
            loop.Offset > peers.Offset && loop.Offset <= body.Offset),
        "Filter each connection on the host before sending a card to its rat or ghost.");
    // 原版名单在帧末才移除旧幽灵。只有真天使能把这次观看切到同一玩家的新鼠。
    static bool FalseTo(Instruction branch, Instruction target) =>
        branch.OpCode.Code is Code.Brfalse or Code.Brfalse_S && branch.Operand == target;
    static bool UnequalTo(Instruction branch, Instruction target) =>
        branch.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S && branch.Operand == target;
    const string getLocal = "PlayerController GameManager::GetControlledPlayerController()";
    const string spawned = "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsSpawned()";
    const string localOwner = "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()";
    const string hasControl = "System.Boolean PlayerController::get_IsControlled()";
    var resolve = Method("Tarot", "Viewer");
    var actor = Calls(resolve, getLocal)[0].Next;
    var card = actor.Next.Next;
    var ghost = resolve.Body.Instructions.Single(i => i.OpCode.Code == Code.Isinst);
    var exists = Calls(resolve, "System.Boolean UnityEngine.Object::op_Implicit(UnityEngine.Object)", 2, hasThis: false);
    var present = Calls(resolve, spawned, 2);
    var keep = present[0].Next.Next;
    Require(actor.Previous.Previous.OpCode.Code == Code.Ldarg_0 && card.Previous.OpCode.Code == Code.Ldarg_1 &&
        ResultField(card, "Card") && LoadInt(card.Next) == 15 && UnequalTo(card.Next.Next, keep) &&
        ReadsSaved(actor, ghost.Previous) && ghost.Operand is TypeReference { Name: "GhostController" } &&
        ReadsSaved(ghost.Next, ghost.Next.Next) && FalseTo(ghost.Next.Next.Next, keep) &&
        ReadsSaved(ghost.Next, exists[0].Previous) && FalseTo(exists[0].Next, keep) &&
        ReadsSaved(ghost.Next, present[0].Previous) && FalseTo(present[0].Next, keep.Next.Next) &&
        ReadsSaved(actor, keep) && keep.Next.OpCode.Code == Code.Ret &&
        keep.Next.Next.Next.Operand is FieldReference { DeclaringType.Name: "GameManager", Name: "RatControllers" },
        "Only search for a replacement viewer after a real Angel and a despawned local ghost.");
    var candidate = Calls(resolve, "!0 System.Collections.Generic.List`1/Enumerator<RatController>::get_Current()")[0].Next;
    var nextRat = Calls(resolve, "System.Boolean System.Collections.Generic.List`1/Enumerator<RatController>::MoveNext()")[0].Previous;
    var identity = Calls(resolve, bodyId)[0];
    var owners = Calls(resolve, "System.UInt64 Unity.Netcode.NetworkBehaviour::get_OwnerClientId()", 2);
    foreach (var gate in new[] { exists[1], present[1], Calls(resolve, localOwner)[0], Calls(resolve, hasControl)[0] })
        Require(ReadsSaved(candidate, gate.Previous) && FalseTo(gate.Next, nextRat),
            "The replacement Tarot viewer must be a spawned, locally owned and controlled rat.");
    var replacement = owners[1].Next.Next;
    Require(ReadsSaved(candidate, identity.Previous) && identity.Next.OpCode.Code == Code.Ldarg_1 &&
        ResultField(identity.Next.Next, "Partner") &&
        UnequalTo(identity.Next.Next.Next, nextRat) && ReadsSaved(candidate, owners[0].Previous) &&
        ReadsSaved(ghost.Next, owners[1].Previous) && UnequalTo(owners[1].Next, nextRat) &&
        ReadsSaved(candidate, replacement) && replacement.Next.Next.Operand is Instruction picked &&
        ReadsSaved(replacement.Next, picked) && picked.Next.OpCode.Code == Code.Ret &&
        nextRat.Next.Next.Next.Operand is Instruction missed && ReadsSaved(actor, missed) && missed.Next.OpCode.Code == Code.Ret,
        "Resolve Angel to the named new body of the same owner or keep the original actor.");

    var receive = Method("Tarot", "Receive");
    var show = Method("TarotHud", "Show");
    var tick = Method("TarotHud", "Tick");
    var viewer = Method("Tarot", "TryViewer");
    Require(!plugin.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && m != receive)
        .Any(m => m.Body.Instructions.Any(i => i.Operand is MethodReference call && call.FullName == show.FullName)),
        "Only the validated Tarot receiver may show a new card.");
    foreach (var check in new[] { receive, show, tick })
    {
        Calls(check, getLocal, 0);
        var resolved = Calls(check, resolve.FullName, hasThis: false)[0];
        if (check == show)
        {
            Require(resolved.Next == Call(show, "TarotHud", "Viewer"),
                "Resolve the Angel viewer before mapping an active projection to its body.");
            continue;
        }
        var local = Calls(check, viewer.FullName, hasThis: false)[0];
        var input = local.Previous.Previous.Previous;
        Require((check == receive ? input == resolved :
                ReadsSaved(resolved.Next, input) && ReadsSaved(resolved.Next, Call(tick, "TarotHud", "Viewer").Previous)) &&
            local.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && local.Next.Operand is Instruction allowed &&
            (check != receive || allowed.Offset < Call(receive, "TarotHud", "Show").Offset) &&
            check.Body.Instructions.Any(i => i.Offset > local.Offset && i.Offset < allowed.Offset && i.OpCode.Code == Code.Ret),
            $"Recheck the local viewer before accepting or displaying Tarot in {check.FullName}.");
    }
    var frame = Call(viewer, "LocalView", "TryGetActorFrame");
    var ordinary = Calls(viewer, localAudience.FullName, hasThis: false)[0];
    var active = Call(viewer, "LocalView", "get_HasRoles");
    Require(frame.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && frame.Next.Operand == ordinary.Next.Next &&
        frame.Offset < ordinary.Offset && ordinary.Next.OpCode.Code == Code.Ret &&
        Calls(localAudience, audience.FullName, hasThis: false)[0].Offset < localAudience.Body.Instructions.Single(i =>
            i.Operand is FieldReference { DeclaringType.Name: "Frame", Name: "Job" } && i.Next.OpCode.Code == Code.Ldc_I4_4).Offset,
        "Use the matching personal frame first and reject a chef even if the result names that body.");

    // 个人帧可能仍指向普通幽灵、通灵师或塔罗师。主动离体的通灵师仍有正数截止时间。
    var previous = viewer.Body.Instructions.Where(i => i.Offset > ordinary.Offset && i.Offset < active.Offset).ToArray();
    var jobs = previous.Where(i => i.Operand is FieldReference { DeclaringType.Name: "Frame", Name: "Job" }).ToArray();
    var until = previous.Single(i => i.Operand is FieldReference { DeclaringType.Name: "Frame", Name: "BoostUntil" });
    var medium = previous.Single(i => LoadInt(i) == 8);
    var reader = previous.Single(i => LoadInt(i) == 14);
    Require(jobs.Length == 2 && LoadInt(jobs[0].Next) == 5 && jobs[0].Next.Next.OpCode.Code == Code.Ceq &&
        ReadsSaved(jobs[1].Next, medium.Previous) && ReadsSaved(jobs[1].Next, reader.Previous) &&
        medium.Next.OpCode.Code is Code.Beq or Code.Beq_S && medium.Next.Operand is Instruction match && LoadInt(match) == 1 &&
        reader.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S && reader.Next.Operand is Instruction otherJob && LoadInt(otherJob) == 0 &&
        reader.Offset < until.Offset && otherJob.Offset < until.Offset &&
        until.Next.Operand is 0d && until.Next.Next.OpCode.Code == Code.Ceq &&
        ReadsSaved(active.Previous, active.Next) && active.Next.Next.OpCode.Code == Code.And,
        "Require a ghost or a first-death Medium or Tarot reader with a zero projection deadline.");

    // 换身先于新帧时，只接受指向本人刚接管鼠身的天使结果。
    static bool Rejects(Instruction branch) => branch.Operand is Instruction target &&
        target.OpCode.Code == Code.Ldc_I4_0 && target.Next.OpCode.Code == Code.Ret;
    var fallback = viewer.Body.Instructions.Where(i => i.Offset > active.Offset).ToArray();
    Require(fallback.Any(i => ResultField(i, "Card") && i.Next.Operand is (sbyte)15 &&
            i.Next.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S && Rejects(i.Next.Next)),
        "Only Angel may bridge a previous death frame.");
    var rat = fallback.Single(i => i.OpCode.Code == Code.Isinst && i.Operand is TypeReference { Name: "RatController" });
    foreach (var gate in new[] { active.Next.Next, rat, Calls(viewer, spawned)[0], Calls(viewer, hasControl)[0],
        Calls(viewer, localOwner)[0] })
        Require(gate.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && Rejects(gate.Next),
            "The revived rat must be spawned, controlled and owned locally in a role match.");
    var currentId = Calls(viewer, bodyId)[0];
    Require(ResultField(currentId.Next.Next, "Partner") && currentId.Next.Next.Next.OpCode.Code == Code.Ceq &&
        currentId.Next.Next.Next.Next.OpCode.Code == Code.Ret,
        "Match the local body against the new rat ID in the Angel result.");

    // 施牌者也可能是旁观者。只有真正平分饱食的两只鼠可以看到变化量。
    var involved = Method("TarotHud", "get_Involved");
    Require(involved.Body.Instructions.Any(i => ResultField(i, "Target")) &&
        involved.Body.Instructions.Any(i => ResultField(i, "Partner")) &&
        !involved.Body.Instructions.Any(i => ResultField(i, "Caster")),
        "Casting Lovers grants no access to personal changes unless the caster is one of the pair.");
    var lovers = Method("TarotHud", "Lovers");
    var guard = Calls(lovers, involved.FullName, hasThis: false)[0];
    var delta = lovers.Body.Instructions.Single(i => ResultField(i, "ShareDelta"));
    Require(guard.Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && guard.Next.Operand is Instruction participant &&
        participant.Offset <= delta.Offset && lovers.Body.Instructions.Any(i => i.Offset > guard.Offset &&
            i.Offset < participant.Offset && i.OpCode.Code == Code.Ret) &&
        lovers.Body.Instructions.Any(i => i.Offset > delta.Offset && i.OpCode.Code == Code.Neg),
        "Limit personal changes to participants and reverse the signed change for the partner.");
}

static void CheckPrivateBowls(ModuleDefinition plugin)
{
    // 协议测试覆盖各阶段的字段取值。交付件只在准备阶段写入三只真碗，只有鼠本人能收到藏身槽号。
    var rules = plugin.GetType("RatLab.Advanced.GambleRules");
    Require(rules.Fields.Single(f => f.Name == "PrepareSeconds").Constant is 5d &&
        rules.Fields.Single(f => f.Name == "ChaseSeconds").Constant is 2d,
        "Keep the five-second preparation window and a fresh two-second chase after lifting the correct bowl.");
    var secret = rules.Methods.Single(m => m.Name == "Secret");
    var phases = new[] { "Pending", "Hit", "Miss", "Timeout", "Cancelled", "Preparing", "Lifting", "Chasing", "Escaped" };
    var results = plugin.GetType("RatLab.Advanced.GambleResult").Fields.Where(f => f.IsLiteral).OrderBy(f => f.Constant);
    Require(results.Select(f => (f.Name, (int)f.Constant)).SequenceEqual(phases.Select((name, code) => (name, code))),
        "Preserve the wire codes for preparation, lifting, chasing and settlement.");
    Require(!rules.Interfaces.Any(i => i.InterfaceType.Name == "INetworkSerializeByMemcpy") &&
        secret.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "get_Phase" } &&
            i.Next.OpCode.Code == Code.Ldc_I4_5 && i.Next.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S) &&
        secret.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldarg_1 && i.Next.OpCode.Code == Code.Ldc_I4_2 &&
            i.Next.Next.OpCode.Code is Code.Beq or Code.Beq_S) &&
        secret.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "get_Answer" }),
        "Restrict the answer to the rat during preparation.");

    var match = plugin.GetType("RatLab.Advanced.Gamble/Match");
    var send = match.Methods.Single(m => m.Name == "Send");
    var notify = plugin.GetTypes().SelectMany(t => t.Methods).Single(m => m.HasBody && m.Body.Instructions.Any(i =>
        i.Operand is MethodReference { DeclaringType.Name: "Session", Name: "SendGamble" }));
    var reveal = Calls(notify, secret.FullName)[0];
    Require(notify.DeclaringType == match && reveal.Previous.OpCode.Code == Code.Ldarg_3 &&
        reveal.Next.OpCode.Code == Code.Stfld && reveal.Next.Operand is FieldReference { DeclaringType.Name: "GambleNotice", Name: "Bowl" },
        "Write the recipient-specific secret directly to the private notice.");
    foreach (var (slot, index) in new[] { ("Left", Code.Ldc_I4_1), ("Middle", Code.Ldc_I4_2), ("Right", Code.Ldc_I4_3) })
    {
        var store = notify.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { DeclaringType.Name: "GambleNotice" } f && f.Name == slot);
        Require(store.Previous.Operand is MethodReference { Name: "get_NetworkObjectId" } &&
            store.Previous.Previous.Operand is MethodReference { DeclaringType.Name: "BowlProps", Name: "Item" } &&
            store.Previous.Previous.Previous.OpCode.Code == index &&
            notify.Body.Instructions.Any(i => i.Offset < reveal.Offset && i.OpCode.Code == Code.Ldc_I4_5 &&
                i.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S && i.Next.Operand is Instruction skip && skip.Offset > store.Offset),
            $"Only send {slot}'s actual network ID in a preparation notice.");
    }
    var owners = Calls(send, match.Methods.Single(m => m.Name == "Owns").FullName, 2);
    var notices = Calls(send, notify.FullName, 2, notify.HasThis);
    foreach (var (index, seat, actor, side) in new[] { (0, "Cook", "ChefId", Code.Ldc_I4_1), (1, "Mouse", "RatId", Code.Ldc_I4_2) })
    {
        var role = notices[index].Previous.Previous;
        Require(owners[index].Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
            owners[index].Next.Operand is Instruction skip && skip.Offset > notices[index].Offset &&
            role.OpCode.Code == side && role.Previous.Operand is FieldReference id && id.Name == actor &&
            role.Previous.Previous.Previous.Operand is FieldReference to && to.Name == seat,
            $"Send {actor} only to the matching seat with its own bowl visibility.");
    }
}

static void CheckBowlRoom(ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name)
    {
        var target = Method(type, name);
        return Calls(from, target.FullName, hasThis: target.HasThis)[0];
    }
    const string player = "System.Boolean RatLab.Advanced.Gamble::Contains(PlayerController)";
    const string entered = "RatEnterable RatController::get_EnteredObject()";
    const string occupant = "RatController RatEnterable::get_EnteredBy()";
    const string lift = "System.Void PickUpInteractable::PickupServerRpc(Unity.Netcode.NetworkBehaviourReference,System.UInt64)";
    const string grab = "System.Void RatPickupInteractable::PickUpRatServerRpc(" +
        "Unity.Netcode.NetworkBehaviourReference,Unity.Netcode.NetworkBehaviourReference)";

    // 先搭场和生成真碗，再放下鼠的持物。双方拥有端都使用原身体，三只碗按本轮网络编号绑定。
    var start = Method("Gamble", "Start");
    var build = Call(start, "BowlProps", "Build");
    Require(Call(start, "BowlStage", "Ensure").Offset < build.Offset &&
        build.Offset < Call(start, "DuelGuard", "Release").Offset,
        "Prepare the room and its native bowls before releasing the rat's item.");
    Calls(Method("BowlProps", "Build"), "System.Void Unity.Netcode.NetworkObject::Spawn(System.Boolean)");
    var receive = Method("GambleView", "Receive");
    var clock = Calls(receive, "System.Double Unity.Netcode.NetworkTime::get_Time()")[0];
    Require(Call(receive, "LocalView", "TryGetActorFrame").Offset < clock.Offset &&
        receive.Body.Instructions.Any(i => i.Offset > clock.Offset && i.OpCode.Code == Code.Newobj &&
            i.Operand is MethodReference { DeclaringType.FullName: "RatLab.Advanced.GambleView/Viewer" }),
        "Check the current actor and server deadline before entering the bowl room.");
    var travel = Method("GambleView/Viewer", "Prepare");
    var sync = Call(travel, "BowlProps", "Sync");
    var ack = Call(travel, "Session", "ReadyGamble");
    foreach (string move in new[] { "MoveChef", "MoveRat" })
    {
        var enter = Call(travel, "DuelView", move);
        Require(sync.Offset < enter.Offset && enter.Offset < ack.Offset, $"Bind all three bowls before {move} and acknowledge after it.");
        Call(Method("GambleView/Viewer", "Leave"), "DuelView", move);
    }
    Require(Calls(travel, occupant)[0].Offset < ack.Offset && Calls(travel, entered)[0].Offset < ack.Offset,
        "Do not acknowledge the rat until both sides of the native occupancy agree.");
    var ready = Method("Gamble", "Ready");
    Calls(Method("Plugin", "ReadyGamble"), ready.FullName, hasThis: false);
    Calls(ready, Method("GambleRules", "Ready").FullName, 2);
    Require(new[] { "Cook", "Mouse", "ChefId", "RatId" }.All(field =>
        ready.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == field)) &&
        !ready.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "Open" }),
        "Match each acknowledgement to its owner and body without starting the round inside the callback.");
    var prepare = Method("Gamble", "Prepare");
    var open = Call(prepare, "GambleRules", "Open");
    Require(Call(prepare, "BowlProps", "Enter").Offset < open.Offset &&
        open.Offset < Call(prepare, "Gamble/Match", "Send").Offset,
        "Start the selection clock only after the host has placed the rat and accepted both acknowledgements.");
    Calls(Method("BowlProps", "Enter"), "System.Void RatEnterable::LetRatEnterServerRpc(Unity.Netcode.NetworkBehaviourReference)");
    Calls(Method("Gamble/Match", "get_Covered"), occupant);
    Calls(Method("Gamble/Match", "get_Covered"), entered);
    Call(Method("DuelGuard", "Enter"), "BowlProps", "Entering");
    Call(Method("DuelGun", "Drop"), "BowlProps", "Dropping");

    // 双方的物理步与输入共用暂停判定。猜碗仅准备阶段停住，决斗仅命中后停住。
    foreach (var (type, name) in new[] { ("Movement", "Control"), ("Movement", "Before"),
        ("Movement", "AfterInput"), ("ChefMovement", "Before") })
        Call(Method(type, name), "Movement", "Paused");
    var paused = Method("Movement", "Paused");
    foreach (var gate in new[] { paused, Method("PuppetView", "Look") })
        Require(Call(gate, "Gamble", "get_Phase").Next.OpCode.Code == Code.Ldc_I4_5,
            $"Restrict the wager freeze to preparation in {gate.FullName}.");
    Calls(paused, "System.Boolean RatLab.Advanced.Duel::Contains(PlayerController)", hasThis: false);
    Require(paused.Body.Instructions.Any(i => i.Operand is FieldReference { DeclaringType.Name: "DuelState", Name: "Phase" } &&
        LoadInt(i.Next) == 5), "Check for the hit phase before pausing duelists.");
    var wait = Method("GambleView", "WaitForRelease");
    var sample = Method("GambleView", "SampleMove");
    var latch = Method("GambleView", "AwaitMove");
    var control = Method("Movement", "Control");
    var moveInput = Calls(sample, "UnityEngine.Vector2 InputController::GetMove()")[0];
    static bool ClearLatch(Instruction i) => i.OpCode.Code == Code.Stsfld &&
        i.Operand is FieldReference { Name: "_waiting" } && i.Previous.OpCode.Code == Code.Ldnull;
    Require(Call(Method("GambleView/Viewer", "Apply"), "GambleView", "AwaitMove").Previous.OpCode.Code != Code.Ldnull &&
        latch.Body.Instructions.Any(i => i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { Name: "_waiting" } &&
            i.Previous.OpCode.Code == Code.Ldarg_0 && i.Offset < Calls(latch, sample.FullName, hasThis: false)[0].Offset) &&
        Calls(sample, "System.Boolean PlayerController::get_IsControlled()")[0].Offset < moveInput.Offset &&
        sample.Body.Instructions.Any(i => i.Offset > moveInput.Offset && i.Operand is 0f) &&
        sample.Body.Instructions.Any(ClearLatch) && Method("GambleView/Viewer", "Leave").Body.Instructions.Any(ClearLatch),
        "Sample the controlled rat's real input on entry and clear the latch on neutral input or exit.");
    var pending = Call(wait, "Gamble", "get_Phase").Next;
    Require(pending.OpCode.Code is Code.Brtrue or Code.Brtrue_S &&
        pending.Operand is Instruction other && other.OpCode.Code == Code.Ldc_I4_0 &&
        Calls(wait, entered)[0].Offset < Calls(wait, occupant)[0].Offset &&
        Calls(control, "System.Boolean UnityEngine.Time::get_inFixedTimeStep()", hasThis: false)[0].Offset <
            Calls(control, wait.FullName, hasThis: false)[0].Offset,
        "Only latch movement in the physics step while the rat is under its actual bowl.");
    foreach (string method in new[] { "Before", "AfterInput" })
    {
        var input = Method("Movement", method);
        Require(Calls(input, sample.FullName, hasThis: false)[0].Offset < Calls(input, wait.FullName, hasThis: false)[0].Offset,
            $"Check for released input before blocking carried-over movement in {method}.");
    }
    var actions = Method("CloakGuard", "PrepareInteractions");
    Call(actions, "Gamble", "CanLift");
    Call(actions, "Gamble", "CanCatch");
    var before = RequireHook(patches, lift, "HarmonyPrefix", "BowlProps").Handler;
    var after = RequireHook(patches, lift, "HarmonyFinalizer", "BowlProps").Handler;
    var state = before.Parameters.Single(p => p.Name == "__state");
    Require(state.IsOut && state.ParameterType is ByReferenceType output &&
        after.Parameters.Any(p => p.Name == "__state" && p.ParameterType.FullName == output.ElementType.FullName) &&
        after.Parameters.Any(p => p.Name == "__exception" && p.ParameterType.FullName == "System.Exception"),
        "Release bowl pickup authorization on both success and exception.");
    Call(before, "Gamble", "CanLift");
    Call(before, "BowlProps", "InReach");
    Require(Calls(after, occupant)[0].Offset < Call(after, "PropPickup", "Held").Offset &&
        after.Body.Instructions.Any(i => i.OpCode.Code == Code.Stsfld && i.Previous.OpCode.Code == Code.Ldnull &&
            i.Operand is FieldReference { Name: "_lifting" }),
        "Revoke the temporary lift permission and confirm both the vacated bowl and its new holder.");
    foreach (string action in new[] { "CanLift", "CanCatch" })
        Call(Method("Gamble", action), "GambleRules", action);
    var capture = RequireHook(patches, grab, "HarmonyPrefix", "CloakGuard").Handler;
    Require(capture.Body.Instructions.Any(i => i.Operand is MethodReference m && m.FullName == player) &&
        Call(capture, "Gamble", "CanCatch").Offset < Call(capture, "CloakGuard", "InReach").Offset,
        "Recheck the active chase and native grab reach on the host.");
    var tick = Method("Gamble", "Tick");
    Require(Call(tick, "BowlProps", "HeldBy").Offset < Call(tick, "GambleRules", "Lift").Offset &&
        Call(tick, "BowlProps", "Drop").Offset < Call(tick, "GambleRules", "FinishLift").Offset,
        "Resolve the real held bowl and put it down before allowing a chase.");
    var room = plugin.GetTypes().Where(t => t.FullName.StartsWith("RatLab.Advanced.Gamble", StringComparison.Ordinal) ||
        t.FullName.StartsWith("RatLab.Advanced.Bowl", StringComparison.Ordinal));
    Require(!room.SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
        .Any(i => i.Operand is MethodReference call && (call.FullName == grab || call.FullName == lift)) &&
        tick.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "get_HeldRat" }) &&
        tick.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "HeldByVar" }),
        "Require a manual native pickup and a separate confirmed two-way grab.");
    var finish = Method("Gamble", "Finish");
    var remove = Method("BowlProps", "Remove");
    Call(Method("BowlProps", "Clear"), "BowlProps", "Remove");
    var despawn = Call(remove, "BowlProps", "Despawn");
    Require(Call(remove, "BowlProps", "Leave").Offset < despawn.Offset &&
        Call(remove, "BowlProps", "PutDown").Offset < despawn.Offset,
        "Release the occupant and the holder before despawning each bowl.");
    Calls(Method("BowlProps", "PutDown"), "System.Void PickUpInteractable::Drop(PlayerController)");
    Calls(Method("BowlProps", "Despawn"), "System.Void Unity.Netcode.NetworkObject::Despawn(System.Boolean)");
    var settle = Call(finish, "Gamble/Match", "Send");
    Require(Call(finish, "BowlProps", "Clear").Offset < settle.Offset && settle.Offset < Call(finish, "BowlStage", "Clear").Offset,
        "Release the occupied bowl and settle both players before removing the room.");
}

static void CheckExile(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    var begin = Method("Exile", "Begin");
    var take = Method("Exile", "Take");
    Call(take, "Exiler", "get_Seconds");
    var cost = Calls(Method("Exile", "Finish"), Method("ExileState", "Cost").FullName)[0];
    Require(Call(Method("Exile", "Finish"), "Exiler", "get_MissPercent").Offset < cost.Offset,
        "Charge each miss with this round's number.");
    // 先放圈，圈里有鼠或亮着时沾到才带走。两条路都走 Take，选人时已查过能不能进场。
    var local = Method("Exile", "CanDrop");
    foreach (var source in new[] { local, begin })
        Require(Call(source, "DuelAim", "Ray").Offset < Call(source, "ExileAim", "Spot").Offset,
            "Both peers must check the sight line before placing the ring.");
    Call(Method("ExileAim", "Pick"), "ExileGuard", "CanEnter");
    Call(Method("Exile", "Watch"), "Exile", "Take");
    Require(Call(begin, "ExileAim", "Spot").Offset < Call(begin, "Exile", "Take").Offset &&
        Call(take, "ExileAim", "Pick").Offset < Call(take, "DuelGuard", "Release").Offset,
        "Check exile eligibility before releasing the item.");
    // 冷却由职业的 OnUse 返回 true 才开始。
    Call(Method("Exiler", "OnUse"), "Exile", "Begin");
    Require(Call(take, "DuelGuard", "Release").Offset < Calls(take, Method("Exiler", "Pull").FullName)[0].Offset,
        "Occupy the rat only after it let go of its item.");
    Calls(Method("Exile", "Finish"), Method("Exiler", "Return").FullName);
    foreach (string route in new[] { "RequestExile", "FromPlayer" })
        Call(Method("Session", route), "Plugin", "RequestExile");
    Call(Method("Session", "ValidRoles"), "Session", "ValidExile");
    Call(Method("Plugin", "RequestExile"), "Exile", "Report");
    var report = Method("Exile", "Report");
    Require(Calls(report, Method("ExileReport", "Matches").FullName)[0].Offset < Call(report, "Exile", "Finish").Offset,
        "Validate the active exile before settling the result.");
    var tick = Method("Exile", "Tick");
    var timeout = Call(tick, "Exile", "Finish");
    Require(Call(tick, "Exile", "get_Current").Offset < timeout.Offset && tick.Body.Instructions.Any(i =>
        i.Offset < timeout.Offset && i.OpCode.Code == Code.Ldsfld && i.Operand is FieldReference { Name: "_entered" }),
        "Only an entered, current exile may settle as a timeout.");
    var kinds = plugin.GetType("RatLab.Advanced.EffectKind").Fields;
    var finish = Method("Exile", "Finish");
    var notify = Call(finish, "Session", "Emit");
    var saveOwner = finish.Body.Instructions.Single(i => i.OpCode.Code == Code.Ldsfld &&
        i.Operand is FieldReference { Name: "_chefOwner" }).Next;
    var recipient = notify.Previous.Previous;
    bool toChef = (saveOwner.OpCode.Code, recipient.OpCode.Code) switch
    {
        (Code.Stloc_0, Code.Ldloc_0) or (Code.Stloc_1, Code.Ldloc_1) or
        (Code.Stloc_2, Code.Ldloc_2) or (Code.Stloc_3, Code.Ldloc_3) => true,
        (Code.Stloc or Code.Stloc_S, Code.Ldloc or Code.Ldloc_S) => saveOwner.Operand == recipient.Operand,
        _ => false
    };
    Require(kinds.Single(f => f.Name == "Patrol").Constant is 19 && kinds.Single(f => f.Name == "ExileFailed").Constant is 20 &&
        kinds.Single(f => f.Name == "NoCageSite").Constant is 21 && kinds.Single(f => f.Name == "ExileReturned").Constant is 22 &&
        toChef && notify.Previous?.OpCode.Code == Code.Newobj && notify.Previous.Operand is MethodReference
        { DeclaringType.FullName: "System.Nullable`1<System.UInt64>" } &&
        finish.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "Actor" } &&
            i.Previous.Operand is FieldReference { DeclaringType.Name: "ExileState", Name: "Chef" }),
        "Send one return notice addressed to the original chef and body.");

    // 两种回场共用一次单发。成功分支须绕过坐标写入与减冷却，不能在复位后重新取鼠的位置。
    var halve = Calls(finish, Method("Exiler", "HalveWait").FullName)[0];
    var chooseKind = finish.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "Kind" });
    Require(chooseKind.Previous.Operand is (sbyte)20 && chooseKind.Previous.Previous.Previous.Operand is (sbyte)22 &&
        halve.Previous.Operand is FieldReference { DeclaringType.Name: "Exile", Name: "_role" },
        "Distinguish failed and successful returns and shorten the cooldown of the role that banished the rat.");
    var positions = finish.Body.Instructions.Where(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "X" or "Y" or "Z" or "Yaw" }).ToArray();
    Require(positions.Length == 3 && new[] { "X", "Y", "Z" }.All(axis => positions.Any(i =>
        ((FieldReference)i.Operand).Name == axis && i.Previous.Operand is FieldReference
        { DeclaringType.Name: "ExileState" } src && src.Name == "Rat" + axis)) &&
        finish.Body.Instructions.Any(i => i.Offset > chooseKind.Offset && i.Offset < Math.Min(positions[0].Offset, halve.Offset) &&
            i.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Operand is Instruction skip &&
            skip.Offset > Math.Max(positions[^1].Offset, halve.Offset) && skip.Offset <= notify.Offset),
        "Only a failed exile may reveal the saved point and halve the remaining cooldown.");
    var half = Method("Exiler", "HalveWait").Body.Instructions;
    Require(half.Any(i => i.Operand is MethodReference { Name: "get_Wait" } && i.Next.Operand is 2f && i.Next.Next.OpCode.Code == Code.Div &&
        i.Next.Next.Next.Operand is MethodReference { Name: "set_Wait" }), "Halve only the wait that is left.");

    Call(Method("FieldEffects", "Play"), "NativeHud", "ExileReturned");
    var marker = Method("NativeHud", "ExileReturned");
    var left = Calls(marker, "System.Double System.Math::Min(System.Double,System.Double)", hasThis: false)[0];
    var alert = Call(marker, "NativeHud", "ReportPoint");
    var say = Call(marker, "NativeHud", "Notify");
    Require(left.Previous?.OpCode.Code == Code.Sub && left.Previous.Previous?.Previous?.Operand is 3d &&
        left.Offset < alert.Offset && marker.Body.Instructions.Any(i => i.Offset < alert.Offset &&
            i.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "Kind" } && i.Next.Operand is (sbyte)20) &&
        marker.Body.Instructions.Any(i => i.Offset > left.Offset && i.Offset < alert.Offset &&
            i.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Operand is Instruction skip &&
            skip.Offset > alert.Offset && skip.Offset < say.Offset) &&
        marker.Body.Instructions.Any(i => i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { Name: "_lastExileReturn" }) &&
        !finish.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name.Contains("Stun", StringComparison.Ordinal)),
        "Deduplicate returns, mark only failures for the remaining three-second window and never stun the rat.");
}

static void CheckGunRecall(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // 空手按下是召回，持枪仍须带准星射线。所有权、当前流派和能否召回由房主再检查。
    var press = Method("GunslingerView", "OnPress");
    var empty = Method("Duel", "CanRecall");
    const string clock = "System.Double RatLab.Advanced.Frame::GunRecallUntil";
    var offer = Method("GunslingerView", "CanRecall");
    Calls(offer, empty.FullName, hasThis: false);
    Calls(offer, Method("ChefChoice", "get_Pending").FullName, hasThis: false);
    Calls(offer, "Interactable PlayerController::GetCurrentInteractable()");
    var deadline = Method("GunslingerView", "get_RecallLeft");
    Require(deadline.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld && i.Operand is FieldReference { FullName: clock }),
        "Read the independent server deadline from the chef's own state.");
    foreach (string consumer in new[] { "OnPress", "OnTick", "Blocked", "Status", "Fill" })
        Require(Calls(Method("GunslingerView", consumer), offer.FullName, hasThis: false)[0].Offset <
            Calls(Method("GunslingerView", consumer), deadline.FullName)[0].Offset,
            $"Use the independent server deadline in {consumer} when the chef has empty hands.");
    Calls(press, Method("GunslingerView", "get_Stuck").FullName);
    Require(Method("GunslingerView", "Fill").Body.Instructions.Any(i => i.OpCode.Code == Code.Ldsfld && i.Operand is FieldReference
    { DeclaringType.Name: "Gunslinger", Name: "RecallCooldown" }), "Scale the recall meter by its own cooldown.");
    Require(Calls(press, offer.FullName, hasThis: false)[0].Offset < Call(press, "DuelAim", "TryRequest").Offset,
        "Decide on recall before aiming. Aiming still goes through DuelAim.");
    var used = Method("Gunslinger", "OnUse");
    Require(Calls(used, "Unity.Netcode.NetworkObject RatLab.API.RoleUse::get_Target()")[0].Offset <
        Math.Min(Calls(used, Method("Gunslinger", "Challenge").FullName)[0].Offset, Calls(used, Method("Gunslinger", "RecallGun").FullName)[0].Offset),
        "A press that names a rat is a challenge and never falls back to recall.");
    Calls(empty, "System.Boolean ChefController::get_IsHoldingItem()");
    Calls(empty, "PickUpInteractable PlayerController::get_HeldObject()");
    Calls(empty, "RatController ChefController::get_HeldRat()");
    Call(empty, "Duel", "get_State");
    Call(empty, "Exile", "get_State");
    var host = plugin.GetType("RatLab.Advanced.RoleRuntime").Methods.Single(m => m.Name == "Press" && m.Parameters.Count == 2);
    foreach (var (route, act) in new[] { (host, Method("RoleRun", "Press")) })
        Require(Calls(route, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0].Offset <
            Calls(route, act.FullName, hasThis: act.HasThis)[0].Offset, $"Resolve the player on the host before {act.Name}.");

    var recall = Method("Gunslinger", "RecallGun");
    var until = Method("Gunslinger", "get_RecallUntil");
    var spend = Method("Gunslinger", "set_RecallUntil");
    var granted = Call(recall, "DuelSupply", "Grant");
    Require(granted.Previous.OpCode.Code == Code.Ldc_I4_1 &&
        Call(Method("Gunslinger", "OnStart"), "DuelSupply", "Grant").Previous.OpCode.Code == Code.Ldc_I4_0,
        "Only an explicit recall may release a gun held by a ghost.");
    var paid = Calls(recall, spend.FullName, hasThis: false)[0];
    // 拾取的回调可能当场结束本局。扣冷却前再取一次厨师，收场以后取不到。
    var alive = recall.Body.Instructions.Last(i => i.Offset < paid.Offset &&
        i.Operand is MethodReference { FullName: "ChefController RatLab.API.RoleLogic::get_Chef()" });
    Require(Call(recall, "ChefChoice", "get_CanChange").Offset < granted.Offset &&
        Calls(recall, empty.FullName, hasThis: false)[0].Offset < granted.Offset &&
        Calls(recall, until.FullName, hasThis: false)[0].Offset < granted.Offset &&
        Call(recall, "RatStatus", "Interacting").Offset < granted.Offset &&
        granted.Offset < alive.Offset && alive.Offset < paid.Offset &&
        granted.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        granted.Next.Operand is Instruction failure && failure.OpCode.Code == Code.Ldc_I4_0 && failure.Next?.OpCode.Code == Code.Ret,
        "Charge only after a successful pickup in the same match, outside interactions and recall cooldown.");
    foreach (string free in new[] { "OnStart", "Challenge", "Entered", "Won" })
        Calls(Method("Gunslinger", free), spend.FullName, 0, hasThis: false);
    Require(!recall.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { Name: "_duelAt" }),
        "Recall must leave the duel's normal deadline alone.");
    var write = Method("ChefSkills", "Write");
    var timer = Calls(write, until.FullName, hasThis: false)[0];
    Require(timer.Next?.OpCode.Code == Code.Stfld && timer.Next.Operand is FieldReference { FullName: clock } &&
        write.Body.Instructions.Any(i => i.Offset < timer.Offset && i.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S &&
            i.Previous?.OpCode.Code == Code.Ldc_I4_6 && i.Operand is Instruction skip && skip.Offset > timer.Next.Offset),
        "Send the recall deadline only to the gunslinger.");
    foreach (string gate in new[] { "ValidOff", "ValidDuel" })
        Require(Method("Session", gate).Body.Instructions.Any(i => i.Operand is FieldReference { FullName: clock } &&
            i.Next?.Operand is 0d), $"Reject misplaced recall deadlines in {gate}.");
    Require(Call(Method("Session", "ValidDuel"), "Session", "ValidTime").Previous?.Operand is FieldReference { FullName: clock },
        "Reject non-finite and negative recall times in gunslinger frames.");

    // 持枪后，迟到的拿物和抓鼠不能把原枪顶掉。长按与点按仍能走装弹等原版交互。
    var allowed = Method("CloakGuard", "Allowed");
    Call(allowed, "ChefSkills", "get_HasGunslinger");
    Call(allowed, "DuelGun", "Held");
    foreach (string name in new[] { "Grab", "PickUp", "StartTimer", "Tap" })
    {
        var gate = Calls(Method("CloakGuard", name), allowed.FullName, hasThis: false)[0];
        Require(gate.Previous?.OpCode.Code == (name == "PickUp" ? Code.Ldc_I4_1 : Code.Ldc_I4_0) &&
            gate.Previous.Previous?.OpCode.Code == (name == "Grab" ? Code.Ldc_I4_1 : Code.Ldc_I4_0),
            $"Distinguish stale pickups and grabs from ordinary interactions in CloakGuard.{name}.");
    }
}

static void CheckDuelWarning(ModuleDefinition plugin, MethodDefinition begin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // 鼠的身体编号和收件连接都必须来自房主实际锁定的那只鼠。
    var target = Call(begin, "DuelAim", "Resolve");
    var check = Call(begin, "DuelGuard", "CanEnter");
    var actor = Calls(begin, "System.UInt64 Unity.Netcode.NetworkBehaviour::get_NetworkObjectId()")[0];
    var owner = Calls(begin, "System.UInt64 Unity.Netcode.NetworkBehaviour::get_OwnerClientId()")[0];
    var send = Call(begin, "Session", "Emit");
    Require(target.Offset < check.Offset && check.Offset < actor.Offset && ReadsSaved(target.Next, actor.Previous) &&
        ReadsSaved(target.Next, owner.Previous) && actor.Next?.Operand is FieldReference { Name: "Actor" } &&
        send.Previous?.OpCode.Code == Code.Newobj && send.Previous.Previous == owner &&
        begin.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "Kind" } && LoadInt(i.Previous) == 31) &&
        begin.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "Start" } &&
            i.Previous?.Operand is FieldReference { Name: "_pullAt" }),
        "Send the lock deadline and resolved rat ID only to that rat's owner.");

    Call(Method("FieldEffects", "Play"), "DuelWarning", "Receive");
    Call(Method("FieldEffects", "Clear"), "DuelWarningFlash", "Clear");
    var receive = Method("DuelWarning", "Receive");
    var show = Call(receive, "DuelWarningFlash", "Play");
    Require(Calls(receive, "System.Double Unity.Netcode.NetworkTime::get_Time()")[0].Offset < show.Offset &&
        Calls(receive, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()")[0].Offset < show.Offset &&
        Call(receive, "LocalView", "TryGetActorFrame").Offset < show.Offset &&
        show.Previous?.Operand is FieldReference { FullName: "System.Boolean SharedGameSettings::ThunderEnabled" },
        "Check the local actor and deadline and respect the game's flash setting.");
    var play = Method("DuelWarningFlash", "Play");
    var sound = Call(play, "DuelWarningFlash", "Sound");
    var input = Calls(play, "System.Void UnityEngine.UI.Graphic::set_raycastTarget(System.Boolean)")[0];
    Require(sound.Offset < input.Offset && input.Previous.OpCode.Code == Code.Ldc_I4_0,
        "Keep the local warning audible without a flash and leave the controls clickable.");
    var audio = Method("DuelWarningFlash", "Sound");
    var start = Calls(audio, "FMOD.RESULT FMOD.Studio.EventInstance::start()")[0];
    var release = Calls(audio, "FMOD.RESULT FMOD.Studio.EventInstance::release()")[0];
    Require(Calls(audio, "FMOD.RESULT FMOD.Studio.EventInstance::set3DAttributes(FMOD.ATTRIBUTES_3D)")[0].Offset < start.Offset &&
        Calls(audio, "FMOD.RESULT FMOD.Studio.EventInstance::setVolume(System.Single)")[0].Offset < start.Offset &&
        audio.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally &&
            h.TryStart.Offset <= start.Offset && start.Offset < h.TryEnd.Offset &&
            h.HandlerStart.Offset <= release.Offset && release.Offset < h.HandlerEnd.Offset),
        "Position and attenuate the local warning before playback and release the FMOD instance.");
}

static void CheckDuel(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // 按键、两条上报路径与房主复核。只查方法存在会漏掉已写好却没有接入的分支。
    var input = game.GetType("InputController").Methods.Single(m => m.Name == "GetSprintStarted");
    Calls(input, "System.Boolean UnityEngine.InputSystem.InputAction::WasPressedThisFrame()");
    Calls(Method("LocalView", "PressRole"), input.FullName);
    // 画面先答应，这一下才发出去。圈还在收紧时不再来一下，没瞄到就提示重来。
    var stage = Method("RoleStage", "Press");
    Require(stage.Body.Instructions.Single(i => i.OpCode.Code == Code.Newobj && i.Operand is MethodReference { DeclaringType.FullName: "System.Action" }).Offset <
        stage.Body.Instructions.Single(i => i.Operand is MethodReference { DeclaringType.Name: "IRoleWire", Name: "Press" }).Offset,
        "Ask the role's view before sending its press.");
    var pressed = Method("GunslingerView", "OnPress");
    var aim = Call(pressed, "DuelAim", "TryRequest");
    Require(Call(pressed, "DuelMark", "get_Lit").Offset < aim.Offset && aim.Offset < Call(pressed, "NativeHud", "DuelMiss").Offset,
        "Check the crosshair after the chef's key press and before sending a challenge.");
    // 平时的圈和按下的那一下都问 TrySelect，套着谁就是拉谁。
    var press = Method("DuelAim", "TryRequest");
    var local = Method("DuelAim", "TrySelect");
    Call(Method("DuelMark", "LateUpdate"), "DuelAim", "TrySelect");
    // 只有按着的时候才画，松开由 RoleStage 收。
    Call(Method("GunslingerView", "OnAim"), "DuelMark", "Preview");
    Call(Method("ExilerView", "OnAim"), "AimFx", "Preview");
    Call(Method("GamblerView", "OnAim"), "AimFx", "Preview");
    var hit = Method("DuelAim", "Hit");
    var select = Method("DuelAim", "Select");
    var touched = Method("DuelAim", "Touched");
    var reaches = Method("DuelAim", "Reaches");
    var held = Method("DuelGun", "Held");
    foreach (var check in new[] { Method("Duel", "CanChallenge"), Method("DuelGun", "Begin"), Method("DuelGun", "Ready") })
        Calls(check, held.FullName, hasThis: false);
    Calls(held, "PickUpInteractable PlayerController::get_HeldObject()");
    Calls(held, "PlayerController PickUpInteractable::get_HeldBy()");
    Calls(held, "System.Boolean UnityEngine.Component::TryGetComponent<GunInteractable>(!!0&)");
    var camera = Method("DuelAim", "TryView");
    Calls(local, camera.FullName, hasThis: false);
    var center = Calls(camera, "UnityEngine.Ray UnityEngine.Camera::ViewportPointToRay(UnityEngine.Vector3)")[0];
    Require(center.Previous?.OpCode.Code == Code.Newobj && center.Previous.Previous?.Operand is 0f &&
        center.Previous.Previous.Previous?.Operand is .5f && center.Previous.Previous.Previous.Previous?.Operand is .5f,
        "Use the actual center of the chef's camera.");
    var hostAim = Method("DuelAim", "Resolve");
    Call(local, "Duel", "CanChallenge");
    Call(hostAim, "Duel", "CanChallenge");
    var confirm = Calls(hostAim, reaches.FullName, 2, hasThis: false);
    var widened = Call(hostAim, "BeamRules", "HostReach");
    Require(Call(local, "DuelAim", "Ray").Offset < Call(local, "DuelAim", "Select").Offset &&
        Call(hostAim, "DuelAim", "Ray").Offset < confirm[0].Offset &&
        Call(hostAim, "BeamRules", "Radius").Offset < confirm[0].Offset &&
        confirm[0].Offset < widened.Offset && widened.Offset < confirm[1].Offset,
        "Both peers check sight. The host retries with network tolerance only after the original beam.");
    // 线和圈只在厨师本机闪。房主复核时不能再来一次，也没有别的地方能放。
    Require(plugin.Types.SelectMany(t => t.Methods).Where(m => m.HasBody && m != press).All(m =>
            !m.Body.Instructions.Any(i => i.Operand is MethodReference { DeclaringType.Name: "DuelMark", Name: "Fire" })) &&
        Call(press, "DuelAim", "TrySelect").Offset < Call(press, "DuelMark", "Fire").Offset,
        "Close the ring only on the shooting chef's own machine.");
    Calls(hit, touched.FullName, 0, hasThis: false);
    // 先查正中目标，球扫只给落空的线补候选。准星和决斗弹共用这一套，只差粗细。
    var query = Method("HitQuery", "Cast");
    Calls(hit, query.FullName, hasThis: false);
    foreach (var source in new[] { select, reaches })
        Require(Calls(source, hit.FullName, hasThis: false)[0].Offset < Calls(source, touched.FullName, hasThis: false)[0].Offset,
            "Give the rat under the crosshair priority over a nearby one.");
    var eligible = Method("DuelAim", "Eligible").FullName;
    Calls(select, eligible, hasThis: false);
    var sweep = Calls(touched, query.FullName, hasThis: false)[0];
    var checkedRat = Calls(touched, eligible, hasThis: false)[0];
    var edge = Calls(touched, "UnityEngine.Vector3 UnityEngine.Collider::ClosestPoint(UnityEngine.Vector3)")[0];
    var width = Calls(touched, Method("BeamRules", "Touches").FullName, hasThis: false)[0];
    var recheck = Calls(touched, hit.FullName, hasThis: false)[0];
    Require(sweep.Offset < checkedRat.Offset && checkedRat.Offset < edge.Offset && edge.Offset < width.Offset &&
        width.Offset < recheck.Offset, "Measure the exposed edge against the beam and trace it for cover.");
    var exposed = Method("DuelAim", "FindOpening");
    var sight = Calls(exposed, hit.FullName, 2, hasThis: false);
    Require(recheck.Offset < Calls(touched, exposed.FullName, hasThis: false)[0].Offset &&
        sight[1].Offset < Call(exposed, "BeamRules", "Touches").Offset,
        "After a covered edge, trace the midpoint and rim with the same visibility checks and verify the visible hit width.");
    // 在共享查询处核对 Unity 签名。满缓冲、遮挡和同样偏差下的选人与开枪由 DuelScenarios 对照。
    Calls(query, "System.Int32 UnityEngine.Physics::SphereCastNonAlloc(UnityEngine.Vector3,System.Single," +
        "UnityEngine.Vector3,UnityEngine.RaycastHit[],System.Single,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    Calls(query, "System.Int32 UnityEngine.Physics::RaycastNonAlloc(UnityEngine.Vector3,UnityEngine.Vector3," +
        "UnityEngine.RaycastHit[],System.Single,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    Calls(hit, "System.Boolean UnityEngine.Physics::Linecast(UnityEngine.Vector3,UnityEngine.Vector3," +
        "System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    foreach (string route in new[] { "Send", "SendTasks" })
        Call(Method("Plugin", "Broadcast"), "Session", route);
    // 是谁按的由连接查出来。开枪那条按连接找到这个人自己的职业，厨师取自职业，不取自包里。
    var request = plugin.GetType("RatLab.Advanced.RoleRuntime").Methods.Single(m => m.Name == "Press" && m.Parameters.Count == 2);
    Require(Calls(request, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0].Offset <
        Calls(request, Method("RoleRun", "Press").FullName)[0].Offset,
        "Resolve the current chef from the connection for both challenges and shots.");
    // 开局配枪排在全员的首份状态之后，三选一没定不发。
    var opening = Method("Gunslinger", "OnStart");
    Require(Call(opening, "ChefChoice", "get_CanChange").Offset < Call(opening, "DuelSupply", "Grant").Offset &&
        Call(Method("Plugin", "Broadcast"), "Session", "Send").Offset < Call(Method("Plugin", "Broadcast"), "RoleRuntime", "Launch").Offset,
        "Grant the opening gun once, after the identities are out and the choice is settled.");
    var challenge = Method("Gunslinger", "Challenge");
    var begin = Method("Duel", "Begin");
    // 按下时只锁定。圈收完再核对一次双方，真的进场才开始冷却。
    var arrive = Method("Duel", "Enter");
    Call(arrive, "Gunslinger", "get_Seconds");
    Call(arrive, "Gunslinger", "get_Rounds");
    Call(Method("Duel", "Finish"), "Gunslinger", "get_StunSeconds");
    Require(Call(challenge, "Duel", "Begin").Offset < Call(challenge, "ChefChoice", "Lock").Offset, "Settle the style only once the press has caught a rat.");
    CheckDuelWarning(plugin, begin);
    Call(Method("Duel", "Tick"), "Duel", "Enter");
    var allowed = Call(arrive, "DuelGuard", "CanEnter");
    var room = Call(arrive, "DuelStage", "Ensure");
    var armed = Call(arrive, "DuelGun", "Begin");
    var freed = Call(arrive, "DuelGuard", "Release");
    var entered = Method("Gunslinger", "Entered");
    static bool Spends(MethodDefinition method) => method.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { DeclaringType.Name: "Gunslinger", Name: "_duelAt" });
    Require(freed.Offset < Calls(arrive, entered.FullName)[0].Offset && Spends(entered) &&
        plugin.GetType("RatLab.Advanced.Gunslinger").Methods.Where(m => m.HasBody && Spends(m)).Select(m => m.Name).OrderBy(n => n)
            .SequenceEqual(new[] { "Entered", "Won" }),
        "Spend the cooldown only after entering the duel.");
    Calls(entered, "System.Single RatLab.API.RoleLogic::get_Cooldown()");
    // 两具身体归枪手占用，决斗一结束就还。
    Calls(entered, "System.Void RatLab.API.RoleLogic::Occupy(PlayerController)", 2);
    Calls(Method("Gunslinger", "Returned"), "System.Void RatLab.API.RoleLogic::Release(PlayerController)", 2);
    Calls(Method("Duel", "Finish"), Method("Gunslinger", "Returned").FullName);
    // 赢了减半的只是决斗那一份。
    var halved = Method("Gunslinger", "Won").Body.Instructions;
    Require(halved.Any(i => i.OpCode.Code == Code.Ldfld && i.Operand is FieldReference { Name: "_duelAt" } &&
        i.Next.Operand is MethodReference { Name: "get_Now" } && i.Next.Next.OpCode.Code == Code.Sub &&
        i.Next.Next.Next.Operand is 2d && i.Next.Next.Next.Next.OpCode.Code == Code.Div),
        "Halve only the duel cooldown left at settlement.");
    Require(Call(arrive, "DuelAim", "Eligible").Offset < allowed.Offset && allowed.Offset < room.Offset &&
        room.Offset < armed.Offset && armed.Offset < freed.Offset,
        "Only release the rat's item after validating both bodies, room and gun.");
    Call(Method("DuelGuard", "Release"), "RatStatus", "DropForMove");
    var fire = Method("Duel", "Fire");
    var shot = Call(fire, "DuelGun", "Fire");
    Require(Call(fire, "Duel", "Tick").Offset < shot.Offset && shot.Offset < Call(fire, "Duel", "Finish").Offset,
        "Check for timeout and disconnect before resolving the shot.");
    foreach (var (field, expected) in new[] { ("Target", "Gun"), ("Until", "Until"), ("Shot", "Ammo") })
        Require(fire.Body.Instructions.Any(i => i.Offset < shot.Offset && i.OpCode.Code == Code.Ldfld &&
            i.Operand is FieldReference { DeclaringType.Name: "DuelRequest" } key && key.Name == field &&
            i.Next?.Next?.Operand is FieldReference { DeclaringType.Name: "DuelState" } value && value.Name == expected &&
            i.Next.Next.Next?.OpCode.FlowControl == FlowControl.Cond_Branch),
            $"Check {field} against the current {expected} before firing.");
    Calls(Method("Duel", "get_Current"), "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", 2, hasThis: false);
    Call(Method("Gunslinger", "OnTick"), "Duel", "Tick");
    Call(Method("Gunslinger", "OnEnd"), "Duel", "Cancel");
    Call(Method("ChefSkills", "End"), "Duel", "Reset");
    Call(Method("Duel", "Reset"), "DuelGun", "Clear");
    var finish = Method("Duel", "Finish");
    var disarm = Call(finish, "DuelGun", "Disarm");
    var clear = Call(finish, "DuelGun", "Clear");
    Require(disarm.Offset < clear.Offset && finish.Body.Instructions.Any(i =>
        i.Offset < disarm.Offset && i.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S &&
        i.Previous?.OpCode.Code == Code.Ldc_I4_3 && i.Previous.Previous?.OpCode.Code == Code.Ldarg_0 &&
        i.Operand is Instruction skip && skip.Offset == clear.Offset),
        "Only a lost duel may drop the original gun before clearing the reservation.");
    // 原版 Drop 撤销双方持有关系并收回物权。确认放手后才允许把原枪同步到回场点。
    var release = Method("DuelGun", "Disarm");
    var drop = Calls(release, "System.Void PickUpInteractable::Drop(PlayerController)")[0];
    var holder = Calls(release, "PlayerController PickUpInteractable::get_HeldBy()")[0];
    var owned = Calls(release, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()")[0];
    var land = Calls(release, "System.Void UnityEngine.Transform::SetPositionAndRotation(" +
        "UnityEngine.Vector3,UnityEngine.Quaternion)")[0];
    var place = Calls(release, "System.Void Unity.Netcode.Components.NetworkTransform::Teleport(" +
        "UnityEngine.Vector3,UnityEngine.Quaternion,UnityEngine.Vector3)")[0];
    Require(Call(release, "DuelGun", "Ready").Offset < drop.Offset && drop.Offset < holder.Offset &&
        holder.Offset < owned.Offset && owned.Offset < land.Offset && land.Offset < place.Offset,
        "Release the same gun through the game and check ownership before placing it back in the restaurant.");
    // 末发命中时先锁定胜负、减冷却并发奖。留场结束才回程，回程不能再发一次。
    var hitPhase = fire.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { DeclaringType.Name: "DuelState", Name: "Phase" });
    var deadline = fire.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { DeclaringType.Name: "DuelState", Name: "Until" });
    var won = Calls(fire, Method("Gunslinger", "Won").FullName)[0];
    var reward = Call(fire, "DuelSupply", "Reward");
    Require(plugin.GetType("RatLab.Advanced.DuelPhase").Fields.Single(f => f.Name == "Hit").Constant is (byte)5 &&
        LoadInt(hitPhase.Previous) == 5 && hitPhase.Offset < deadline.Offset && deadline.Previous?.OpCode.Code == Code.Add &&
        deadline.Previous.Previous?.Operand is .3d && deadline.Offset < won.Offset && won.Offset < reward.Offset &&
        fire.Body.Instructions.Any(i => i.Offset > shot.Offset && i.Offset < hitPhase.Offset &&
            i.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Operand is Instruction skip && skip.Offset > reward.Offset),
        "A hit must start the 0.3 second freeze before granting the cooldown reduction and prize.");
    Calls(finish, Method("Gunslinger", "Won").FullName, 0);
    Calls(finish, Method("DuelSupply", "Reward").FullName, 0, hasThis: false);
    Require(Method("Duel", "Tick").Body.Instructions.Any(i => i.Operand == finish &&
        LoadInt(Argument(i, 0)) == 2 && i.Previous?.Operand is FieldReference { DeclaringType.Name: "DuelState", Name: "Until" }),
        "Return the winning pair at the hit deadline.");
    var inRoom = Method("DuelState", "get_InRoom");
    foreach (var path in new[] { Method("Session", "ValidDuel"), Method("Duel", "Fighting"), Method("DuelView", "Clear") })
        Calls(path, inRoom.FullName);
    var write = Method("ChefSkills", "Write");
    Require(write.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { FullName: "RatLab.Advanced.DuelState RatLab.Advanced.Frame::Duel" }),
        "Send the duel state in personal match frames.");
    Call(Method("NativeHud", "Draw"), "NativeHud", "DrawDuel");

    // 两种角色都由拥有端传送。鼠身还要更新外观，物品的原版对齐在传送之后。
    Call(Method("LocalView", "Receive"), "DuelView", "Receive");
    Call(Method("LocalView", "Draw"), "DuelView", "Tick");
    Call(Method("DuelView", "Tick"), "DuelView", "Clear");
    var receive = Method("DuelView", "Receive");
    var leave = Method("DuelView", "Leave");
    Call(receive, "DuelView", "Leave");
    Call(Method("DuelView", "Clear"), "DuelView", "Leave");
    Call(receive, "DuelStage", "Ensure");
    // 首份状态可能比本局数值先到，倒计时圈等数值到了再画。
    var signs = Method("DuelView", "ShowSigns");
    Calls(receive, signs.FullName, 2, hasThis: false); // 进入决斗和命中后更新回程时刻。
    Calls(Method("DuelView", "Tick"), signs.FullName, hasThis: false);
    Call(signs, "Gunslinger", "get_HasNumbers");
    foreach (var (side, name) in new[] { (signs, "Show"), (leave, "Return") })
        Require(Calls(side, Method("AwaySign", name).FullName, 2, hasThis: false)
            .Select(i => (Argument(i, 0).Next.Operand as FieldReference)?.Name).SequenceEqual(new[] { "Chef", "Rat" }),
            $"Mark both duelists' places with AwaySign.{name}.");
    Call(Method("Exile", "Receive"), "Exile", "ShowSign");
    Call(Method("Exile", "ShowSign"), "AwaySign", "Show");
    Call(Method("FieldEffects", "Play"), "AwaySign", "Receive");
    Call(Method("LocalView", "Draw"), "AwaySign", "Tick");
    Call(leave, "DuelStage", "Clear");
    Call(leave, "DuelView", "Retreat");
    Call(Method("DuelView", "MoveChef"), "DuelView", "SnapArms");
    foreach (var (role, transforms) in new[] { ("Chef", 1), ("Rat", 2) })
    {
        string actor = role + "Controller";
        var move = Method("DuelView", "Move" + role);
        const string owner = "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()";
        foreach (var route in new[] { receive, leave })
            Require(Calls(route, owner)[0].Offset < Calls(route, move.FullName, hasThis: false)[0].Offset,
                $"Check ownership before moving the {role}.");
        Calls(move, "System.Void PlayerController::TeleportTo(UnityEngine.Vector3,UnityEngine.Quaternion)");
        Call(move, "DuelView", "SnapCamera");
        var teleport = game.GetType(actor).Methods.Single(m => m.Name == "TeleportTo");
        var sync = Calls(teleport, "System.Void Unity.Netcode.Components.NetworkTransform::Teleport(" +
            "UnityEngine.Vector3,UnityEngine.Quaternion,UnityEngine.Vector3)", transforms);
        Require(teleport.IsVirtual && !teleport.IsNewSlot &&
            sync[^1].Offset < Calls(teleport, "System.Void PickUpInteractable::HardSetPosition()")[0].Offset,
            $"Recheck held-item alignment after {actor} teleport.");
    }
    foreach (var (type, method, field, value) in new[]
    {
        ("ChefController", "SnapArms", "leftArmTarget", "UnityEngine.Vector3"),
        ("ChefController", "SnapArms", "rightArmTarget", "UnityEngine.Vector3"),
        ("RatController", "MoveRat", "startJumpY", "System.Single"),
        ("RatController", "MoveRat", "inputJumpStart", "System.Boolean"),
        ("RatController", "MoveRat", "inputJumpEnd", "System.Boolean"),
        ("GameCamera", "SnapCamera", "camYaw", "System.Single"),
        ("GameCamera", "SnapCamera", "camVelo", "UnityEngine.Vector3")
    })
    {
        var member = game.GetType(type).Fields.Single(f => f.Name == field);
        Require(member.IsPrivate && !member.IsStatic && !member.IsInitOnly && member.FieldType.FullName == value &&
            Method("DuelView", method).Body.Instructions.Any(i => i.OpCode.Code == Code.Ldstr &&
                i.Operand as string == field && i.Next?.Operand is GenericInstanceMethod { Name: "FieldRefAccess" } bind &&
                bind.GenericArguments[0].FullName == type && bind.GenericArguments[1].FullName == value),
            $"Duel travel requires a writable {type}.{field} of type {value}.");
    }
    var align = RequireHook(patches, "System.Void PickUpInteractable::FixedUpdate()", "HarmonyPrefix", "DuelGuard");
    Require(align.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        Calls(align.Original, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()")[0].Offset <
        Calls(align.Original, "System.Void PickUpInteractable::UpdateTargetPosAndRot()")[0].Offset,
        "Block stale item alignment on the previous owner before physics moves the item.");
    var enter = RequireHook(patches, "System.Void RatEnterable::LetRatEnterServerRpc(Unity.Netcode.NetworkBehaviourReference)",
        "HarmonyPrefix", "DuelGuard");
    var thunder = RequireHook(patches, "System.Void GameCamera::DoThunder()", "HarmonyPrefix", "DuelGuard");
    Require(enter.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        thunder.Handler.ReturnType.MetadataType == MetadataType.Boolean,
        "Block late container requests and thunder only for duelists.");
    Calls(enter.Original, "System.Void RatEnterable::set_EnteredBy(RatController)");
    foreach (var gate in new[] { align.Handler, enter.Handler, thunder.Handler, Method("Jobs", "TryUse"),
        Method("Swap", "Movable"), Method("CloakGuard", "PrepareInteractions") })
        Calls(gate, "System.Boolean RatLab.Advanced.Duel::Contains(PlayerController)", hasThis: false);
    Call(Method("Movement", "Control"), "Duel", "Stunned");
    Call(Method("Movement", "Before"), "Movement", "RunDuel");
    var run = Method("Movement", "RunDuel");
    var limit = Calls(run, "UnityEngine.Vector3 UnityEngine.Vector3::ClampMagnitude(UnityEngine.Vector3,System.Single)",
        hasThis: false)[0];
    Require(run.Body.Instructions.Any(i => i.Offset < limit.Offset && i.Operand is 3f && i.Next?.Next?.OpCode.Code == Code.Mul),
        "The duel rat must target three metres per second before limiting acceleration.");
    var build = Method("DuelStageRoom", "Build");
    var cover = Method("DuelStageRoom", "Cover");
    Call(Method("DuelStage", "Ensure"), "DuelStageRoom", "Build");
    var makeCover = Call(build, "DuelStageRoom", "Cover");
    Require(cover.Parameters.Count == 4 && build.Body.Instructions
        .Where(i => i.Offset < makeCover.Offset && i.OpCode.Code == Code.Ldstr)
        .Select(i => i.Operand as string).TakeLast(3).SequenceEqual(new[] { "barrel (1)", "preptable (3)", "box_big (1)" }),
        "Pass the restaurant barrel, long prep table and box to the shared duel layout in order.");
    Require(cover.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldstr && i.Next?.Operand is MethodReference { Name: "Find" })
        .Select(i => i.Operand as string).SequenceEqual(new[] { "Cylinder.193", "Cube.146", "Cube.147", "Cube.581" }),
        "Keep the barrel hoops, both table parts and the box lid in the duel room.");
    // 两侧桶各一处调用，中央桌面、桌腿和下层板各一处，前方两摞箱子共用箱身、箱盖两处。
    var panels = Calls(cover, Method("DuelStageRoom", "Panel").FullName, 7, hasThis: false);
    var table = cover.Body.Instructions.Where(i => i.Offset > panels[1].Offset && i.Offset < panels[4].Offset);
    Require(table.Select(i => i.Operand).OfType<float>().SequenceEqual(new[]
    {
        0f, 1.05f, 1.62f, 1.2f, .178f, 2.1f,
        0f, .54f, 1.62f, 1.11f, 1.08f, 2f,
        0f, .4f, 1.62f, 1.13f, .1f, 2.03f
    }), "Keep the original centre table dimensions and 35 cm clearance underneath.");
    Require(thunder.Original.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { FullName: "System.Single GameCamera::Screenshake" }),
        "Recheck the camera shake from thunder.");
}

static void CheckDuelGun(List<Hook> patches)
{
    Hook Gun(string name) =>
        RequireHook(patches, "System.Void GunInteractable::" + name, "HarmonyPrefix", "DuelGun");
    var update = RequireHook(patches, "System.Void GunInteractable::Update()", "HarmonyPrefix", "DuelSupply");
    var fire = Gun("CompleteInstantInteraction(PlayerController)");
    var shoot = Gun("ShootServerRpc(UnityEngine.Vector3,UnityEngine.Vector3,System.UInt64)");
    var effect = Gun("GunEffectClientRpc(UnityEngine.Vector3)");
    var text = RequireHook(patches, "System.String GunInteractable::GetText(PlayerController)", "HarmonyPrefix", "DuelGun");
    var drop = RequireHook(patches, "System.Void PickUpInteractable::DropServerRpc(Unity.Netcode.NetworkBehaviourReference)",
        "HarmonyPrefix", "DuelGun");
    var pickup = RequireHook(patches, "System.Void PickUpInteractable::PickupServerRpc(" +
        "Unity.Netcode.NetworkBehaviourReference,System.UInt64)", "HarmonyPrefix", "DuelGun");
    var manual = RequireHook(patches, "System.Void PickUpInteractable::CompleteInstantInteraction(PlayerController)",
        "HarmonyPrefix", "DuelSupply");
    var reload = RequireHook(patches, "System.Void ReloadGunInteractable::LoadGunServerRpc(" +
        "Unity.Netcode.NetworkBehaviourReference)", "HarmonyPrefix", "DuelGun");
    var inRoom = fire.Handler.DeclaringType.Methods.Single(m => m.Name == "InRoom");
    Calls(inRoom, "System.Boolean RatLab.Advanced.DuelState::get_InRoom()");
    foreach (var gate in new[] { fire, effect, text, pickup, reload, shoot, drop })
    {
        Require(gate.Handler.ReturnType.MetadataType == MetadataType.Boolean,
            $"Expected a conditional prefix for the current duel gun: {gate.Original.FullName}.");
        if (gate != shoot && gate != drop)
            Calls(gate.Handler, inRoom.FullName, hasThis: false);
    }
    foreach (var guard in new[] { inRoom, shoot.Handler, drop.Handler })
        Require(guard.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld &&
            i.Operand is FieldReference { FullName: "System.UInt64 RatLab.Advanced.DuelState::Gun" }),
            $"Check the current gun before blocking an ordinary interaction: {guard.FullName}.");
    Calls(shoot.Handler, "Unity.Netcode.NetworkTime Unity.Netcode.NetworkManager::get_ServerTime()");
    // 失败时只允许原枪当前持有人放手。决斗中还要拦住参赛者的迟到请求。
    Calls(drop.Handler, "System.Boolean Unity.Netcode.NetworkBehaviourReference::TryGet<PlayerController>(!!0&,Unity.Netcode.NetworkManager)", 2);
    Calls(drop.Handler, "PlayerController PickUpInteractable::get_HeldBy()");
    Calls(drop.Handler, "PickUpInteractable PlayerController::get_HeldObject()");
    Calls(drop.Handler, "System.Boolean RatLab.Advanced.Duel::Contains(PlayerController)", hasThis: false);

    // 拿枪本身有一条独立的成就路径。只在开局配枪和召回自动装备时抑制持有人变化。
    Calls(manual.Original, pickup.Original.FullName);
    const string holder = "PlayerController GunInteractable::lastHeldBy";
    var previous = update.Original.Body.Instructions.Single(i => LoadsField(i, holder));
    var award = Calls(update.Original, "System.Void GameManager::UnlockSteamAchievement(System.String)", hasThis: false)[0];
    Require(update.Handler.Parameters.Any(p => p.Name == "___lastHeldBy" && p.ParameterType.IsByReference) &&
        previous.Next?.Operand is MethodReference { Name: "op_Inequality" } &&
        previous.Next.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        previous.Next.Next.Operand is Instruction skip && skip.Offset > award.Offset &&
        award.Previous?.Operand is "ACH_COWBOY",
        "Recheck the gun pickup achievement and the lastHeldBy guard.");
    Calls(update.Handler, "PlayerController PickUpInteractable::get_HeldBy()");

    // 原版开火和网络分发都必须经过拦截点。原版命中会发击杀、帽子、成就和计分。
    var gun = shoot.Original.DeclaringType;
    var dispatch = gun.Methods.Single(m => m.Name.StartsWith("__rpc_handler_", StringComparison.Ordinal) &&
        m.Body.Instructions.Any(i => i.Operand is MethodReference r && r.FullName == shoot.Original.FullName));
    Calls(dispatch, shoot.Original.FullName);
    Calls(fire.Original, "UnityEngine.Ray UnityEngine.Camera::ViewportPointToRay(UnityEngine.Vector3)");
    Calls(fire.Original, shoot.Original.FullName);
    Require(shoot.Original.CustomAttributes.Any(a => a.AttributeType.FullName == "Unity.Netcode.ServerRpcAttribute") &&
        effect.Original.CustomAttributes.Any(a => a.AttributeType.FullName == "Unity.Netcode.ClientRpcAttribute"),
        "Recheck the native shot and the separate client effect.");
    Calls(shoot.Original, "System.Void RatController::KillMeServerRpc()");
    Calls(shoot.Original, "System.Void GameManager::UpdateScoreDataChefServerRpc(System.UInt64,ScoreDataField_Chef,System.Int32)");
    var plugin = shoot.Handler.Module;
    var hit = plugin.GetType("RatLab.Advanced.DuelAim").Methods.Single(m => m.Name == "Hit");
    var touched = hit.DeclaringType.Methods.Single(m => m.Name == "Touched");
    foreach (var ray in new[] { shoot.Original, hit, touched })
    {
        Calls(ray, "!!0 UnityEngine.Component::GetComponentInParent<RatController>()");
        Require(ray.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld &&
            i.Operand is FieldReference { FullName: "UnityEngine.LayerMask GunInteractable::ShootMask" }) &&
            Calls(ray, "System.Boolean UnityEngine.Component::CompareTag(System.String)")[0].Previous?.Operand is "GunHitbox",
            "Recheck the native gun mask and rat hitbox tag.");
    }
    var duel = plugin.Types.Where(t => t.Name.StartsWith("Duel", StringComparison.Ordinal))
        .SelectMany(t => t.Methods).Where(m => m.HasBody);
    foreach (var method in duel.Append(effect.Original))
        Require(!method.Body.Instructions.Any(i => i.Operand is MethodReference call &&
            call.Name is "ShootServerRpc" or "KillMeServerRpc" or "UnlockHatServerRpc" or "UnlockSteamAchievement" or
                "UnlockSteamAchievementForClientRpc" or "UpdateScoreDataChefServerRpc"),
            $"Duel shots must not invoke native kills, scoring or unlocks: {method.FullName}.");
    var trigger = plugin.GetType("RatLab.Advanced.GunslingerView").Methods.Single(m => m.Name == "Shoot");
    Calls(fire.Handler, "System.Boolean RatLab.Advanced.DuelAim::TryView(ChefController,RatLab.Advanced.DuelRequest&)",
        hasThis: false);
    Calls(fire.Handler, trigger.FullName, hasThis: false);
    var resolve = shoot.Handler.DeclaringType.Methods.Single(m => m.Name == "Fire");
    var rayCheck = hit.DeclaringType.Methods.Single(m => m.Name == "Ray");
    var impact = Calls(resolve, hit.DeclaringType.Methods.Single(m => m.Name == "Reaches").FullName, hasThis: false)[0];
    Require(resolve.Body.Instructions.Any(i => i.Offset < impact.Offset && i.Operand is .08f),
        "Duel bullets forgive eight centimeters, not the width of the aim.");
    Calls(resolve, hit.DeclaringType.Methods.Single(m => m.Name == "Select").FullName, 0, hasThis: false);
    Require(Calls(resolve, rayCheck.FullName, hasThis: false)[0].Offset < impact.Offset &&
        impact.Offset < Calls(resolve, effect.Original.FullName)[0].Offset,
        "Validate the shot and find its impact before invoking the client effect.");
    // 原版装填依然一次一枚。决斗命中奖励两枚，未装进原枪的部分才生成实体弹。
    var supply = update.Handler.DeclaringType;
    var grant = supply.Methods.Single(m => m.Name == "Grant");
    var reward = supply.Methods.Single(m => m.Name == "Reward");
    var restaurant = pickup.Handler.DeclaringType.Methods.Single(m => m.Name == "RestaurantGun");
    Calls(pickup.Handler, restaurant.FullName, hasThis: false);
    Calls(drop.Handler, restaurant.FullName, hasThis: false);
    Calls(restaurant, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()");
    Calls(restaurant, "System.Boolean RatLab.Advanced.ChefSkills::get_HasGunslinger()", hasThis: false);
    Calls(restaurant, "System.Boolean UnityEngine.Component::TryGetComponent<GunInteractable>(!!0&)");
    var owner = Calls(pickup.Handler, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()")[0];
    var heldBy = Calls(pickup.Handler, "PlayerController PickUpInteractable::get_HeldBy()")[0];
    var id = Calls(pickup.Handler, "System.UInt64 Unity.Netcode.NetworkBehaviour::get_OwnerClientId()")[0];
    var canPickUp = Calls(pickup.Handler, "System.Boolean Interactable::CanBeInteractedBy(PlayerController)")[0];
    Require(owner.Offset < heldBy.Offset && heldBy.Offset < id.Offset && id.Offset < canPickUp.Offset &&
        canPickUp.OpCode.Code == Code.Callvirt && id.Next?.OpCode.Code == Code.Ldarg_2,
        "Recheck ownership, holder, requesting player and native pickup eligibility before a late gun pickup.");
    var find = Calls(grant, "!!0[] UnityEngine.Object::FindObjectsByType<GunInteractable>(UnityEngine.FindObjectsSortMode)",
        hasThis: false)[0];
    var owned = Calls(grant, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()")[0];
    var holders = Calls(grant, "PlayerController PickUpInteractable::get_HeldBy()", 2);
    var ghost = holders[0].Next;
    var held = Calls(grant, "System.Boolean RatLab.Advanced.PropPickup::Held(PlayerController,PickUpInteractable)",
        hasThis: false)[0];
    var controlled = Calls(grant, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    var release = Calls(grant, "System.Void PickUpInteractable::Drop(PlayerController)")[0];
    bool SkipRelease(Instruction branch) => branch.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        branch.Operand == owned.Previous;
    Require(holders[0].Previous.Previous.Previous.OpCode.Code == Code.Ldarg_2 && SkipRelease(holders[0].Previous.Previous) &&
        ghost.OpCode.Code == Code.Isinst && ghost.Operand is TypeReference { Name: "GhostController" } &&
        grant.Body.Instructions.Any(i => i.Offset > ghost.Offset && i.Offset < held.Offset && SkipRelease(i)) &&
        held.Offset < controlled.Offset && controlled.Offset < release.Offset && ReadsSaved(ghost.Next, release.Previous) &&
        release.Offset < owned.Offset,
        "Only release the currently controlled ghost's gun on recall. Leave a living rat's gun in its hands.");
    var free = holders[1];
    var take = Calls(grant, pickup.Original.FullName)[0];
    var confirm = Calls(grant, "GunInteractable RatLab.Advanced.DuelGun::Held(ChefController)", hasThis: false)[0];
    Require(grant.ReturnType.MetadataType == MetadataType.Boolean && find.Offset < holders[0].Offset && owned.Offset < free.Offset &&
        free.Offset < take.Offset && take.Offset < confirm.Offset &&
        grant.Body.Instructions.Any(i => i.Offset > find.Offset && i.Offset < holders[0].Offset &&
            i.Operand is MethodReference { FullName: "System.Boolean UnityEngine.Object::op_Implicit(UnityEngine.Object)" } &&
            i.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Next.Next?.OpCode.Code == Code.Ldc_I4_0 &&
            i.Next.Next.Next?.OpCode.Code == Code.Ret) &&
        confirm.Next?.Next?.Operand is MethodReference { FullName: "System.Boolean UnityEngine.Object::op_Equality(UnityEngine.Object,UnityEngine.Object)" },
        "Reject a second gun, recheck ownership and empty hands, then confirm receipt of the same physical gun.");
    Calls(grant, drop.Original.FullName, 0);
    Calls(grant, "System.Void Unity.Netcode.NetworkObject::Spawn(System.Boolean)", 0);
    foreach (var method in duel.Where(m => m != reward))
        Require(!method.Body.Instructions.Any(i => i.Operand is FieldReference
        { DeclaringType.Name: "GunInteractable", Name: "BulletCountVar" }),
            $"Keep restaurant bullets separate from duel ammunition: {method.FullName}.");
    Instruction LoadAmmo(MethodDefinition method)
    {
        var load = Calls(method, "System.Void Unity.Netcode.NetworkVariable`1<System.Int32>::set_Value(!0)")[0];
        Require(load.Previous?.OpCode.Code == Code.Add &&
            method.Body.Instructions.Any(i => i.Offset < load.Offset && i.OpCode.Code == Code.Ldfld &&
                i.Operand is FieldReference { DeclaringType.Name: "GunInteractable", Name: "BulletCountVar" }),
            $"Recheck the addition to ordinary ammunition in {method.FullName}.");
        return load;
    }
    Require(LoadAmmo(reload.Original).Previous.Previous.OpCode.Code == Code.Ldc_I4_1,
        "One stock reload must still consume and load one physical bullet.");
    var loaded = LoadAmmo(reward);
    var cap = Calls(reward, "System.Int32 System.Math::Min(System.Int32,System.Int32)", hasThis: false)[0];
    Require(supply.Fields.Single(f => f.Name == "RewardRounds").Constant is 2 &&
        cap.Previous?.OpCode.Code == Code.Sub && cap.Offset < loaded.Offset &&
        reward.Body.Instructions.Any(i => i.Offset < cap.Offset && i.Operand is int.MaxValue &&
            i.Previous?.OpCode.Code == Code.Ldc_I4_2), "Cap the two-round prize at the remaining integer capacity.");
    var sound = Calls(reward, "System.Void ReloadGunInteractable::PlayLoadGunSoundClientRpc()")[0];
    var spawn = Calls(reward, "System.Void Unity.Netcode.NetworkObject::Spawn(System.Boolean)")[0];
    var takeBullet = Calls(reward, pickup.Original.FullName)[0];
    Require(loaded.Offset < sound.Offset && sound.Offset < spawn.Offset && spawn.Offset < takeBullet.Offset &&
        reward.Body.Instructions.Any(i => i.Offset > takeBullet.Offset && i.OpCode.Code == Code.Sub &&
            i.Previous?.Previous?.OpCode.Code == Code.Ldc_I4_2 &&
            i.Previous.OpCode.Code == loaded.Previous.Previous.OpCode.Code &&
            i.Next?.OpCode.Code is Code.Blt or Code.Blt_S && i.Next.Operand is Instruction loop && loop.Offset < spawn.Offset),
        "Play one reload sound and spawn only two minus the loaded rounds.");
}

static void CheckMoleEyes(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);

    // 只广播本次传送的截止时间。标记可以持续更久，厨师也可能提前落地。
    var report = Method("Shepherd", "Report");
    var deadline = Calls(report, Method("ShepherdJump", "Until").FullName, hasThis: false)[0];
    var eyes = Method("MoleRole", "ReportEyes");
    var notify = Calls(report, eyes.FullName)[0];
    var send = eyes.Body.Instructions.Single(i => i.Operand is GenericInstanceMethod { Name: "SignalAll" });
    Require(ReadsSaved(deadline.Next, notify.Previous) &&
        LoadInt(Argument(send, 1)) == 1 && ((GenericInstanceMethod)send.Operand).GenericArguments.Single().MetadataType == MetadataType.Double,
        "Broadcast the jump deadline to all players as mole signal 1.");

    var receive = Method("MoleEyes", "Receive");
    var code = Calls(receive, "System.Byte RatLab.API.RoleSignal::get_Code()")[0];
    Require(Method("MoleRole", "get_Info").Body.Instructions.Any(i => i.OpCode.Code == Code.Ldftn &&
            i.Operand is MethodReference handler && handler.FullName == receive.FullName) &&
        LoadInt(code.Next) == 1 && receive.Body.Instructions.Any(i =>
            i.Operand is GenericInstanceMethod { DeclaringType.Name: "RoleSignal", Name: "Read" } read &&
            read.GenericArguments.Single().MetadataType == MetadataType.Double),
        "Receive the mole's red-eye deadline as one double on every peer.");
    var tick = Method("MoleEyes", "Tick");
    Calls(Method("LocalView", "Draw"), tick.FullName, hasThis: false);
    Calls(tick, Method("MoleEyes", "Reset").FullName, hasThis: false);
}

static void CheckMoleTransfer(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // 策反只换身份。厨师继续抱着同一只鼠，松手走原版交互。
    var recruit = Method("Shepherd", "Begin");
    var replace = Method("Jobs", "BecomeMole");
    Require(!new[] { recruit, replace }.SelectMany(m => m.Body.Instructions).Any(i =>
        i.Operand is MethodReference { DeclaringType.Name: "Capture", Name: "TryEscape" } or
            MethodReference { DeclaringType.Name: "RatPickupInteractable", Name: "DropRatServerRpc" or "DropRatAndTeleportServerRpc" }),
        "Keep the recruited rat in the chef's hands until a native release.");
    var assign = Calls(recruit, replace.FullName, hasThis: false)[0];
    var held = Calls(recruit, "RatController ChefController::get_HeldRat()")[0];
    var holder = Calls(recruit, "System.Boolean Unity.Netcode.NetworkBehaviourReference::TryGet<ChefController>" +
        "(!!0&,Unity.Netcode.NetworkManager)")[0];
    Require(held.Offset < holder.Offset && holder.Offset < assign.Offset &&
        recruit.Body.Instructions.Any(i => i.Offset > held.Offset && i.Offset < holder.Offset &&
            i.Operand is FieldReference { DeclaringType.Name: "RatController", Name: "HeldByVar" }) &&
        recruit.Body.Instructions.Any(i => i.Offset > holder.Offset && i.Offset < assign.Offset &&
            i.Previous.OpCode.Code == Code.Ldarg_0 && i.Operand is MethodReference { Name: "op_Inequality" }),
        "Verify that the held rat points back to the recruiting chef before changing roles.");
    var eligible = Method("Shepherd", "CanRecruitHeld");
    var vacancy = Method("Shepherd", "CanChangeOwner");
    Call(eligible, "Shepherd", "get_CanRecruit");
    Call(Method("Shepherd", "get_CanRecruit"), "Shepherd", "CanChangeOwner");
    Call(vacancy, "Shepherd", "Disconnected");
    Call(vacancy, "Shepherd", "Down");
    Require(Calls(recruit, eligible.FullName, hasThis: false)[0].Offset < assign.Offset &&
        Call(recruit, "Shepherd", "HasTeammate").Offset < assign.Offset &&
        recruit.Body.Instructions.Any(i => i.Offset > assign.Offset &&
            i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { Name: "_owner" }),
        "Check the vacancy, the held rat and the remaining opposition before recruiting.");
    Call(recruit, "ShepherdJump", "Close");
    Call(Method("Jobs", "Assigned"), "Shepherd", "IsMole");
    Require(!replace.Body.Instructions.Any(i =>
        i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { Name: "_deck" or "_cooldowns" or "_assigned" } ||
        i.Operand is MethodReference { Name: "set_Item" or "Remove" or "Clear" }),
        "Preserve the original role, cooldowns, reserves and wildcard deck when switching moles.");

    var death = Method("Shepherd", "RecordDeath");
    foreach (var method in new[] { recruit, Method("Shepherd", "Tick"), death })
    {
        Calls(method, Method("ChefCooldown", "Reduce").FullName, 0);
        Require(!method.Body.Instructions.Any(i =>
            i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { Name: "_report" } ||
            i.Operand is MethodReference { FullName: "System.Void Unity.Netcode.NetworkVariable`1<System.Single>::set_Value(!0)" }),
            "Recruitment and death keep the current report cooldown and never replenish the mole's fullness.");
    }
    Calls(Method("Shepherd", "StateChanged"), death.FullName, hasThis: false);
    var settle = Calls(recruit, death.FullName, hasThis: false)[0];
    Require(Call(recruit, "Shepherd", "Down").Offset < settle.Offset && settle.Offset < assign.Offset,
        "Settle a confirmed death under the old role even if the replacement callback runs first.");
    Call(death, "RoleRuntime", "ConsumeLife");
    Call(death, "ShepherdJump", "Close");
    var write = Method("Shepherd", "Write");
    var down = Call(write, "Shepherd", "get_CanRecruit");
    var cue = plugin.GetType("RatLab.Advanced.Cue").Fields.Single(f => f.Name == "MoleDown").Constant;
    Require(write.Body.Instructions.Any(i => i.Offset > down.Offset && i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { DeclaringType.Name: "Frame", Name: "Cue" } && i.Previous.OpCode.Code == Code.Ldc_I4_S &&
        Convert.ToInt32(i.Previous.Operand) == (int)cue), "Notify the shepherd when the mole dies or disconnects.");

    foreach (string type in new[] { "Swap", "Puppet" })
        Calls(Method(type, "Available"), Method("Shepherd", "IsMole").FullName, 0, hasThis: false);
}

static void CheckPoisonGuard(List<Hook> patches)
{
    var empty = RequireHook(patches, "DefaultInteractElement RatPoison::GetInteractElement()",
        "HarmonyPrefix", "PoisonGuard", handler: "EmptyBottle");
    var offer = RequireHook(patches, "System.Boolean Poisonable::CanBeInteractedBy(PlayerController)",
        "HarmonyPostfix", "PoisonGuard", handler: "Offer");
    var duration = RequireHook(patches, "System.Single Poisonable::get_InteractionTime()",
        "HarmonyPostfix", "PoisonGuard", handler: "Duration");
    var dose = RequireHook(patches, "System.Void Poisonable::PoisonFoodServerRpc(Unity.Netcode.NetworkBehaviourReference)",
        "HarmonyPrefix", "PoisonGuard", handler: "Dose");
    Require(offer.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.FullName == "System.Boolean&") &&
        duration.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.FullName == "System.Single&") &&
        dose.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        dose.Handler.Parameters.Any(p => p.Name == "poisonReference"),
        "PoisonGuard must refine both native results and gate the original dose with its bottle reference.");
    const string uses = "Unity.Netcode.NetworkVariable`1<System.Int32> RatPoison::UsesLeftVar";
    const string held = "PickUpInteractable PlayerController::get_HeldObject()";

    // 原版对手里的灭鼠药补一条左键提示。只有界面仍跳过空结果时才允许前缀撤下它。
    var screen = empty.Original.Module.GetType("GameScreen").Methods.Single(m =>
        m.FullName == "System.Void GameScreen::UpdateInteractElements(PlayerController)");
    var hint = Calls(screen, "DefaultInteractElement Interactable::GetInteractElement()")[0];
    var add = Calls(screen, "System.Void System.Collections.Generic.List`1<DefaultInteractElement>::Add(!0)")[0];
    Require(empty.Original.IsVirtual && !empty.Original.IsNewSlot &&
        empty.Original.Body.Instructions.Any(i => i.Operand is "Interact_LMB" &&
            i.Next.Operand is FieldReference { Name: "ControlName" }) &&
        empty.Original.Body.Instructions.Any(i => i.Operand is "interact_poison_food" &&
            i.Next.Operand is FieldReference { Name: "ControlDescriptionOverrideTerm" }) &&
        Calls(screen, held)[0].Next.Operand is TypeReference { Name: "RatPoison" } &&
        hint.OpCode.Code == Code.Callvirt && screen.Body.Instructions.Any(i => i.Offset > hint.Offset &&
            i.Offset < add.Offset && i.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Operand == add.Next &&
            i.Previous.Operand == add.Previous.Operand),
        "The held bottle's fallback prompt must skip insertion when the virtual getter returns null.");
    var enabled = Calls(empty.Handler, "System.Boolean RatLab.Advanced.Plugin::get_FastPoison()", hasThis: false)[0];
    var remaining = Calls(empty.Handler, "!0 Unity.Netcode.NetworkVariable`1<System.Int32>::get_Value()")[0];
    var check = remaining.Next.Next;
    Require(empty.Handler.ReturnType.MetadataType == MetadataType.Boolean &&
        empty.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.FullName == "DefaultInteractElement&") &&
        LoadsField(remaining.Previous, uses) && remaining.Next.OpCode.Code == Code.Ldc_I4_0 &&
        enabled.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && enabled.Next.Operand == check.Next &&
        check.Next is { OpCode.Code: Code.Ldc_I4_1, Next.OpCode.Code: Code.Ret } &&
        check.OpCode.Code is Code.Ble or Code.Ble_S && check.Operand is Instruction clear &&
        clear.OpCode.Code == Code.Ldarg_1 && clear.Next.OpCode.Code == Code.Ldnull &&
        clear.Next.Next is { OpCode.Code: Code.Stind_Ref, Next.OpCode.Code: Code.Ldc_I4_0, Next.Next.OpCode.Code: Code.Ret },
        "Suppress the hint only for an empty bottle in a fast-poison match.");

    Require(offer.Original.Body.Instructions.Any(i => i.OpCode.Code == Code.Isinst &&
            i.Operand is TypeReference { Name: "ChefController" }) &&
        Calls(offer.Original, held)[0].Next.Operand is TypeReference { Name: "RatPoison" } &&
        offer.Original.Body.Instructions.Any(i => i.Operand is FieldReference { FullName: uses } &&
            i.Next.Next.OpCode.Code == Code.Ldc_I4_0 && i.Next.Next.Next.OpCode.Code is Code.Ble or Code.Ble_S) &&
        duration.Original.Body.Instructions.First().Operand is 3f &&
        duration.Handler.Body.Instructions.Any(i => i.Operand is .8f && i.Next.OpCode.Code == Code.Stind_R4),
        "Keep the native chef and usable bottle checks when shortening the interaction from 3 to 0.8 seconds.");

    // 房主读满后，原版先请求下药，再由基类清计时。前缀此时仍能核对读条与操作者。
    var poison = dose.Original.DeclaringType;
    var timer = poison.Module.GetType("Interactable");
    var tick = timer.Methods.Single(m => m.Name == "LateUpdate");
    var finish = timer.Methods.Single(m => m.Name == "CompleteStatusInteraction");
    var complete = poison.Methods.Single(m => m.Name == "CompleteStatusInteraction");
    const string fill = "Unity.Netcode.NetworkVariable`1<System.Single> Interactable::FillAmountVar";
    const string timing = "Unity.Netcode.NetworkVariable`1<System.Boolean> Interactable::IsTimingVar";
    const string setFlag = "System.Void Unity.Netcode.NetworkVariable`1<System.Boolean>::set_Value(!0)";
    var progress = Calls(tick, "System.Void Unity.Netcode.NetworkVariable`1<System.Single>::set_Value(!0)")[0];
    var done = Calls(tick, finish.FullName)[0];
    var request = Calls(complete, dose.Original.FullName)[0];
    var stop = Calls(finish, setFlag)[0];
    Require(tick.Body.Instructions.Any(i => i.Offset < progress.Offset && LoadsField(i, fill)) &&
        progress.Previous.OpCode.Code == Code.Div && tick.Body.Instructions.Any(i => i.Offset > progress.Offset &&
            i.Offset < done.Offset && i.OpCode.Code is Code.Blt_Un or Code.Blt_Un_S &&
            i.Previous.Operand is MethodReference { Name: "get_InteractionTime" } &&
            i.Operand is Instruction skip && skip.Offset > done.Offset) &&
        Calls(complete, held)[0].Offset < request.Offset && request.Offset < Calls(complete, finish.FullName)[0].Offset &&
        LoadsField(stop.Previous.Previous, timing) && stop.Previous.OpCode.Code == Code.Ldc_I4_0 &&
        finish.Body.Instructions.Any(i => i.Offset > stop.Offset && i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference { Name: "interactionTimer" } && i.Previous.Operand is 0f),
        "Publish full progress before dosing the held bottle, then clear the native timing flag and timer.");

    // 补丁只裁决是否放行。扣一剂、生成联网贴花、置毒都由同一次原版 RPC 完成。
    var rpc = dose.Original;
    var spend = Calls(rpc, "System.Void Unity.Netcode.NetworkVariable`1<System.Int32>::set_Value(!0)")[0];
    var decal = Calls(rpc, "!!0 UnityEngine.Object::Instantiate<UnityEngine.GameObject>(!!0)", hasThis: false)[0];
    var spawn = Calls(rpc, "System.Void Unity.Netcode.NetworkObject::Spawn(System.Boolean)")[0];
    var mark = Calls(rpc, setFlag)[0];
    Require(rpc.Body.Instructions.Any(i => i.Offset < spend.Offset && i.Operand is FieldReference { FullName: uses }) &&
        spend.Previous.OpCode.Code == Code.Sub && spend.Previous.Previous.OpCode.Code == Code.Ldc_I4_1 &&
        spend.Offset < decal.Offset && decal.Previous.Operand is FieldReference { Name: "PoisonDecalPrefab" } &&
        decal.Offset < spawn.Offset && spawn.Offset < mark.Offset && mark.Previous.OpCode.Code == Code.Ldc_I4_1 &&
        mark.Previous.Previous.Operand is FieldReference { DeclaringType.Name: "RatEatable", Name: "IsPoisonedVar" },
        "Keep one native charge deduction, decal spawn and poisoned food update in order.");
    var guard = dose.Handler.DeclaringType;
    var options = guard.Module.GetType("RatLab.Advanced.HostOptions");
    var setting = options.Methods.Single(m => m.Name == "get_FastPoison");
    Require(options.Methods.Single(m => m.Name == ".ctor").Body.Instructions.Any(i =>
            i.Operand is "FastPoison" && i.Previous.Operand is "Match" && i.Next.Operand is "host.fast-poison" &&
            i.Next.Next.OpCode.Code == Code.Ldc_I4_1),
        "FastPoison must default on as a separate Match option.");
    Calls(setting, "System.Boolean RatLab.Advanced.HostOptions::get_Requested()");
    Calls(setting, "System.Boolean RatLab.Advanced.HostOptions::get_Tasks()", 0);
    var fast = ((MethodReference)enabled.Operand).Resolve();
    var roles = Calls(fast, "System.Boolean RatLab.Advanced.Session::get_Roles()", hasThis: false)[0];
    var flags = Calls(fast, "RatLab.Advanced.TaskFeatures RatLab.Advanced.Session::get_Features()", hasThis: false)[0];
    Require(roles.Offset < flags.Offset && roles.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        roles.Next.Operand is Instruction { OpCode.Code: Code.Ldc_I4_0 } &&
        flags.Next.Operand is (sbyte)32 && flags.Next.Next.OpCode.Code == Code.And,
        "Use the negotiated FastPoison bit only in a live role session.");
    foreach (var hook in new[] { offer, duration, dose })
        Calls(hook.Handler, fast.FullName, hasThis: false);
    Calls(dose.Handler, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()");
    Calls(dose.Handler, "PlayerController Interactable::get_InteractingPlayer()");
    Calls(dose.Handler, "RatController ChefController::get_HeldRat()");
    Calls(dose.Handler, "System.Boolean RatLab.Advanced.PropPickup::Held(PlayerController,PickUpInteractable)", hasThis: false);
    Require(new[] { timing, fill, uses }.All(field => dose.Handler.Body.Instructions.Any(i =>
            i.Operand is FieldReference f && f.FullName == field)) &&
        !guard.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Any(i =>
            i.Operand is MethodReference m && (m.Name is "set_Value" or "Spawn" || m.Name.EndsWith("Rpc", StringComparison.Ordinal))),
        "Verify the live timer, bottle and remaining dose without replaying any native writes or RPCs.");
}

static void CheckPoisonAlarm(List<Hook> patches)
{
    const string pickup = "System.Void PickUpInteractable::PickupServerRpc(Unity.Netcode.NetworkBehaviourReference,System.UInt64)";
    var alarm = RequireHook(patches, pickup, "HarmonyPostfix", "PoisonAlarm");
    var held = Calls(alarm.Original, "System.Void PickUpInteractable::set_HeldBy(PlayerController)")[0];
    var item = Calls(alarm.Original, "System.Void PlayerController::set_HeldObject(PickUpInteractable)")[0];
    var owner = Calls(alarm.Original, "System.Void Unity.Netcode.NetworkObject::ChangeOwnership(System.UInt64)")[0];
    var notify = Calls(alarm.Original, "System.Void PickUpInteractable::PickupClientRpc()")[0];
    Require(held.Offset < item.Offset && item.Offset < owner.Offset && owner.Offset < notify.Offset &&
        alarm.Handler.Parameters.Any(p => p.Name == "clientId"),
        "Recheck the pickup holder, held item and ownership transfer before clients are notified.");
    Calls(alarm.Handler, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()");
    Calls(alarm.Handler, "PlayerController PickUpInteractable::get_HeldBy()");
    Calls(alarm.Handler, "PickUpInteractable PlayerController::get_HeldObject()");
    Calls(alarm.Handler, "System.Boolean System.Collections.Generic.HashSet`1<RatEatable>::Add(!0)");

    // 只借本机界面的音效与定位，不让原版的全场 RPC 暴露毒饵坐标。
    var show = alarm.Handler.DeclaringType.Methods.Single(m => m.Name == "Show");
    var play = show.Module.GetType("RatLab.Advanced.FieldEffects").Methods.Single(m => m.Name == "Play");
    Calls(play, show.FullName, hasThis: false);
    const string point = "System.Void GameScreen::ShowAlertMessage(UnityEngine.Vector3)";
    Calls(show, point);
    var screen = alarm.Original.Module.GetType("GameScreen");
    var marker = screen.Methods.Single(m => m.FullName == "System.Void GameScreen::ShowAlertMessage(UnityEngine.Vector3,System.String)");
    Calls(screen.Methods.Single(m => m.FullName == point), marker.FullName);
    Calls(marker, "System.Void Extensions::Play(FMODUnity.EventReference,UnityEngine.Vector3)", hasThis: false);
    Require(marker.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { FullName: "UnityEngine.Vector3 AlertMessageElement::WorldPos" }) &&
        !alarm.Handler.DeclaringType.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference method && method.Name.EndsWith("Rpc", StringComparison.Ordinal)),
        "Poisoned bait must use the local alert marker without broadcasting a game RPC.");
}

static void CheckScoutSight(ModuleDefinition plugin, List<Hook> patches)
{
    // 联机用厨师本人的最终视口。保留练习房和机器厨师的独立可见性检查。
    var camera = RequireHook(patches, "System.Void GameCamera::LateUpdate()", "HarmonyPostfix", "ScoutSight");
    var sight = camera.Handler.DeclaringType;
    var visible = sight.Methods.Single(m => m.Name == "Visible");
    var project = Calls(visible, "UnityEngine.Vector3 UnityEngine.Camera::WorldToViewportPoint(UnityEngine.Vector3)")[0];
    var wall = Calls(visible, "System.Boolean UnityEngine.Physics::Linecast(UnityEngine.Vector3,UnityEngine.Vector3," +
        "UnityEngine.RaycastHit&,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false)[0];
    Calls(visible, "System.Boolean HideInObjectHelper::VisibleToCamera(UnityEngine.Vector3)");
    Require(project.Offset < wall.Offset && visible.Body.Instructions.Any(i => i.Operand is FieldReference
    { FullName: "System.Collections.Generic.List`1<UnityEngine.Transform> PlayerController::VisibilityCheckPoints" }),
        "Project actual rat visibility points through the chef camera before checking walls.");
    var session = plugin.GetType("RatLab.Advanced.Session");
    var report = session.Methods.Single(m => m.Name == "ReportSight");
    var observe = camera.Handler;
    var samples = Calls(observe, report.FullName, 2, hasThis: false);
    var clock = Calls(observe, "System.Double UnityEngine.Time::get_unscaledTimeAsDouble()", hasThis: false)[0];
    var check = Calls(observe, visible.FullName, hasThis: false)[0];
    Require(clock.Next?.Operand is 15d && clock.Next.Next?.OpCode.Code == Code.Mul && clock.Offset < check.Offset &&
        observe.Body.Instructions.Any(i => i.Offset < check.Offset && LoadsField(i, "UnityEngine.Camera GameCamera::Cam")) &&
        check.Offset < samples[0].Offset && samples[0].Previous?.OpCode.Code == Code.Ldc_I4_1 &&
        samples[1].Previous?.OpCode.Code == Code.Ldc_I4_0,
        "Sample the final camera at 15 Hz, sending both acquisition and loss of sight.");
    Calls(observe, "System.Boolean RatLab.Advanced.LocalView::FullyHidden(ChefController)", hasThis: false);
    Calls(visible, sight.Methods.Single(m => m.Name == "Rendered").FullName, hasThis: false);
    var relay = session.Methods.Single(m => m.Name == "RelaySight");
    var fromPlayer = session.Methods.Single(m => m.Name == "FromPlayer");
    var fromHost = FromHost(plugin, opening: false);
    static Instruction Send(MethodDefinition from) => from.Body.Instructions.Single(i =>
        i.Operand is GenericInstanceMethod { Name: "SendPacket" } m && m.GenericArguments.Single().Name == "ScoutSignal");
    var valid = plugin.GetType("RatLab.Advanced.ScoutSignal").Methods.Single(m => m.Name == "Valid");
    var display = plugin.GetType("RatLab.Advanced.ScoutAlert").Methods.Single(m => m.Name == "Receive");
    foreach (var (route, handler) in new[] { (report, relay), (fromPlayer, relay), (fromHost, display) })
        Require(Calls(route, valid.FullName)[0].Offset < Calls(route, handler.FullName, hasThis: false)[0].Offset,
            $"Check the original scout sample time before processing {route.Name}.");
    var fresh = display.DeclaringType.Methods.Single(m => m.Name == "Fresh");
    Calls(display, fresh.FullName, hasThis: false);
    Calls(display.DeclaringType.Methods.Single(m => m.Name == "Draw"), fresh.FullName, hasThis: false);
    foreach (var clockCheck in new[] { valid, fresh })
        Require(clockCheck.Body.Instructions.Any(i => i.Operand is .1d && i.Next?.OpCode.Code == Code.Add &&
            i.Next.Next?.OpCode.Code is Code.Bgt_Un or Code.Bgt_Un_S) &&
            clockCheck.Body.Instructions.Any(i => i.Operand is .35d && i.Next?.OpCode.Code == Code.Add &&
                i.Next.Next?.OpCode.Code == Code.Clt),
            "Use the same inclusive future tolerance and exclusive expiry at receipt and on every rendered frame.");
    var recipient = plugin.GetType("RatLab.Advanced.Jobs").Methods.Single(m => m.Name == "ScoutRecipient");
    Calls(recipient, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", 2, hasThis: false);
    Calls(recipient, "System.Boolean RatLab.Advanced.Shepherd::IsMole(System.UInt64)", hasThis: false);
    var resolve = Calls(relay, recipient.FullName, hasThis: false)[0];
    Require(resolve.Offset < Calls(relay, display.FullName, hasThis: false)[0].Offset &&
        resolve.Offset < Send(relay).Offset &&
        relay.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "LastSight" }),
        "Verify both bodies, resolve a single scout recipient and reject repeated or stale reports.");
    Require(Calls(report, valid.FullName)[0].Offset < Send(report).Offset, "Check the scout sample before a client sends it.");
    Calls(display, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()");

    var entry = plugin.GetType("RatLab.Advanced.Plugin");
    var awake = entry.Methods.Single(m => m.Name == "Awake");
    var register = entry.Methods.Single(m => m.Name == "Register");
    var meter = plugin.GetType("RatLab.Advanced.PerfMeter").Methods.Single(m => m.Name == "Watch");
    var args = Calls(register, "System.String[] System.Environment::GetCommandLineArgs()", hasThis: false)[0];
    var start = Calls(register, meter.FullName, hasThis: false)[0];
    var run = Calls(register, "UnityEngine.Coroutine UnityEngine.MonoBehaviour::StartCoroutine(System.Collections.IEnumerator)")[0];
    Require(awake.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldftn && i.Operand == register) &&
        args.Next?.Operand is "-ratlab-perf" && start.Next == run &&
        register.Body.Instructions.Any(i => i.Offset > args.Offset && i.Offset < start.Offset &&
            i.OpCode.FlowControl == FlowControl.Cond_Branch && i.Operand is Instruction skip && skip.Offset > run.Offset),
        "Keep optional performance sampling behind the command-line switch.");
}

static void CheckTimingTasks(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name)
    {
        var target = Method(type, name);
        return Calls(from, target.FullName, hasThis: target.HasThis)[0];
    }

    var draw = Method("LocalView", "Draw");
    Call(draw, "TimingCheckHud", "Tick");
    Call(draw, "CageCheck", "Tick");
    var offer = Method("CageCheck", "Tick");
    var report = Method("CageCheck", "Report");
    Call(offer, "LocalView", "get_HasRoles");
    Call(report, "Session", "get_Roles");
    foreach (var side in new[] { offer, report })
    {
        Require(Call(side, "Plugin", "TaskEnabled").Previous.Operand is (sbyte)16 &&
            side.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "FillAmountVar" }),
            "Use the current cage door's native progress while the role feature is enabled.");
        Call(side, "CageCheck", "Opening");
        Call(side, "TimingWindow", "CageFits");
    }
    Require(Call(offer, "TimingCheck", "Step").Offset < Call(offer, "Session", "RequestCage").Offset,
        "Report the cage timing result only after evaluating the input window.");
    const string alert = "System.Void GameManager::ShowAlertClientRpc(UnityEngine.Vector3)";
    Calls(offer, alert, 0);
    var actor = Calls(report, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    var sound = Calls(report, alert)[0];
    Require(actor.Offset < sound.Offset && report.Body.Instructions.Any(i => i.Offset > actor.Offset && i.Offset < sound.Offset &&
        i.OpCode.FlowControl == FlowControl.Cond_Branch),
        "Resolve the opener on the host before issuing a conditional cage alert.");
}

static void CheckWardenHold(ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];
    var hold = Method("Sentry", "TryHold");
    var reach = Method("Sentry", "InReach");
    Require(reach.Body.Instructions.Any(i => i.Operand is FieldReference { DeclaringType.Name: "ChefBot", Name: "InteractDistance" }) &&
        reach.Body.Instructions.Any(i => i.Operand is MethodReference { DeclaringType.Name: "Physics", Name: "Linecast" }),
        "Check the robot's reach and hand clearance before holding a rat.");
    var events = Calls(hold, Method("Session", "Emit").FullName, 2, hasThis: false);
    Require(Call(hold, "RatStatus", "DropForMove").Offset < events[0].Offset &&
        events[1].Offset < Call(hold, "Sentry", "Follow").Offset &&
        hold.Body.Instructions.Any(i => i.Offset > events[0].Offset && i.Offset < events[1].Offset &&
            i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { Name: "Kind" } && i.Previous.Operand is (sbyte)26),
        "Release any item and deliver the robot's stopped pose before identifying the held rat.");
    Call(Method("FieldEffects", "Play"), "Sentry", "Hold");
    Call(Method("FieldEffects", "LateUpdate"), "Sentry", "Follow");
    Call(Method("Sentry", "Follow"), "FieldEffects", "WardenHand");
    const string grab = "System.Void RatPickupInteractable::PickUpRatServerRpc(" +
        "Unity.Netcode.NetworkBehaviourReference,Unity.Netcode.NetworkBehaviourReference)";
    Call(RequireHook(patches, grab, "HarmonyPrefix", "CloakGuard").Handler, "Sentry", "CanTake");
    Call(Method("Sentry", "CanTake"), "CloakGuard", "InReach");
    var taken = RequireHook(patches, grab, "HarmonyPostfix", "Sentry").Handler;
    var release = Call(taken, "Sentry", "Release");
    Require(Calls(taken, "RatController ChefController::get_HeldRat()")[0].Offset < release.Offset &&
        taken.Body.Instructions.Any(i => i.Offset < release.Offset && i.Operand is FieldReference { Name: "HeldByVar" }),
        "Confirm a manual grab on both bodies before dismissing the robot.");

    var apply = Method("Recall", "Apply");
    var transfer = Method("Sentry", "TakeOnReturn");
    var reset = Call(apply, "Recall", "Reset");
    var take = Call(apply, "Sentry", "TakeOnReturn");
    var remove = Call(apply, "FieldEffects", "RemoveDecoy");
    Require(!plugin.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && m != apply)
        .Any(m => m.Body.Instructions.Any(i => i.Operand is MethodReference call && call.FullName == transfer.FullName)) &&
        reset.Offset < take.Offset && take.Offset < remove.Offset &&
        LoadsField(take.Previous, "System.UInt64 RatLab.Advanced.Cast::Actor") &&
        apply.Body.Instructions.Any(i => i.Offset > reset.Offset && i.Offset < take.Offset &&
            i.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S && i.Operand is Instruction skip &&
            skip.Offset > take.Offset && skip.Offset <= remove.Offset && i.Previous.Operand is (sbyte)10 &&
            LoadsField(i.Previous.Previous, "RatLab.Advanced.EffectKind RatLab.Advanced.Cast::Kind")),
        "Only RecallLand may transfer the held rat, after clearing the windup and before removing the robot.");
    var pickup = Calls(transfer, grab)[0];
    var body = transfer.Body.Instructions;
    Require(!hold.DeclaringType.Methods.Where(m => m.HasBody && m != transfer).SelectMany(m => m.Body.Instructions)
        .Any(i => i.Operand is MethodReference rpc && rpc.FullName == grab) &&
        Calls(transfer, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()")[0].Offset < pickup.Offset &&
        Call(transfer, "RatStatus", "CurrentBody").Offset < pickup.Offset &&
        body.Any(i => i.Offset < pickup.Offset && i.Operand is FieldReference { Name: "_heldActor" }) &&
        body.Any(i => i.Offset > pickup.Offset && i.Operand is MethodReference { FullName: "RatController ChefController::get_HeldRat()" }) &&
        body.Any(i => i.Offset > pickup.Offset && i.Operand is FieldReference { Name: "HeldByVar" }),
        "The robot must wait. Only the host may grab the original rat on return and must verify both bodies.");
    var grants = body.Where(i => i.OpCode.Code == Code.Stsfld && i.Operand is FieldReference { Name: "_handoff" }).ToArray();
    Require(grants.Length == 2 && grants[0].Offset < pickup.Offset && grants[1].Previous.OpCode.Code == Code.Ldnull &&
        transfer.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally &&
            h.TryStart.Offset <= pickup.Offset && pickup.Offset < h.TryEnd.Offset &&
            h.HandlerStart.Offset <= grants[1].Offset && grants[1].Offset < h.HandlerEnd.Offset),
        "Revoke the return pickup permission even if the native grab throws.");
    Call(Method("Powers", "TryThunder"), "Sentry", "Release");
    Call(Method("Sentry", "Release"), "FieldEffects", "DismissWarden");
}

static void CheckSentry(ModuleDefinition game, ModuleDefinition plugin)
{
    var bot = game.GetType("ChefBot");
    Require(bot.Fields.Single(f => f.Name == "BotFov").Constant is 75f &&
        bot.Fields.Single(f => f.Name == "BotAspect").Constant is 1.7778f,
        "Recheck the standing sentry and smoke camera against the native ChefBot view.");
    var native = bot.Methods.Single(m => m.Name == "RatIsVisibleFromTransform");
    const string points = "System.Collections.Generic.List`1<UnityEngine.Transform> PlayerController::VisibilityCheckPoints";
    Require(native.Body.Instructions.Any(i => i.Operand is FieldReference { FullName: points }) &&
        native.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldc_I4_2 && i.Next?.OpCode.Code == Code.Clt &&
            i.Next.Next?.OpCode.Code == Code.Ldc_I4_0 && i.Next.Next.Next?.OpCode.Code == Code.Ceq),
        "Recheck the two-point visibility requirement used by the native bot.");
    var sentry = plugin.GetType("RatLab.Advanced.Sentry");
    var tick = sentry.Methods.Single(m => m.Name == "Tick");
    var visible = sentry.Methods.Single(m => m.Name == "Visible");
    Require(Calls(tick, CanLocate, hasThis: false)[0].Previous.OpCode.Code == Code.Ldc_I4_0,
        "The sentry must not spot a rat inside a tube.");
    Require(tick.Body.Instructions.Any(i => i.Operand is MethodReference
    { FullName: "System.Boolean RatLab.Advanced.RatStatus::CurrentBody(RatController,System.Boolean)" }),
        "Check the current body before a new catch and when retaining a rat.");
    Calls(tick, visible.FullName, hasThis: false);
    Calls(tick, sentry.Methods.Single(m => m.Name == "TryHold").FullName, hasThis: false);
    var alert = plugin.GetType("RatLab.Advanced.ScoutAlert").Methods.Single(m => m.Name == "Visible");
    foreach (var sight in new[] { visible, alert })
    {
        Calls(sight, "System.Boolean HideInObjectHelper::VisibleToCamera(UnityEngine.Vector3)");
        Calls(sight, "System.Boolean UnityEngine.Physics::Linecast(UnityEngine.Vector3,UnityEngine.Vector3," +
            "UnityEngine.RaycastHit&,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);
    }
    var play = plugin.GetType("RatLab.Advanced.FieldEffects").Methods.Single(m => m.Name == "Play");
    Calls(play, "System.Void RatLab.Advanced.Sentry::Watch(ChefController,UnityEngine.Transform,System.Double)", hasThis: false);
    CheckPatrol(plugin, play, tick, visible);
    var eyes = Calls(play, "System.Void RatLab.Advanced.StandIn::Alert(UnityEngine.Transform,ChefController)", hasThis: false)[0];
    var marker = Calls(play, "System.Void RatLab.Advanced.NativeHud::Sentry(UnityEngine.Vector3)", hasThis: false)[0];
    Require(play.Body.Instructions.Any(i => i.Offset > eyes.Offset && i.Offset < marker.Offset &&
        i.Operand is MethodReference { FullName: "System.Boolean PlayerController::get_IsControlled()" } &&
        i.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Next.Operand is Instruction skip && skip.Offset > marker.Offset),
        "Everyone sees red eyes, but only the chef owner may receive the position alert.");
    var recall = plugin.GetType("RatLab.Advanced.Recall");
    const string block = "System.Void RatLab.API.Capture::BlockGrabs(ChefController,System.Single)";
    // 折返只在尚未落地时拦截抓取，取消不能留下独立于折返的禁抓计时。
    Calls(recall.Methods.Single(m => m.Name == "Begin"), block, 0, hasThis: false);
    Calls(recall.Methods.Single(m => m.Name == "Tick"), block, 0, hasThis: false);
    foreach (var phase in new[] { "Begin", "Tick" })
        Calls(recall.Methods.Single(m => m.Name == phase), "System.Boolean ChefController::get_IsHoldingItem()");
    var guard = plugin.GetType("RatLab.Advanced.CloakGuard");
    var allowed = guard.Methods.Single(m => m.Name == "Allowed");
    Calls(guard.Methods.Single(m => m.Name == "Grab"), allowed.FullName, hasThis: false);
    Calls(allowed, "System.Boolean RatLab.Advanced.Recall::Pending(System.UInt64)", hasThis: false);
}

static void CheckPatrol(ModuleDefinition plugin, MethodDefinition play, MethodDefinition tick, MethodDefinition visible)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);

    var server = Calls(play, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()")[0];
    Require(server.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S && server.Next.Operand is Instruction skip &&
        play.Body.Instructions.Any(i => i.Offset > server.Offset && i.Offset < skip.Offset && i.OpCode.Code == Code.Newobj &&
            i.Operand is MethodReference { DeclaringType.FullName: "RatLab.Advanced.Patrol" }),
        "Only the host may create the moving robot's patrol.");
    var pitch = Calls(Method("Sentry", ".cctor"),
        "UnityEngine.Quaternion UnityEngine.Quaternion::Euler(System.Single,System.Single,System.Single)", hasThis: false)[0];
    Require(pitch.Previous?.Previous?.Previous?.Operand is float degrees && degrees is > 0f and < 90f,
        "The robot needs a downward view to keep a nearby rat in sight.");
    var rotation = Calls(tick, "UnityEngine.Quaternion UnityEngine.Transform::get_rotation()")[0];
    var seen = Calls(tick, visible.FullName, hasThis: false)[0];
    var targets = Calls(tick, Method("Sentry", "set_Target").FullName, 2, hasThis: false);
    Require(rotation.Offset < seen.Offset && targets[0].Offset < seen.Offset && seen.Offset < targets[1].Offset &&
        visible.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "InversePitch" }),
        "Reset the target each scan and reacquire it using the moving robot's downward view.");

    var update = Method("FieldEffects", "LateUpdate");
    var move = Method("FieldEffects", "Move");
    var patrol = Method("Patrol", "Tick");
    var advance = Calls(update, move.FullName)[0];
    Calls(update, "System.Boolean ChefController::get_IsHoldingItem()", 0);
    Calls(tick, "System.Boolean ChefController::get_IsHoldingItem()", 0);
    var target = Calls(move, Method("Sentry", "get_Target").FullName, hasThis: false)[0];
    var follow = Calls(move, patrol.FullName)[0];
    var send = Calls(move, Method("Session", "Emit").FullName, hasThis: false)[0];
    Require(target.Offset < follow.Offset && follow.Offset < send.Offset &&
        move.Body.Instructions.Any(i => i.Offset > follow.Offset && i.Offset < send.Offset &&
            i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { Name: "Kind" } &&
            i.Previous?.OpCode.Code == Code.Ldc_I4_S && i.Previous.Operand is sbyte kind && kind == 19),
        "The host must broadcast Patrol after advancing the robot toward its visible target.");
    Calls(move, "System.Void UnityEngine.Transform::SetPositionAndRotation(UnityEngine.Vector3,UnityEngine.Quaternion)");
    var walk = Method("Patrol", "CanWalk");
    var step = Calls(patrol, walk.FullName)[0];
    Require(step.Offset < Calls(patrol, "System.Void UnityEngine.Transform::set_position(UnityEngine.Vector3)")[0].Offset,
        "Test the robot's step against the floor and obstacles before moving.");
    Calls(walk, Method("FieldEffects", "Floor").FullName, hasThis: false);
    Calls(walk, "System.Boolean UnityEngine.Physics::CapsuleCast(UnityEngine.Vector3,UnityEngine.Vector3,System.Single," +
        "UnityEngine.Vector3,System.Single,System.Int32,UnityEngine.QueryTriggerInteraction)", hasThis: false);

    var steps = Method("BreathAudio", "UpdateWarden");
    Require(advance.Offset < Calls(update, Method("StandIn", "Walk").FullName)[0].Offset &&
        advance.Offset < Calls(update, steps.FullName, hasThis: false)[0].Offset,
        "Use the robot's actual movement for both walking and footsteps.");
    Calls(steps, Method("WardenSteps", "Tick").FullName);
    Calls(steps, "System.Void Extensions::PlayOneShotWithParameters(FMODUnity.EventReference,UnityEngine.Vector3," +
        "System.ValueTuple`2<System.String,System.Single>[])", hasThis: false);
    var distance = Method("BreathAudio", "Distance");
    Calls(distance, Method("FieldEffects", "DecoyFor").FullName, hasThis: false);
    Calls(distance, "System.Single System.Math::Min(System.Single,System.Single)", hasThis: false);
}

static void CheckMovement(ModuleDefinition game, List<Hook> patches)
{
    (MethodDefinition Before, MethodDefinition After) Step(string player, string owner)
    {
        string step = $"System.Void {player}::FixedUpdate()";
        var before = RequireHook(patches, step, "HarmonyPrefix", owner).Handler;
        var after = RequireHook(patches, step, "HarmonyPostfix", owner).Handler;
        var state = before.Parameters.SingleOrDefault(p => p.Name == "__state");
        Require(state is { IsOut: true, ParameterType: ByReferenceType output } &&
            after.Parameters.Any(p => p.Name == "__state" && p.ParameterType.FullName == output.ElementType.FullName),
            $"{owner} must preserve matching physics step state through __state.");
        return (before, after);
    }

    // 拉扯只作用于当前抱鼠的厨师。追猎只追加实际冲刺消耗。
    var rat = Step("RatController", "Movement");
    var chef = Step("ChefController", "ChefMovement");
    var plugin = chef.Before.Module;
    var aero = plugin.GetType("RatLab.Advanced.GliderAero");
    var soar = rat.Before.DeclaringType.Methods.Single(m => m.Name == "Soar");
    Require(Calls(rat.Before, soar.FullName, hasThis: false).Any() &&
        Calls(soar, "UnityEngine.Vector3 UnityEngine.CharacterController::get_velocity()")[0].Offset <
        Calls(soar, aero.Methods.Single(m => m.Name == "Step").FullName)[0].Offset,
        "Feed the measured controller velocity to the wing before stepping it.");
    // 滑翔镜头靠前缀还原、后缀叠加。原版不再每帧重设视野角或朝向时，叠加会留在镜头上。
    const string view = "System.Void GameCamera::LateUpdate()";
    RequireHook(patches, view, "HarmonyPrefix", "GlideCamera");
    var rig = RequireHook(patches, view, "HarmonyPostfix", "GlideCamera").Original.Body.Instructions;
    Require(rig.Any(i => LoadsField(i, "System.Single GameCamera::RatFov") &&
            i.Next?.Operand is MethodReference { Name: "set_fieldOfView" }) &&
        rig.Any(i => i.Operand is FieldReference { FullName: "UnityEngine.Transform RatController::FirstPersonCameraPosition" } &&
            i.Next?.Operand is MethodReference { Name: "get_rotation" } &&
            i.Next.Next?.Operand is MethodReference { Name: "set_rotation" }),
        "The native rat camera no longer resets its view every frame. Recheck the glide camera.");
    var effects = plugin.GetType("RatLab.Advanced.FieldEffects");
    var tug = plugin.GetType("RatLab.Advanced.Tug");
    var pull = tug.Methods.Single(m => m.Name == "Try");
    var holder = Calls(pull, "System.Boolean RatLab.Advanced.Tug::TryHolder(RatController,ChefController&)", hasThis: false)[0];
    var emit = Calls(pull,
        "System.Void RatLab.Advanced.Session::Emit(RatLab.Advanced.Cast,System.Nullable`1<System.UInt64>)",
        hasThis: false)[0];
    Require(pull.Body.Instructions.Any(i => i.Offset > holder.Offset && i.Offset < emit.Offset &&
        i.Operand is .2d && i.Next.OpCode.Code == Code.Add && i.Next.Next.Operand is FieldReference { Name: "_next" }),
        "Keep the 0.2-second pull interval independent of the escape press count.");
    // 检查读取 OwnerClientId 的对象。传入的鼠和 TryHolder 找到的厨师都继承了同一属性。
    var recipient = emit.Previous?.Previous?.Previous;
    int slot = recipient?.OpCode.Code switch
    {
        Code.Ldloc_0 => 0,
        Code.Ldloc_1 => 1,
        Code.Ldloc_2 => 2,
        Code.Ldloc_3 => 3,
        Code.Ldloc or Code.Ldloc_S when recipient.Operand is VariableDefinition variable => variable.Index,
        _ => -1
    };
    Require(plugin.GetType("RatLab.Advanced.EffectKind").Fields.Single(f => f.Name == "Tug").Constant is 12 &&
        holder.Previous?.Operand is VariableDefinition chefSlot && chefSlot.Index == slot &&
        emit.Previous?.OpCode.Code == Code.Newobj && emit.Previous.Previous?.Operand is MethodReference { Name: "get_OwnerClientId" },
        "Tug event 12 must be addressed to the holder's owner.");
    Calls(effects.Methods.Single(m => m.Name == "Play"), "System.Void RatLab.Advanced.Tug::Apply(RatLab.Advanced.Cast)",
        hasThis: false);
    Calls(effects.Methods.Single(m => m.Name == "Clear"), "System.Void RatLab.Advanced.Tug::Reset()", hasThis: false);
    Calls(rat.After, "System.Void RatLab.Advanced.Hunt::SpendSprint(RatController,System.Single)", hasThis: false);
    Calls(chef.Before, "System.Int32 RatLab.Advanced.Hunt::Boost(ChefController)", hasThis: false);
    Calls(chef.Before, "UnityEngine.Vector3 RatLab.Advanced.Tug::Before(ChefController)", hasThis: false);
    var chefStep = game.GetType("ChefController").Methods.Single(m => m.Name == "FixedUpdate");
    var move = Calls(chefStep, "UnityEngine.CollisionFlags UnityEngine.CharacterController::Move(UnityEngine.Vector3)")[0];
    Require(LoadsField(move.Previous, "UnityEngine.Vector3 ChefController::Velocity") &&
        chefStep.Body.Instructions.Count(i => i.Offset < move.Offset && LoadsField(i, "System.Single ChefController::Drag") &&
            i.Next?.OpCode.Code == Code.Mul) == 2,
        "Chef tug must account for the native horizontal drag before Move consumes the step velocity.");

    // 二次敲锅只在物理步屏蔽移动方向。跳跃边沿由 Update 缓存，须在定身到期前清掉。
    var control = RequireHook(patches, "System.Boolean PlayerController::CanControlCharacter()", "HarmonyPostfix", "Movement");
    Calls(control.Handler, "System.Boolean UnityEngine.Time::get_inFixedTimeStep()", hasThis: false);
    var physics = game.GetType("RatController").Methods.Single(m => m.Name == "FixedUpdate");
    Require(Calls(physics, "UnityEngine.Vector2 InputController::GetMove()")[0].Offset <
        Calls(physics, control.Original.FullName)[0].Offset, "Rat movement must still check control after reading input.");
    var jump = RequireHook(patches, "System.Void RatController::Update()", "HarmonyPostfix", "Movement");
    foreach (string name in new[] { "inputJumpStart", "inputJumpEnd" })
    {
        string field = $"System.Boolean RatController::{name}";
        Require(jump.Handler.Parameters.Any(p => p.Name == "___" + name && p.ParameterType.FullName == "System.Boolean&") &&
            jump.Original.Body.Instructions.Count(i => i.OpCode.Code == Code.Stfld &&
                i.Operand is FieldReference f && f.FullName == field) == 1 &&
            physics.Body.Instructions.Count(i => LoadsField(i, field)) == 1,
            $"Recheck {name} buffering between RatController.Update and FixedUpdate.");
    }

}

static void CheckNativeHunger(MethodDefinition update)
{
    // 仅缩放房主执行的原版自然消耗。随后独立的归零和饥饿计时必须保留。
    var server = Calls(update, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsServer()")[0];
    var writes = Calls(update, "System.Void Unity.Netcode.NetworkVariable`1<System.Single>::set_Value(!0)", 2);
    var drain = writes[0];
    const string hunger = "Unity.Netcode.NetworkVariable`1<System.Single> RatController::HungerAmountVar";
    var natural = update.Body.Instructions.Where(i => LoadsField(i, hunger) &&
        i.Next?.OpCode.Code == Code.Dup && i.Next.Next?.Operand is MethodReference
        { FullName: "!0 Unity.Netcode.NetworkVariable`1<System.Single>::get_Value()" }).ToArray();
    Require(server.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S && server.Next.Operand is Instruction skip &&
        skip.Offset > writes[1].Offset && update.Body.Instructions.Any(i => i.Offset > server.Offset && i.Offset < drain.Offset &&
            i.Operand is FieldReference { FullName: "Unity.Netcode.NetworkVariable`1<System.Single> GameManager::HungerTimeVar" } &&
            i.Previous?.Previous?.Operand is 1f && i.Next?.Next?.OpCode.Code == Code.Div) && drain.Previous?.OpCode.Code == Code.Sub &&
        drain.Previous.Previous?.OpCode.Code == Code.Mul && drain.Previous.Previous.Previous?.Operand is MethodReference
        { FullName: "System.Single UnityEngine.Time::get_deltaTime()" } &&
        natural.Length == 1 && natural[0].Next.Next.Next.Next == drain.Previous.Previous.Previous &&
        writes[1].Previous?.Operand is MethodReference { FullName: "System.Single UnityEngine.Mathf::Max(System.Single,System.Single)" } &&
        LoadsField(writes[1].Previous.Previous?.Previous, hunger) &&
        update.Body.Instructions.Any(i => i.Offset > writes[1].Offset && LoadsField(i, "System.Single RatController::hungryTimer")),
        "Recheck the server drain, zero clamp and starvation timer before scaling the native hunger cost.");
}

static void CheckCageHunger(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches)
{
    var owner = plugin.GetType("RatLab.Advanced.CageHunger");
    MethodDefinition Method(string name) => owner.Methods.Single(m => m.Name == name);
    MethodDefinition Local(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    var match = Local("Plugin", "StartMatch");
    var jobs = Local("Jobs", "Start");
    var enabled = Calls(match, Local("HostOptions", "get_CageHungerEnabled").FullName)[0];
    Require(Local("HostOptions", ".ctor").Body.Instructions.Any(i => i.Operand is "CageHunger" &&
            i.Previous?.Operand is "Match" && i.Next?.Operand is "host.cage-hunger" &&
            i.Next.Next?.OpCode.Code == Code.Ldc_I4_1) &&
        enabled.Next == Calls(match, jobs.FullName, hasThis: false)[0] &&
        Calls(jobs, Method("Reset").FullName, hasThis: false)[0].Previous?.Operand is ParameterDefinition { Name: "cageHunger" } &&
        Calls(Local("Jobs", "End"), Method("Reset").FullName, hasThis: false)[0].Previous?.OpCode.Code == Code.Ldc_I4_0,
        "Lock the default-on Match.CageHunger switch at role start, then clear all stays at round end.");
    const string rate = "System.Byte RatLab.Advanced.Frame::CageMultiplier";
    var send = Calls(Local("Jobs", "StateFor"), Method("Multiplier").FullName, hasThis: false)[0];
    var draw = Local("NativeHud", "Draw");
    var filter = Local("HudCueRules", "CageMultiplier");
    var shown = Calls(draw, filter.FullName, hasThis: false)[0];
    // 倍率由房主按玩家写入。HUD 先过滤不显示的身份，再把结果交给状态行，只说这一处。
    Require(send.Next?.OpCode.Code == Code.Stfld && send.Next.Operand is FieldReference { FullName: rate } &&
        shown.Previous?.Previous?.Operand is ParameterDefinition { Name: "state", ParameterType.FullName: "RatLab.Advanced.Frame" } &&
        filter.Body.Instructions.Any(i => LoadsField(i, rate) && i.Next?.OpCode.Code == Code.Ret),
        "Read the per-player cage multiplier from the role frame passed to the HUD.");
    Require(shown.Next?.Operand is VariableDefinition multiplier &&
        draw.Body.Instructions.Any(i => i.Offset > shown.Offset &&
            i.Operand is MethodReference { DeclaringType.Name: "StatusLine", Name: "Draw" } &&
            i.Previous?.Previous?.Operand == multiplier),
        "Write the cage multiplier on the status line.");
    foreach (string gate in new[] { "ValidOff", "ValidRoles" })
        Require(Local("Session", gate).Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld &&
            i.Operand is FieldReference { FullName: rate }), $"Validate cage hunger in Session.{gate}.");
    // 零单独通过，其余从 2 起查表，3、5 和越界值均走拒绝分支。
    var read = Local("Session", "ValidRoles").Body.Instructions.Where(i =>
        i.OpCode.Code == Code.Ldfld && i.Operand is FieldReference { FullName: rate }).ToArray();
    Require(read.Length == 2 && read[0].Next?.OpCode.Code == Code.Ldc_I4_0 &&
        read[0].Next.Next?.OpCode.Code == Code.Ceq && read[1].Next?.Next?.Next?.OpCode.Code == Code.Ldc_I4_2 &&
        read[1].Next.Next.Next.Next?.OpCode.Code == Code.Sub &&
        read[1].Next.Next.Next.Next.Next is { Operand: Instruction[] levels } table &&
        levels.Select(i => i.OpCode.Code).SequenceEqual(new[] { Code.Ldc_I4_1, Code.Ldc_I4_0, Code.Ldc_I4_1,
            Code.Ldc_I4_0, Code.Ldc_I4_1 }) && table.Next?.Operand == levels[1],
        "Only accept cage multipliers 0, 2, 4 or 6.");
    const string transfer = "System.Void RatPickupInteractable::DropRatAndTeleportServerRpc(" +
        "Unity.Netcode.NetworkBehaviourReference,Unity.Netcode.NetworkBehaviourReference,UnityEngine.Vector3,UnityEngine.Quaternion)";
    var before = RequireHook(patches, transfer, "HarmonyPrefix", "CageHunger");
    var after = RequireHook(patches, transfer, "HarmonyPostfix", "CageHunger");
    var move = RequireHook(patches, "System.Void RatController::MoveToCageClientRpc(UnityEngine.Vector3,UnityEngine.Quaternion)",
        "HarmonyPrefix", "CageHunger");
    var save = before.Handler.Parameters.Single(p => p.Name == "__state");
    Require(before.Handler.Parameters.Any(p => p.Name == "__runOriginal" && p.ParameterType.MetadataType == MetadataType.Boolean) &&
        before.Handler.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPriority" &&
            a.ConstructorArguments.Single().Value is 0) && save.IsOut && save.ParameterType is ByReferenceType state &&
        after.Handler.Parameters.Single(p => p.Name == "__state").ParameterType.FullName == state.ElementType.FullName,
        "Only record a delivery after the capture guard accepted the matching native drop.");
    var trap = game.GetType("TrapRatInteractable").Methods.Single(m => m.Name == "CompleteInstantInteraction");
    var deliver = Calls(trap, transfer)[0];
    const string target = "UnityEngine.Transform TrapRatInteractable::RatTargetTransform";
    Require(LoadsField(deliver.Previous?.Previous, target) &&
        LoadsField(deliver.Previous?.Previous?.Previous?.Previous?.Previous, target) &&
        before.Handler.Body.Instructions.Any(i => i.Operand is FieldReference { FullName: target }) &&
        Calls(before.Original, move.Original.FullName)[0].Previous?.Operand is ParameterDefinition { Name: "rot" },
        "Recheck the cage target and native relocation before counting a delivery.");
    Calls(before.Handler, Method("Eligible").FullName, hasThis: false);
    Calls(after.Handler, Method("Eligible").FullName, hasThis: false);
    Calls(after.Handler, "RatController ChefController::get_HeldRat()");
    Calls(after.Handler, "System.Boolean RatController::get_IsHeldByChef()");
    Require(move.Handler.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { Name: "Body" } && i.Previous?.OpCode.Code == Code.Ldnull),
        "A subsequent relocation must cancel the old pending delivery or stay.");

    var patch = RequireHook(patches, "System.Void RatController::Update()", "HarmonyTranspiler", "CageHunger");
    var code = patch.Handler.Body.Instructions;
    var spend = Method("Spend");
    Require(spend.FullName == "System.Single RatLab.Advanced.CageHunger::Spend(System.Single,RatController)" &&
        new[] { "HungerAmountVar", "Value", "get_deltaTime", "Spend" }.All(name => code.Any(i => i.Operand as string == name)) &&
        code.Count(i => i.Operand is MethodReference { Name: "Insert" }) == 2,
        "Insert only the rat argument and the hunger-cost transform before the native subtraction.");
    var inside = Calls(spend, "System.Boolean RatController::IsInCage()")[0];
    var held = Calls(spend, "System.Boolean RatController::get_IsHeldByChef()")[0];
    var counted = spend.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldfld &&
        i.Operand is FieldReference { DeclaringType.Name: "Stay", Name: "Counted" }).ToArray();
    var raise = spend.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { Name: "Rate" });
    Require(before.Handler.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld &&
            i.Operand is FieldReference { Name: "Counted" }) &&
        after.Handler.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "Item4" }) &&
        after.Handler.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { Name: "Counted" }) &&
        counted.Length == 3 && held.Offset < counted[0].Offset && counted[0].Offset < inside.Offset &&
        counted[0].Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && counted[0].Next.Operand is Instruction kept &&
        spend.Body.Instructions.Any(i => i.Offset > counted[0].Offset && i.Offset < kept.Offset &&
            i.Operand is FieldReference { Name: "Body" } && i.Previous.OpCode.Code == Code.Ldnull) &&
        inside.Next.Operand is Instruction outside && outside.Offset > raise.Offset &&
        counted[2].Offset > outside.Offset && counted[2].Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        counted[2].Next.Operand is Instruction keepClosed &&
        spend.Body.Instructions.Any(i => i.Offset > counted[2].Offset && i.Offset < keepClosed.Offset &&
            i.Operand is FieldReference { DeclaringType.Name: "CageDoorInteractable", Name: "IsOpenVar" } &&
            i.Next.Operand is MethodReference { Name: "get_Value" } &&
            i.Next.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && i.Next.Next.Operand == keepClosed &&
            keepClosed.Previous.OpCode.Code == Code.Stfld && keepClosed.Previous.Operand is FieldReference { Name: "Body" } &&
            keepClosed.Previous.Previous.OpCode.Code == Code.Ldnull) &&
        inside.Offset < counted[1].Offset && counted[1].Offset < raise.Offset &&
        counted[1].Next.OpCode.Code is Code.Brtrue or Code.Brtrue_S && counted[1].Next.Operand is Instruction charged &&
        charged.Offset > raise.Offset && spend.Body.Instructions.Any(i => i.Offset > inside.Offset &&
            i.Offset < raise.Offset && i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { Name: "Counted" } &&
            i.Previous.OpCode.Code == Code.Ldc_I4_1),
        "Keep the same rat's counted stay through a grab and drop. Only a new confirmed stay raises the tier.");
    Require(spend.Body.Instructions.Any(i => i.Offset > inside.Offset && i.Operand is FieldReference { Name: "Rate" } &&
            i.Next?.OpCode.Code == Code.Ldc_I4_6) &&
        spend.Body.Instructions.Any(i => i.Offset > inside.Offset && i.Operand is FieldReference { Name: "Rate" } &&
            i.Next?.OpCode.Code == Code.Ldc_I4_2 && i.Next.Next?.OpCode.Code == Code.Add) &&
        !spend.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "set_Value" }),
        "Increase the multiplier by two only after arrival, cap at six and leave the actual write to the game.");
}

static void CheckRevival(ModuleDefinition game, ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name) =>
        Calls(from, Method(type, name).FullName, hasThis: false)[0];

    // 同一个按键先让给法阵，再交给已登记的 Medium Role API。
    var startsAltar = Method("LocalView", "StartsAltar");
    var pressRole = Method("LocalView", "PressRole");
    Call(pressRole, "LocalView", "Free");
    Calls(Method("LocalView", "Free"), startsAltar.FullName, hasThis: false);
    var altarInput = Calls(startsAltar, "System.Boolean Interactable::CanBeInteractedBy(PlayerController)")[0];
    Require(startsAltar.Body.Instructions.Any(i => i.Offset < altarInput.Offset &&
            i.Operand is FieldReference { Name: "PossibleInteractables" }) &&
        startsAltar.Body.Instructions.Any(i => i.Offset < altarInput.Offset && i.OpCode.Code == Code.Isinst &&
            i.Operand is TypeReference { Name: "Pentagram" }),
        "Check the usable instant ritual before offering a ghost role press on the same input.");
    var mediumView = Method("MediumView", "OnPress");
    Call(mediumView, "Projection", "VesselFor");
    var mediumUse = Method("Medium", "OnUse");
    var mediumAgain = Method("Medium", "OnAgain");
    Call(mediumUse, "Projection", "TryLeave");
    Call(mediumUse, "Projection", "TryRevive");
    Call(mediumAgain, "Projection", "TryReturn");
    var seeDeath = Method("RoleRuntime", "SeeDeath");
    Call(seeDeath, "Projection", "WaitingDeath");
    var tick = Method("RoleRuntime", "Tick");
    var seeDeaths = Calls(tick, Method("RoleRuntime", "SeeDeaths").FullName, 2, hasThis: false);
    var assign = Calls(tick, plugin.GetType("RatLab.Advanced.RoleRuntime").Methods
        .Single(m => m.Name == "Assign" && !m.HasParameters).FullName, hasThis: false)[0];
    Require(seeDeaths.Length >= 2 && seeDeaths[0].Offset < assign.Offset && assign.Offset < seeDeaths[^1].Offset,
        "Determine first-death eligibility before and after role assignment.");
    var life = plugin.GetType("RatLab.Advanced.RoleLife");
    Require(life.Methods.Single(m => m.Name == "See").Body.Instructions.Any(i => i.Operand is FieldReference { Name: "_ghostId" }) &&
        life.Methods.Single(m => m.Name == "SeeClient").Body.Instructions.Any(i => i.Operand is FieldReference { Name: "_client" }),
        "Bind the first-death opportunity to the original connection and its current ghost.");
    var state = Method("Jobs", "StateFor");
    Calls(state, Method("RoleRuntime", "AsGhost").FullName, hasThis: false);
    Calls(Method("Projection", "CanReturnAfterDeath"), Method("RoleRuntime", "LastChance").FullName, hasThis: false);

    // 真实法阵复活先创建新鼠再回收幽灵。原版 ReviveClientRpc 只唤醒活鼠，不会开始新的一条命。
    const string ritual = "System.Void GameManager::ReviveGhostRatServerRpc(Unity.Netcode.NetworkBehaviourReference)";
    var before = RequireHook(patches, ritual, "HarmonyPrefix", "Projection");
    var after = RequireHook(patches, ritual, "HarmonyPostfix", "Projection");
    var action = game.GetType("Pentagram").Methods.Single(m => m.Name == "CompleteInstantInteraction");
    Calls(action, ritual);
    const string spawn = "System.Void Unity.Netcode.NetworkObject::SpawnWithOwnership(System.UInt64,System.Boolean)";
    const string despawn = "System.Void Unity.Netcode.NetworkObject::Despawn(System.Boolean)";
    var created = Calls(before.Original, spawn)[0];
    var saved = before.Handler.Parameters.Single(p => p.Name == "__state");
    Require(Calls(before.Original, "System.Void Unity.Netcode.NetworkVariable`1<System.UInt64>::set_Value(!0)")[0].Offset <
        created.Offset && created.Offset < Calls(before.Original, despawn)[0].Offset &&
        before.Handler.ReturnType.MetadataType == MetadataType.Boolean && after.Handler.Parameters.Any(p => p.Name == "__runOriginal") &&
        saved.IsOut && saved.ParameterType is ByReferenceType capture &&
        after.Handler.Parameters.Any(p => p.Name == "__state" && p.ParameterType.FullName == capture.ElementType.FullName),
        "Confirm the native ritual assigned and spawned a new rat before despawning the ghost and resetting its stay.");
    var revived = Method("CageHunger", "Revived");
    Require(revived.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "Remove" } &&
        i.Previous.OpCode.Code == Code.Ldarg_0) && !revived.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "Clear" }),
        "Reset the revived seat's cage history without changing other players.");
    var ritualReset = Calls(after.Handler, revived.FullName, hasThis: false)[0];
    Require(after.Handler.Body.Instructions.Any(i => i.Offset < ritualReset.Offset &&
        i.Operand is FieldReference { Name: "ControllingClientIdVar" }) &&
        after.Handler.Body.Instructions.Any(i => i.Offset < ritualReset.Offset &&
            i.Operand is MethodReference { Name: "get_OwnerClientId" }),
        "Check ownership and control of the new rat before resetting a ritual revival.");

    // 法阵沿用原版三次。只有玩家点击法阵才先扣一次，天使复用复活 RPC，不接管余次。
    const string mark = "System.Void Pentagram::MarkAsUsedServerRpc()";
    const string charges = "Unity.Netcode.NetworkVariable`1<System.Int32> Pentagram::UsesLeftVar";
    var altar = action.DeclaringType;
    var initial = altar.Methods.Single(m => m.Name == ".ctor").Body.Instructions.Single(i =>
        i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { FullName: charges });
    var charge = altar.Methods.Single(m => m.FullName == mark);
    var write = Calls(charge, "System.Void Unity.Netcode.NetworkVariable`1<System.Int32>::set_Value(!0)")[0];
    Require(initial.Previous.OpCode.Code == Code.Newobj && LoadInt(initial.Previous.Previous.Previous.Previous) == 3 &&
        Calls(action, mark)[0].Offset < Calls(action, ritual)[0].Offset &&
        charge.Body.Instructions.Any(i => i.Offset < write.Offset && LoadsField(i, charges)) &&
        write.Previous.OpCode.Code == Code.Sub && write.Previous.Previous.OpCode.Code == Code.Ldc_I4_1 &&
        !patches.Any(p => p.Original.FullName == mark) && plugin.GetType("RatLab.Advanced.RitualUses") == null,
        "Keep the native three-use altar and its single charge before revival.");
    var angel = Method("TarotAngel", "ReviveGhost");
    Calls(angel, ritual);
    Calls(angel, mark, 0);
    var current = Calls(before.Handler, "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)", hasThis: false)[0];
    Require(current.Previous.Operand is MethodReference { Name: "get_OwnerClientId" } &&
        current.Next.Next.Operand is MethodReference { Name: "op_Equality" } &&
        current.Offset < Calls(before.Handler, "System.Int32 RatLab.API.Round::get_Id()", hasThis: false)[0].Offset &&
        Calls(after.Handler, "System.Int32 RatLab.API.Round::get_Id()", hasThis: false)[0].Offset < ritualReset.Offset &&
        after.Handler.Body.Instructions.Any(i => i.Offset < ritualReset.Offset &&
            i.Operand is FieldReference { Name: "RatStateVar" }),
        "Record only the controlled ghost and verify the round and living replacement before resetting its delivery count.");

    // 主动借尸和死后还魂共用造鼠动作，只有后者成功才消耗资格、清掉本人的送笼次数。
    var passive = Method("Projection", "TryRevive");
    var inhabit = Method("Projection", "Inhabit");
    Calls(inhabit, spawn);
    Calls(Method("Projection", "TryReturn"), inhabit.FullName, hasThis: false);
    var replace = Calls(passive, inhabit.FullName, hasThis: false)[0];
    var reset = Calls(passive, revived.FullName, hasThis: false)[0];
    Require(Call(passive, "Projection", "Destination").Offset < replace.Offset && replace.Offset < reset.Offset &&
        replace.Next.OpCode.FlowControl == FlowControl.Cond_Branch &&
        Call(passive, "RoleRuntime", "ConsumeLife").Offset > replace.Offset &&
        Call(passive, "RoleRuntime", "ConsumeLife").Offset < reset.Offset &&
        Call(after.Handler, "RoleRuntime", "ConsumeLife").Offset < ritualReset.Offset,
        "Consume the first-death revival and reset hunger only after successful possession.");
    var resets = plugin.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody &&
        m.Body.Instructions.Any(i => i.Operand is MethodReference call && call.FullName == revived.FullName));
    Require(resets.ToHashSet().SetEquals(new[] { after.Handler, passive }),
        "An ordinary wake-up, projection return or living possession must keep the previous delivery count.");
}

static void CheckAlertDelivery(MethodDefinition rpc, string display)
{
    var bot = Calls(rpc, "System.Void GameManager::TryAlertBot(UnityEngine.Vector3)")[0];
    var viewer = Calls(rpc, "PlayerController GameManager::GetControlledPlayerController()")[0];
    var marker = Calls(rpc, display)[0];
    Require(bot.Offset < viewer.Offset && viewer.Next?.OpCode.Code == Code.Isinst &&
        viewer.Next.Operand is TypeReference { FullName: "RatController" } &&
        viewer.Next.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S && viewer.Next.Next.Next?.OpCode.Code == Code.Ret &&
        viewer.Next.Next.Operand is Instruction show && show == viewer.Next.Next.Next.Next && show.Offset < marker.Offset,
        $"{rpc.Name} must alert the bot, skip live rats and display one native marker.");
}

static void CheckTrapSource(List<Hook> patches, MethodDefinition trigger)
{
    var route = RequireHook(patches, TrapUpdate, "HarmonyTranspiler", "TrapSource", handler: "Route");
    var badge = RequireHook(patches, "System.Void AlertMessageElement::Start()", "HarmonyPrefix", "TrapSource", handler: "Decorate");
    const string code = "System.Collections.Generic.IEnumerable`1<HarmonyLib.CodeInstruction>";
    Calls(route.Handler, $"{code} HarmonyLib.Transpilers::MethodReplacer({code},System.Reflection.MethodBase,System.Reflection.MethodBase)",
        hasThis: false);
    var alert = route.Handler.DeclaringType.Methods.Single(m => m.Name == "Alert");
    Require(alert.IsStatic && alert.FullName == "System.Void RatLab.Advanced.TrapSource::Alert(GameManager,UnityEngine.Vector3)" &&
        route.Handler.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldstr).Select(i => i.Operand)
            .SequenceEqual(new[] { "ShowAlertClientRpc", "Alert" }),
        "Replace only the trap's native alert call with a wrapper taking the original receiver and point.");

    // 真鼠和物件压夹共用一次原版警报。关闭强化时走匿名分支，开启时每次用新编号，避免相邻两次只续时。
    const string prefix = "ratlab-trap-";
    var active = Calls(alert, "System.Boolean RatLab.Advanced.Plugin::get_Active()", hasThis: false)[0];
    var enabled = Calls(alert, "System.Boolean RatLab.Advanced.Plugin::get_TrapsEnabled()", hasThis: false)[0];
    var named = Calls(alert, NamedAlert)[0];
    var plain = Calls(alert, PlainAlert)[0];
    Require(new[] { active, enabled }.All(gate => gate.Offset < named.Offset &&
            gate.Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S && gate.Next.Operand is Instruction fallback &&
            fallback.Offset > named.Offset && fallback.Offset < plain.Offset) &&
        (named.Next.OpCode.Code == Code.Ret || named.Next.OpCode.FlowControl == FlowControl.Branch &&
            named.Next.Operand == plain.Next) && plain.Next.OpCode.Code == Code.Ret &&
        alert.Body.Instructions.Any(i => i.Offset < named.Offset && i.Operand is prefix) &&
        alert.Body.Instructions.Any(i => i.Offset < named.Offset && i.OpCode.Code == Code.Ldsfld &&
            i.Operand is FieldReference { Name: "_sequence" } && i.Next.OpCode.Code == Code.Ldc_I4_1 &&
            i.Next.Next.OpCode.Code == Code.Add) &&
        alert.Body.Instructions.Any(i => i.Offset < named.Offset && i.OpCode.Code == Code.Stsfld &&
            i.Operand is FieldReference { Name: "_sequence", FieldType.Name: "UInt32" }),
        "Each snap must use exactly one native alert, with a fresh source ID only when traps are enabled.");

    // 原生 Start 登记标记前先撤下临时 ID。叹号下的字和地圈都不能重播警报。
    Calls(badge.Original, "System.Void System.Collections.Generic.List`1<AlertMessageElement>::Add(!0)");
    var tagged = Calls(badge.Handler, "System.Boolean System.String::StartsWith(System.String,System.StringComparison)")[0];
    var clear = badge.Handler.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld &&
        i.Operand is FieldReference { FullName: "System.String AlertMessageElement::Id" });
    var owner = Calls(badge.Handler, "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()")[0];
    Require(badge.Handler.ReturnType.MetadataType == MetadataType.Void && tagged.Previous.Previous.Operand is prefix &&
        LoadInt(tagged.Previous) == (int)StringComparison.Ordinal && tagged.Offset < clear.Offset &&
        clear.Previous.OpCode.Code == Code.Ldnull && clear.Offset < owner.Offset &&
        badge.Handler.Body.Instructions.Any(i => i.Offset < owner.Offset && i.OpCode.Code == Code.Isinst &&
            i.Operand is TypeReference { Name: "ChefController" }),
        "Clear only the temporary trap ID before decorating a local chef's original marker.");
    var ring = trigger.Module.GetType("RatLab.Advanced.TrapPreview").Methods.Single(m => m.Name == "Mark");
    var apply = trigger.Module.GetType("RatLab.Advanced.TrapView").Methods.Single(m => m.Name == "Apply");
    var emit = trigger.Module.GetType("RatLab.Advanced.Session").Methods.Single(m => m.Name == "Emit");
    Calls(trigger, emit.FullName, hasThis: false);
    Require(Calls(apply, ring.FullName, hasThis: false)[0].Next.OpCode.Code == Code.Ret &&
        !new[] { trigger, ring, badge.Handler, alert }.SelectMany(m => m.Body.Instructions).Any(i =>
            i.Operand is MethodReference { Name: "ShowAlertMessage" or "Play" or "PlayOneShot" }) &&
        !new[] { trigger, ring, badge.Handler }.SelectMany(m => m.Body.Instructions).Any(i =>
            i.Operand is MethodReference { Name: "ShowAlertClientRpc" or "ShowAlertWithIdClientRpc" }),
        "Trap contact, ground rings and source labels must never add another alert or sound.");
}

static void CheckTraps(List<Hook> patches, ModuleDefinition plugin)
{
    Hook Trap(string signature, string kind = "HarmonyPostfix")
    {
        var hook = RequireHook(patches, signature, kind, "TrapSnare");
        Require(hook.Handler.Parameters.Any(p => p.Name == "__instance"), $"{signature} requires the original interaction object.");
        return hook;
    }

    // 夹口前缀只替换强化局的命中目标和返回值，计分与眩晕仍是原版 Update 的职责。
    var hit = Trap(TrapHit, "HarmonyPrefix");
    Require(hit.Original.Parameters.Single() is { Name: "rc", IsOut: true } &&
        hit.Handler.Parameters.Any(p => p.Name == "rc" && p.ParameterType.IsByReference) &&
        hit.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.IsByReference) &&
        hit.Handler.ReturnType.MetadataType == MetadataType.Boolean, "Check both trap outputs and the native fallback.");
    const string box = "System.Int32 UnityEngine.Physics::OverlapBoxNonAlloc(UnityEngine.Vector3,UnityEngine.Vector3," +
        "UnityEngine.Collider[],UnityEngine.Quaternion,System.Int32,UnityEngine.QueryTriggerInteraction)";
    Calls(hit.Original, box, hasThis: false);
    var pressure = hit.Handler.DeclaringType.Methods.Single(m => m.Name == "Pressed");
    Calls(pressure, box, hasThis: false);
    Calls(hit.Handler, pressure.FullName, hasThis: false);
    Require(pressure.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldfld && i.Operand is FieldReference { FullName: "System.Single RatEatable::FoodAmount" }),
        "Recheck whether the trap still distinguishes food from other loose items.");
    var update = hit.Original.DeclaringType.Methods.Single(m => m.Name == "Update");
    var test = Calls(update, hit.Original.FullName)[0];
    const string setFlag = "System.Void Unity.Netcode.NetworkVariable`1<System.Boolean>::set_Value(!0)";
    const string triggered = "Unity.Netcode.NetworkVariable`1<System.Boolean> Mousetrap::HasTriggeredVar";
    var fire = Calls(update, setFlag)[0];
    var alert = Calls(update, PlainAlert)[0];
    var stun = Calls(update, "System.Void RatController::StunClientRpc(System.Single)")[0];
    var score = Calls(update, "System.Void GameManager::UpdateScoreDataChefServerRpc(System.UInt64,ScoreDataField_Chef,System.Int32)")[0];
    Require(test.Next?.OpCode.Code is Code.Brfalse or Code.Brfalse_S && test.Next.Operand is Instruction skip &&
        skip.Offset > score.Offset && fire.Previous?.OpCode.Code == Code.Ldc_I4_1 && LoadsField(fire.Previous.Previous, triggered) &&
        test.Offset < fire.Offset && fire.Offset < alert.Offset && alert.Offset < stun.Offset && stun.Offset < score.Offset &&
        !update.Body.Instructions.Any(i => i.Offset > fire.Offset && i.Offset < alert.Offset &&
            i.OpCode.FlowControl == FlowControl.Cond_Branch),
        "Every triggered trap must alert once before any rat-dependent stun and score.");
    CheckAlertDelivery(((MethodReference)alert.Operand).Resolve(), "System.Void GameScreen::ShowAlertMessage(UnityEngine.Vector3)");
    CheckTrapSource(patches, hit.Handler);

    foreach (string signature in new[]
    {
        "System.Boolean RatReviveInteractable::CanBeInteractedBy(PlayerController)",
        "System.String RatReviveInteractable::GetText(PlayerController)", "System.String RatReviveInteractable::GetStatusBarText()",
        "System.Boolean Placeable::CanBeInteractedBy(PlayerController)", "System.String Placeable::GetText(PlayerController)"
    })
    {
        var offer = Trap(signature);
        Require(offer.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.IsByReference),
            $"{signature}: the trap interaction must be able to replace the result.");
    }
    var help = Trap("System.Void RatReviveInteractable::CompleteStatusInteraction(PlayerController)", "HarmonyPrefix");
    var place = Trap("System.Void Placeable::CompleteInstantInteraction(PlayerController)", "HarmonyPrefix");
    foreach (var gate in new[] { help, place })
        Require(gate.Handler.ReturnType.MetadataType == MetadataType.Boolean && gate.Handler.Parameters.Any(p => p.Name == "po"),
            $"{gate.Original.FullName}: the trap gate must be able to skip the original action for this player.");
    const string revive = "System.Void RatController::ReviveServerRpc()";
    Calls(help.Original, revive);
    Calls(help.Handler, revive, 0);
    var duration = help.Original.DeclaringType.Methods.Single(m => m.Name == "get_InteractionTime");
    Require(duration.Body.Instructions[0].Operand is 1f && duration.Body.Instructions[1].OpCode.Code == Code.Ret,
        "Recheck the one-second native revive interaction used for trap assistance.");

    // 预览委托通过字符串绑定私有方法。原版在候选筛选和实际放置时都应使用同一查询。
    const string free = "System.Nullable`1<UnityEngine.Vector3> Placeable::GetFreePlacePosition()";
    var methods = place.Original.DeclaringType.Methods;
    var preview = plugin.GetType("RatLab.Advanced.TrapPreview");
    Require(methods.Any(m => m.FullName == free && m.IsPrivate && m.HasThis && m.HasBody) &&
        BindsPrivateMember(preview, "Placeable", "GetFreePlacePosition"), "Missing trap placement preview query.");
    Calls(preview.Methods.Single(m => m.Name == "Draw"),
        "!1 System.Func`2<Placeable,System.Nullable`1<UnityEngine.Vector3>>::Invoke(!0)");
    Calls(methods.Single(m => m.Name == "CanBeInteractedBy"), free);
    Calls(place.Original, free);
    const string move = "System.Void Placeable::SetPositionAndRotationServerRpc(UnityEngine.Vector3,UnityEngine.Quaternion)";
    Calls(place.Original, move);
    Calls(place.Handler, move, 0);

    // 厨师先扫准星、再寻找手里的鼠能否放下，最后才逐行读取各自的按键。
    var prepare = RequireHook(patches, "System.Void PlayerController::PerformInteractions()", "HarmonyPrefix", "CloakGuard");
    Calls(prepare.Handler, "System.Void RatLab.Advanced.TrapSnare::OfferCarryReset(ChefController)", hasThis: false);
    var game = place.Original.Module;
    var scan = game.GetType("ChefController").Methods.Single(m => m.Name == "UpdateNearestTrigger");
    var candidates = Calls(scan, "System.Boolean Interactable::CanBeInteractedBy(PlayerController)", 3);
    var fallback = Calls(scan, "System.Boolean PlayerController::InteractWithHoldingObject()")[0];
    Require(candidates[0].Offset < fallback.Offset && fallback.Offset < candidates[2].Offset &&
        candidates[2].Offset < Calls(scan, prepare.Original.FullName)[0].Offset,
        "Carry reset must be appended after the game's held-rat interaction selection.");
    Calls(prepare.Original, "System.Boolean PlayerController::InteractionKeyDown(InteractionKey)");
    Calls(prepare.Original, "System.Void Interactable::StartInteract(PlayerController)");
    const string key = "get_InteractionKey";
    Require(methods.Single(m => m.Name == key).Body.Instructions[0].OpCode.Code == Code.Ldc_I4_2 &&
        game.GetType("InteractionKey").Fields.Any(f => f.Name == "RightMouseButton" && f.Constant is 2) &&
        !game.GetType("RatPickupInteractable").Methods.Any(m => m.Name == key) &&
        game.GetType("Interactable").Methods.Single(m => m.Name == key).Body.Instructions[0].OpCode.Code == Code.Ldc_I4_0 &&
        game.GetType("InteractionKey").Fields.Any(f => f.Name == "Use" && f.Constant is 0),
        "Recheck the independent placement and rat-drop keys.");

    // 复位借原版请求取得操作人。清掉计时后才能恢复待发状态，不能让下一帧继续读条。
    const string start = "System.Void Interactable::StartTimedInteractionServerRpc(Unity.Netcode.NetworkBehaviourReference)";
    RequireHook(patches, start, "HarmonyPrefix", "CloakGuard");
    var reset = RequireHook(patches, start, "HarmonyPostfix", "TrapSnare", handler: "FinishReset");
    Calls(place.Handler, start);
    const string reference = "Unity.Netcode.NetworkVariable`1<Unity.Netcode.NetworkBehaviourReference>";
    var actor = Calls(reset.Original, $"System.Void {reference}::set_Value(!0)")[0];
    var begin = Calls(reset.Original, setFlag)[0];
    var end = Calls(reset.Handler, "System.Void Interactable::CompleteStatusInteraction(PlayerController)")[0];
    var rearm = Calls(reset.Handler, setFlag)[0];
    var sync = Calls(reset.Handler, "System.Void Mousetrap::ResetTrapClientRpc()")[0];
    Require(LoadsField(actor.Previous?.Previous, reference + " Interactable::InteractingPlayerVar") &&
        actor.Offset < begin.Offset && begin.Previous?.OpCode.Code == Code.Ldc_I4_1 &&
        LoadsField(begin.Previous.Previous, "Unity.Netcode.NetworkVariable`1<System.Boolean> Interactable::IsTimingVar") &&
        end.Offset < rearm.Offset && rearm.Offset < sync.Offset && rearm.Previous?.OpCode.Code == Code.Ldc_I4_0 &&
        rearm.Previous.Previous?.Operand is FieldReference { FullName: triggered },
        "Trap reset must consume the original timed interaction before rearming the trap and its animation.");
}

static void CheckTrapRoundState(ModuleDefinition plugin)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);

    var current = Method("LocalView", "get_CurrentRound");
    Require(!current.IsPrivate, "LocalView.CurrentRound must be available to local scene views.");
    var draw = Method("LocalView", "Draw");
    var trapView = plugin.GetType("RatLab.Advanced.TrapView");
    var find = trapView.Methods.Single(m => m.Name == "Find");
    var follow = trapView.Methods.Single(m => m.Name == "Follow");
    Calls(find, current.FullName, hasThis: false);
    Calls(follow, current.FullName, hasThis: false);

    const string unscaled = "System.Single UnityEngine.Time::get_unscaledTime()";
    const string received = "System.Single RatLab.Advanced.TrapView::_received";
    var update = Method("TrapView", "Update");
    Calls(Method("TrapView", ".ctor"), update.FullName);
    Calls(Method("TrapView", "Apply"), update.FullName);
    var stamp = Calls(update, unscaled, hasThis: false)[0];
    var writes = trapView.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
        .Where(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { FullName: received });
    Require(stamp.Previous?.OpCode.Code == Code.Ldarg_0 && writes.SequenceEqual(new[] { stamp.Next }),
        "Only an injury or its refresh may set TrapView._received to unscaled time.");

    // RepeatSeconds + 2f 已折叠成一个常量。Follow 里另有一次加 2 秒，用于痛叫间隔。
    var repeat = plugin.GetType("RatLab.Advanced.TrapSnare").Fields.Single(f => f.Name == "RepeatSeconds");
    var read = follow.Body.Instructions.SingleOrDefault(i => LoadsField(i, received));
    var now = read?.Previous?.Previous;
    var limit = read?.Next?.Next;
    var branch = limit?.Next;
    Require(now?.OpCode.Code == Code.Call && now.Operand is MethodReference { FullName: unscaled } &&
        read?.Next?.OpCode.Code == Code.Sub && repeat.Constant is float seconds &&
        limit?.OpCode.Code == Code.Ldc_R4 && limit.Operand is float ttl && ttl == seconds + 2f &&
        branch?.OpCode.Code is Code.Ble_Un or Code.Ble_Un_S &&
        branch.Next?.OpCode.Code == Code.Ldc_I4_0 && branch.Next.Next?.OpCode.Code == Code.Ret &&
        branch.Operand == branch.Next.Next.Next,
        "TrapView.Follow must expire an injury only after RepeatSeconds + 2s since its last unscaled receipt.");

    var previewClear = Calls(draw, Method("TrapPreview", "Clear").FullName, hasThis: false);
    var tick = Calls(draw, trapView.Methods.Single(m => m.Name == "Tick").FullName, hasThis: false);
    var viewClear = Calls(draw, trapView.Methods.Single(m => m.Name == "Clear").FullName, hasThis: false);
    Require(previewClear.Length > 0 && viewClear.Length > 0 &&
        tick.Length > 0 &&
        previewClear[0].Offset < tick[0].Offset && tick[0].Offset < viewClear[0].Offset,
        "LocalView.Draw must clear a stale trap preview and tick current-round TrapView state before releasing old state.");
}

static void CheckTrapCare(ModuleDefinition plugin, List<Hook> patches)
{
    MethodDefinition Method(string type, string name) =>
        plugin.GetType("RatLab.Advanced." + type).Methods.Single(m => m.Name == name);
    Instruction Call(MethodDefinition from, string type, string name)
    {
        var target = Method(type, name);
        return Calls(from, target.FullName, hasThis: target.HasThis)[0];
    }

    // 地面夹从实际命中到确认眩晕再到清醒。普通眩晕和自由移动不能代替这个过程。
    var trigger = Method("TrapSnare", "Trigger");
    Require(Call(trigger, "TrapSnare", "Pressed").Offset < Call(trigger, "CaughtTrap", "Contact").Offset,
        "Identify the ground trap and rat before recording contact.");
    Call(Method("TrapSnare", "Injure"), "CaughtTrap", "Stunned");
    Call(Method("TrapSnare", "StateChanged"), "CaughtTrap", "Awakened");
    Call(Method("TrapSnare", "Tick"), "CaughtTrap", "Tick");
    Call(Method("TrapSnare", "Ready"), "CaughtTrap", "Locked");
    Call(Method("Movement", "Rooted"), "RatStatus", "Restrained");
    foreach (string restriction in new[] { "CaughtTrap", "Sentry" })
    {
        Call(Method("RatStatus", "Restrained"), restriction, "Held");
        Call(Method("Movement", "Before"), restriction, "Held");
    }
    foreach (var (target, kind) in new[]
    {
        ("System.Boolean PickUpInteractable::CanBeInteractedBy(PlayerController)", "HarmonyPostfix"),
        ("System.Void PickUpInteractable::CompleteInstantInteraction(PlayerController)", "HarmonyPrefix"),
        ("System.Void PickUpInteractable::PickupServerRpc(Unity.Netcode.NetworkBehaviourReference,System.UInt64)", "HarmonyPrefix")
    })
        Call(RequireHook(patches, target, kind, "CaughtTrap").Handler, "CaughtTrap", "CanPickUp");
    Call(Method("CaughtTrap", "CanPickUp"), "CaughtTrap", "Locked");
    foreach (var method in new[] { Method("CaughtTrap/Hold", "Ask"), Method("CaughtTrap", "Release") })
    {
        var prompt = Call(method, "Session", "Emit");
        Require(prompt.Previous.OpCode.Code == Code.Newobj &&
            prompt.Previous.Previous.Operand is FieldReference { DeclaringType.Name: "Hold", Name: "Owner" },
            "Only the trapped rat's seat may receive the prompt or its cancellation.");
    }
    Call(Method("FieldEffects", "Play"), "CaughtTrap", "Prompt");
    var input = Method("CaughtTrap", "HandleInput");
    var send = Call(input, "Session", "RequestSnare");
    const string owner = "System.Boolean Unity.Netcode.NetworkBehaviour::get_IsOwner()";
    const string actorId = "System.UInt64 Unity.Netcode.NetworkBehaviour::get_NetworkObjectId()";
    var show = Method("CaughtTrap", "Prompt");
    var received = Calls(show, actorId)[0];
    Require(Calls(show, owner)[0].Next.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
        received.Next.Next.Operand is FieldReference { DeclaringType.Name: "Cast", Name: "Actor" } &&
        received.Next.Next.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S &&
        received.Next.Next.Next.Operand is Instruction ignore && ignore.OpCode.Code == Code.Ret &&
        Calls(input, owner)[0].Offset < send.Offset &&
        Calls(input, "System.Boolean PlayerController::get_IsControlled()")[0].Offset < send.Offset &&
        Call(input, "BreakFree", "Tick").Offset < send.Offset,
        "The local owner must control the trapped mouse before sending a directional answer.");
    const string current = "PlayerController RatLab.API.Round::ControlledPlayer(System.UInt64)";
    var escape = Method("CaughtTrap", "Answer");
    foreach (var method in new[] { escape, Method("TrapSnare", "Receive") })
        Require(Calls(method, current, hasThis: false)[0].Previous.OpCode.Code == Code.Ldarg_0,
            $"Resolve the actual sender in {method.FullName}.");
    var progress = escape.Body.Instructions.Single(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { Name: "Index" });
    var turn = escape.Body.Instructions.Single(i => i.Operand is FieldReference { Name: "Turn" });
    var sender = Calls(escape, "System.UInt64 Unity.Netcode.NetworkBehaviour::get_OwnerClientId()")[0];
    var actor = Calls(escape, actorId)[0];
    Require(actor.Next.OpCode.Code == Code.Ldarg_1 && sender.Next.OpCode.Code == Code.Ldarg_0 &&
        turn.Next.OpCode.Code == Code.Ldarg_2 && new[] { actor, sender, turn }.All(i =>
            i.Next.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S &&
            i.Next.Next.Operand is Instruction reject && reject.OpCode.Code == Code.Ret && reject.Offset < progress.Offset) &&
        Call(escape, "CaughtTrap/Hold", "Valid").Offset < progress.Offset &&
        escape.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldelem_U1 && i.Next.OpCode.Code == Code.Ldarg_3 &&
            i.Next.Next.OpCode.Code is Code.Beq or Code.Beq_S && i.Next.Next.Next.OpCode.Code == Code.Ret) &&
        progress.Next.Next.OpCode.Code == Code.Ldc_I4_4 &&
        progress.Next.Next.Next.OpCode.Code is Code.Bne_Un or Code.Bne_Un_S &&
        progress.Next.Next.Next.Operand == Call(escape, "CaughtTrap/Hold", "Ask").Previous &&
        Call(escape, "CaughtTrap", "Release").Offset < Call(escape, "CaughtTrap/Hold", "Ask").Offset,
        "Accept only the current owner's matching body, turn and direction, releasing after four correct answers.");

    // 队友读条沿用原版的交互计时器。交接时恢复治疗比例，拆夹和唤醒保留各自的结算。
    var time = RequireHook(patches, "System.Single RatReviveInteractable::get_InteractionTime()", "HarmonyPostfix", "TrapSnare");
    Require(time.Handler.Parameters.Any(p => p.Name == "__result" && p.ParameterType.IsByReference),
        "Give disarming and treatment their own duration without changing native wake-up time.");
    var resume = RequireHook(patches, "System.Void Interactable::StartTimedInteractionServerRpc(Unity.Netcode.NetworkBehaviourReference)",
        "HarmonyPostfix", "TrapSnare", handler: "ResumeCare");
    var save = RequireHook(patches, "System.Void Interactable::LateUpdate()", "HarmonyPostfix", "TrapSnare");
    Require(resume.Handler.Parameters.Any(p => p.Name == "___interactionTimer" && p.ParameterType.IsByReference) &&
        new[] { resume.Handler, save.Handler }.All(m => m.Body.Instructions.Any(i =>
            i.Operand is FieldReference { DeclaringType.Name: "Interactable", Name: "FillAmountVar" })),
        "Restore and save treatment through the native timer and progress bar.");
    Call(save.Handler, "TrapSnare", "Credit");
    Call(Method("TrapSnare", "Bandage"), "TrapSnare", "Credit");
    Call(Method("TrapSnare", "FinishHelp"), "CaughtTrap", "Free");
    var draw = Method("SelfCare", "Draw");
    Require(Method("LocalView", "Draw").Body.Instructions.Any(i =>
        i.Operand is MethodReference call && call.FullName == draw.FullName), "Drive self-care from the local role view.");
    Call(draw, "CaughtTrap", "HandleInput");
    Call(draw, "CareCheck", "Tick");
    var self = Method("SelfCare", "Tick");
    Require(self.Body.Instructions.Any(i => i.Operand is "Interact_Use_2") &&
        self.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "IsPressed" }),
        "Follow the current secondary interaction binding for self-care.");
    Call(Method("SelfCare", "Send"), "Session", "RequestCare");
    Call(Method("SelfCare", "Cancel"), "Session", "RequestCare");
    var cue = Method("CareCheck", "Tick");
    // 拆夹取原生读条，治疗取伤者的累计比例。两段各有一次判定。
    var step = Call(cue, "TimingCheck", "Step");
    var report = Call(cue, "Session", "RequestCare");
    var codes = plugin.GetType("RatLab.Advanced.CareRequest").Fields;
    Require(codes.Single(f => f.Name == "Cue").Constant is (byte)4 &&
        codes.Single(f => f.Name == "UntrapCue").Constant is (byte)5 &&
        Call(cue, "TrapSnare", "UntrapTarget").Offset < step.Offset &&
        Call(cue, "TrapSnare", "UntrapDone").Offset < step.Offset &&
        cue.Body.Instructions.Any(i => i.Offset < step.Offset && i.Operand is FieldReference { Name: "FillAmountVar" }) &&
        Call(cue, "TrapSnare", "CareProgress").Offset < step.Offset &&
        new[] { Code.Ldc_I4_4, Code.Ldc_I4_5 }.All(code => cue.Body.Instructions.Any(i =>
            i.Offset > step.Offset && i.Offset < report.Offset && i.OpCode.Code == code)),
        "Report disarming and treatment separately using their own progress.");
    var answer = Method("TrapSnare", "Answer");
    Require(answer.Body.Instructions.Any(i => i.Operand is FieldReference { Name: "FillAmountVar" }) &&
        new[] { "_untrapAnswered", "_answered" }.All(name => answer.Body.Instructions.Any(i =>
            i.OpCode.Code == Code.Stfld && i.Operand is FieldReference field && field.Name == name)),
        "Check the helper's actual progress and settle disarming independently of the later treatment.");
    Require(step.Offset < report.Offset &&
        !cue.Body.Instructions.Any(i => i.Operand is MethodReference { Name: "ShowAlertClientRpc" }),
        "Send the treatment outcome to the host before playing any failure alert.");
}

static bool BindsPrivateMember(TypeDefinition type, string target, string name)
{
    const int flags = (int)(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    return type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
        .Any(i => i.OpCode.Code == Code.Ldstr && i.Operand as string == name &&
            i.Previous?.Previous?.Operand is TypeReference owner && owner.FullName == target &&
            i.Next?.OpCode.Code is Code.Ldc_I4 or Code.Ldc_I4_S && (Convert.ToInt32(i.Next.Operand) & flags) == flags);
}

static void CheckComputer(ModuleDefinition game)
{
    var computer = game.GetType("Computer");
    var init = game.GetType("GameManager").Methods.Single(m => m.Name == "InitGoalsServer");
    Require(Calls(init, "System.Void Computer::GeneratePuzzles()")[0].Offset < Calls(init, "System.Void ElectricalBox::SetRandomPuzzle()")[0].Offset,
        "Recheck when computer and electrical puzzles are generated.");
    var text = game.GetType("ComputerPuzzle").Methods.Single(m => m.Name == "GetText");
    var update = computer.Methods.Single(m => m.Name == "Update");
    var display = Calls(update, text.FullName)[0];
    var submit = computer.Methods.Single(m => m.Name == "SubmitAnswerServerRpc");
    const string answer = "System.Int32 ComputerPuzzle::Result";
    Require(update.Body.Instructions.Any(i => i.Offset < display.Offset &&
        LoadsField(i, "Unity.Netcode.NetworkVariable`1<Unity.Collections.FixedString64Bytes> Computer::PuzzleTextVar")) &&
        display.Next?.Next?.Operand is MethodReference
        { FullName: "System.Void Unity.Netcode.NetworkVariable`1<Unity.Collections.FixedString64Bytes>::set_Value(!0)" } &&
        submit.Body.Instructions.Any(i => i.OpCode.Code == Code.Ldflda && i.Operand is FieldReference { FullName: answer } &&
            i.Next?.Operand is MethodReference { FullName: "System.String System.Int32::ToString()" }),
        "The native computer must synchronize the displayed question and check Result on submission.");
}

static void CheckAlarm(ModuleDefinition game, ModuleDefinition plugin)
{
    var alarm = game.GetType("NewAlarmInteractable");
    const string rest = "UnityEngine.Vector3 NewAlarmInteractable::buttonStartPos";
    const string velocity = "UnityEngine.Vector3 NewAlarmInteractable::buttonVelo";
    var bindings = plugin.GetType("RatLab.Advanced.Restaurant").Methods.Where(m => m.HasBody)
        .SelectMany(m => m.Body.Instructions).Where(i => i.Operand is MethodReference
        { FullName: "!!1& HarmonyLib.AccessTools::FieldRefAccess<NewAlarmInteractable,UnityEngine.Vector3>(!!0,System.String)" })
        .Select(i => i.Previous?.Operand as string).ToArray();
    foreach (string field in new[] { rest, velocity })
        Require(alarm.Fields.Any(f => f.FullName == field && !f.IsStatic && !f.IsInitOnly && bindings.Contains(f.Name)),
            $"Missing writable alarm field or binding: {field}");
    var spawn = alarm.Methods.Single(m => m.Name == "OnNetworkSpawn");
    var update = alarm.Methods.Single(m => m.Name == "Update");
    var spring = Calls(update, "UnityEngine.Vector3 FRILerp::Spring(UnityEngine.Vector3,UnityEngine.Vector3," +
        "System.Single,System.Single,UnityEngine.Vector3&)", hasThis: false)[0];
    Require(spawn.Body.Instructions.Any(i => i.OpCode.Code == Code.Stfld && i.Operand is FieldReference { FullName: rest } &&
            i.Previous?.Operand is MethodReference { FullName: "UnityEngine.Vector3 UnityEngine.Transform::get_position()" }) &&
        update.Body.Instructions.Any(i => i.Offset < spring.Offset && LoadsField(i, rest)) &&
        spring.Previous?.OpCode.Code == Code.Ldflda && spring.Previous.Operand is FieldReference { FullName: velocity } &&
        spring.Next?.Operand is MethodReference { FullName: "System.Void UnityEngine.Transform::set_position(UnityEngine.Vector3)" },
        "Moving the alarm assumes a world-space button spring with saved rest position and velocity.");
}

static void CheckTranspiler(MethodDefinition original)
{
    Require(original.HasBody && !original.IsStatic,
        $"Unexpected method kind or missing IL: {original.FullName}");
    switch (original.FullName)
    {
        case TrapUpdate:
            Calls(original, "System.Void Mousetrap::PlayHitClientRpc()");
            Calls(original, NamedAlert, 0);
            break;
        case "System.Void GameManager::CheckWinConditions()":
            CheckVictory(original);
            break;
        case "System.Void ScoreScreen::Update()":
            var result = Calls(original, "!0 Unity.Netcode.NetworkVariable`1<GameResult>::get_Value()")[0];
            Require(result.Previous?.Operand is FieldReference { Name: "CurrentGameResult" } &&
                result.Next?.OpCode.Code == Code.Stloc_0, "The scoreboard reads the current result on each update.");
            break;
        case "System.Void GameScreen::InitializePlanElements()":
            Calls(original, "System.String Extensions::TranslateEnum<GameGoal>(T)", hasThis: false);
            break;
        case "System.Void GameScreen::ShowGoalCompletedMessage(GameGoal,System.Int32,System.String)":
            Calls(original, "System.String S::Translate(System.String,LocParam[])", 2, hasThis: false);
            break;
        case "System.Void MusicPlayer::Update()":
            CheckMusic(original);
            break;
        case "System.Void RatController::Update()":
            CheckNativeHunger(original);
            break;
        case "System.Boolean StealInteractable::CanBeInteractedBy(PlayerController)":
        case "System.Boolean RingInteractable::CanBeInteractedBy(PlayerController)":
            var held = Calls(original, "PlayerController PickUpInteractable::get_HeldBy()")[0];
            var goal = Calls(original, "System.Boolean GameManager::GoalIsActive(GameGoal)")[0];
            var pickup = Calls(original, "System.Boolean PickUpInteractable::CanBeInteractedBy(PlayerController)")[0];
            Require(held.Offset < goal.Offset && goal.Offset < pickup.Offset &&
                (original.DeclaringType.Name == "RingInteractable" ? goal.Previous?.OpCode.Code == Code.Ldc_I4_5 :
                    goal.Previous?.Operand is MethodReference { FullName: "GameGoal StealInteractable::get_GameGoal()" }) &&
                original.Body.Instructions.Where(i => i.Offset > goal.Offset && i.Offset < pickup.Offset &&
                    i.OpCode.Code == Code.Isinst).Select(i => ((TypeReference)i.Operand).Name)
                    .SequenceEqual(new[] { "ChefController", "GhostController" }) && pickup.Next?.OpCode.Code == Code.Ret,
                "The goal gate must follow the carrier check and preserve native role restrictions and pickup eligibility.");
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
    // 活鼠读取实际距离和最近见过厨师的时间。幽灵的远距离和不可见值是隐身时使用的中性参数。
    const string source = "FMODUnity.StudioEventEmitter MusicPlayer::RatMusic";
    const string setter = "System.Void FMODUnity.StudioEventEmitter::SetParameter(System.String,System.Single,System.Boolean)";
    foreach (var (name, field, neutral) in new[] { ("ChefDistance", "DistanceToChef", 1000f), ("ChefInView", "timeSinceChefVisible", 0f) })
    {
        var labels = original.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldstr &&
            i.Operand as string == name && LoadsField(i.Previous, source)).ToArray();
        Require(labels.Length == 2 && LoadsField(labels[0].Next?.Next, $"System.Single MusicPlayer::{field}") &&
            labels[1].Next?.OpCode.Code == Code.Ldc_R4 && labels[1].Next.Operand is float value && value == neutral,
            $"MusicPlayer: expected live {field} and neutral ghost {name}.");
        foreach (var label in labels)
        {
            var write = label.Next;
            while (write != null && write.OpCode.FlowControl != FlowControl.Call)
                write = write.Next;
            Require(write?.Previous?.OpCode.Code == Code.Ldc_I4_0 &&
                write.Operand is MethodReference call && call.FullName == setter,
                $"MusicPlayer: expected the native FMOD setter and seek behavior for {name}.");
        }
    }
    var reads = original.Body.Instructions.Where(i => LoadsField(i, "System.Single MusicPlayer::DistanceToChef")).ToArray();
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
            continue; // Harmony passes this from the prefix to the postfix or finalizer.
        string supplied = arg.ParameterType is ByReferenceType byRef ? byRef.ElementType.FullName : arg.ParameterType.FullName;
        var parameter = original.Parameters.FirstOrDefault(p => p.Name == arg.Name);
        string? actual = arg.Name switch
        {
            "__instance" => original.DeclaringType.FullName,
            "__result" => original.ReturnType.FullName,
            "__runOriginal" => "System.Boolean",
            "__exception" when patch.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyFinalizer") => "System.Exception",
            _ when arg.Name.StartsWith("___", StringComparison.Ordinal) =>
                original.DeclaringType.Fields.FirstOrDefault(f => f.Name == arg.Name[3..])?.FieldType.FullName,
            // 只允许鼠夹前缀改写原版 out rc。其它参数的引用类型仍然严格核对。
            "rc" when original.FullName == TrapHit && parameter is { IsOut: true, ParameterType: ByReferenceType output } &&
                arg.ParameterType.IsByReference &&
                patch.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPrefix") => output.ElementType.FullName,
            _ => parameter?.ParameterType.FullName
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
