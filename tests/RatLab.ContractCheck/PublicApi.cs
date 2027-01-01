using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Mono.Cecil;

// 只读公开元数据，按签名比较，不加载游戏或运行插件。类型行也是识别既有接口的依据。
internal static class PublicApi
{
    internal static int List(string path)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(path);
        Console.WriteLine("# 用 --list-api <dll> 导出候选清单。审阅差异后更新此文件并重新编译检查器。");
        Console.WriteLine("# <version> 随插件版本变化。其他常量、枚举值与可选参数默认值都参与比较。");
        foreach (var line in Members(assembly.MainModule).Select(m => m.Line).Order(StringComparer.Ordinal))
            Console.WriteLine(line);
        return 0;
    }

    internal static bool Check(string path)
    {
        using var module = ModuleDefinition.ReadModule(path);
        return Check(module);
    }

    internal static bool Check(ModuleDefinition module)
    {
        string name = module.Assembly.Name.Name;
        using var stream = typeof(PublicApi).Assembly.GetManifestResourceStream(name + ".txt");
        if (stream == null)
        {
            Console.Error.WriteLine($"{name}: no public API baseline.");
            return false;
        }
        using var reader = new StreamReader(stream);
        var saved = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
            if (line.Length != 0 && !line.StartsWith('#'))
                saved.Add(line);
        if (saved.Count == 0)
            throw new InvalidDataException($"Empty public API baseline for {name}.");

        var current = Members(module).ToArray();
        var missing = saved.Except(current.Select(m => m.Line), StringComparer.Ordinal).ToArray();
        // 普通新增成员不影响基线。给已有接口新增必需成员会让第三方实现失效。
        var required = current.Where(m => m.Owner != null && saved.Contains(m.Owner) && !saved.Contains(m.Line)).ToArray();
        foreach (string old in missing)
            Console.Error.WriteLine($"{name}: missing or changed public API: {old}");
        foreach (var member in required)
            Console.Error.WriteLine($"{name}: existing implementations now require: {member.Line}");
        Console.WriteLine($"{name}: {saved.Count} baseline entries, {missing.Length} missing, {required.Length} new requirements.");
        return missing.Length == 0 && required.Length == 0;
    }

    private static bool Visible(TypeDefinition t) => t.IsPublic || t.IsNestedPublic && Visible(t.DeclaringType);

    private static IEnumerable<(string Line, string? Owner)> Members(ModuleDefinition module)
    {
        foreach (var t in module.GetTypes().Where(Visible))
        {
            string kind = t.IsInterface ? "interface" : t.IsEnum ? "enum : " + t.Fields.Single(f => f.Name == "value__").FieldType.FullName :
                t.IsValueType ? "struct" : t.IsAbstract && t.IsSealed ? "static class" :
                (t.IsAbstract ? "abstract " : t.IsSealed ? "sealed " : "") + "class : " + t.BaseType.FullName;
            string header = $"{t.FullName} | {kind}";
            yield return (header, null);
            foreach (var parent in t.Interfaces)
                yield return ($"{t.FullName} | implements {parent.InterfaceType.FullName}", t.IsInterface ? header : null);
            foreach (var f in t.Fields.Where(f => f.IsPublic && !(t.IsEnum && f.Name == "value__")))
            {
                bool version = f.Name == "Version" && t.FullName is "RatLab.API.Panel" or "RatLab.MapLoader.Map";
                string value = f.IsLiteral ? " = " + (version ? "<version>" : JsonSerializer.Serialize(f.Constant)) : "";
                string flags = f.IsLiteral ? "const " : (f.IsStatic ? "static " : "") + (f.IsInitOnly ? "readonly " : "");
                yield return ($"{t.FullName} | {flags}{f.FieldType.FullName} {f.Name}{value}", null);
            }
            // 分开记录每个公开访问器。只读属性新增 setter 可以通过，移除 getter 会报错。
            // 能继承的类里，受保护的成员也是给作者用的。去掉 virtual 会让重写的方法编不过，所以一并记下。
            foreach (var m in t.Methods.Where(m => m.IsPublic || !t.IsSealed && (m.IsFamily || m.IsFamilyOrAssembly)))
            {
                string flags = (m.IsPublic ? "" : m.IsVirtual && !m.IsAbstract ? "protected virtual " : "protected ") + (m.IsStatic ? "static " : "") + (m.IsAbstract ? "abstract " : "") +
                    (m.IsGetter || m.IsSetter ? "property " : m.IsAddOn || m.IsRemoveOn ? "event " : "");
                if (m.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.ExtensionAttribute"))
                    flags += "extension ";
                string args = string.Join(", ", m.Parameters.Select(Parameter));
                string arity = m.HasGenericParameters ? "`" + m.GenericParameters.Count : "";
                yield return ($"{t.FullName} | {flags}{m.ReturnType.FullName} {m.Name}{arity}({args})", m.IsAbstract ? header : null);
            }
        }
    }

    private static string Parameter(ParameterDefinition p)
    {
        string mode = p.IsOut ? "out " : p.IsIn ? "in " : p.ParameterType.IsByReference ? "ref " :
            p.CustomAttributes.Any(a => a.AttributeType.FullName == "System.ParamArrayAttribute") ? "params " : "";
        string value = p.HasConstant ? (p.IsOptional ? " = " : " const ") + JsonSerializer.Serialize(p.Constant) :
            p.IsOptional ? " [optional]" : "";
        var type = p.ParameterType is ByReferenceType byRef ? byRef.ElementType : p.ParameterType;
        return $"{mode}{type.FullName} {p.Name}{value}";
    }
}
