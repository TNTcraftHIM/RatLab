using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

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
    ["RatLab.Multiplayer"] = ("ratlab.multiplayer", 2),
    ["RatLab.QoL"] = ("ratlab.qol", 4),
    ["RatLab.Advanced"] = ("ratlab.advanced", 12)
};

foreach (var item in expected)
{
    string name = item.Key;
    using var plugin = AssemblyDefinition.ReadAssembly(Path.Combine(args[2], name + ".dll"), options);
    var module = plugin.MainModule;
    var entry = module.Types.Single(t => t.BaseType?.FullName == "BepInEx.BaseUnityPlugin");
    var pluginId = entry.CustomAttributes.Single(a => a.AttributeType.Name == "BepInPlugin").ConstructorArguments[0];
    Require((string)pluginId.Value == item.Value.Id, $"Bad BepInPlugin identity on {name}");
    var dependencies = entry.CustomAttributes.Where(a => a.AttributeType.Name == "BepInDependency").ToArray();
    var siblings = module.AssemblyReferences.Where(a => a.Name.StartsWith("RatLab.", StringComparison.Ordinal)).ToArray();
    if (name == "RatLab.API")
        Require(siblings.Length == 0 && dependencies.Length == 0, "API has a reverse dependency.");
    else
    {
        Require(siblings.Single().Name == "RatLab.API", $"{name} must only reference RatLab.API.");
        Require((string)dependencies.Single().ConstructorArguments[0].Value == "ratlab.api", $"{name} requires Base.");
    }

    int patches = 0;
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
            if (!method.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyTranspiler"))
                CheckParameters(method, candidates[0]);
            else if (target == "MusicPlayer" && member == "Update")
                Require(candidates[0].Body.Instructions.Count(i => i.Operand as string == "ChefDistance") >= 1,
                    "MusicPlayer no longer updates ChefDistance. Re-check the stealth audio binding.");
            else if (target == "RatAnimation" && member == "LateUpdate")
                Require(candidates[0].Body.Instructions.Count(i => i.Operand is MethodReference called &&
                    called.DeclaringType.Name == "RatController" && called.Name == "IsStunnedOrDead") == 4,
                    "Rat death animation changed. Re-check projection eye, pose and tail conditions.");
            else
                throw new InvalidDataException($"Missing contract check for {target}.{member} transpiler.");
            patches++;
            Console.WriteLine($"  {target}.{member} -> {type.Name}.{method.Name}");
        }
    }
    Require(patches == item.Value.Patches, $"{name}: {patches} unexpected patch count.");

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
