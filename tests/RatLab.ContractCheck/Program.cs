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
    ["RatLab.Advanced"] = ("ratlab.advanced", 22)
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

    int patches = 0;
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
            patches++;
            Console.WriteLine($"  {target}.{member} -> {type.Name}.{method.Name}");
        }
    }
    Require(patches == item.Value.Patches, $"{name}: {patches} unexpected patch count.");
    if (name == "RatLab.API")
        CheckTaunt(taunt ?? throw new InvalidDataException("API must handle taunts before TauntClientRpc sends."));
    if (name == "RatLab.Advanced")
        CheckBellSound(module);

    int refs = 0;
    foreach (var member in module.GetMemberReferences())
    {
        string scope = member.DeclaringType.Scope.Name;
        if (scope is "mscorlib" or "netstandard" || scope.StartsWith("System", StringComparison.Ordinal))
            continue;
        Require(member.Resolve() != null, $"Unresolved member: {member.FullName}");
        refs++;
    }
    Console.WriteLine($"{name}: {patches} patch targets, {refs} external member references verified.");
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

static void CheckTranspiler(MethodDefinition original)
{
    Require(original.HasBody && !original.IsStatic,
        $"Unexpected method kind or missing IL: {original.FullName}");
    switch (original.FullName)
    {
        case "System.Void MusicPlayer::Update()":
            CheckMusic(original);
            break;
        case "System.Void RatAnimation::LateUpdate()":
            Calls(original, "System.Boolean RatController::IsStunnedOrDead()", 4);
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
