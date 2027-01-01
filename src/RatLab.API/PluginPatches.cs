using System;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace RatLab.API;

/// <summary>补丁全部装好后才登记选项与事件。启动失败只停用当前插件。</summary>
public static class PluginPatches
{
    public static void Install(BaseUnityPlugin plugin, string id, Action register = null, Action unregister = null,
        string dependency = null) => Initialize(plugin, id, register, unregister, dependency, patch: true);

    /// <summary>无补丁模块沿用相同的依赖检查和失败回收，不扫描程序集。</summary>
    public static void Register(BaseUnityPlugin plugin, string id, Action register, Action unregister) =>
        Initialize(plugin, id, register, unregister, null, patch: false);

    // 直接覆盖安装包不会移走已停用的插件。只认原来的完整 GUID。
    internal static string RetiredFile(string id) => id switch
    {
        "ratlab.maploader" => "RatLab.MapLoader.dll",
        "ratlab.multiplayer" => "RatLab.Multiplayer.dll",
        _ => null
    };

    private static void Initialize(BaseUnityPlugin plugin, string id, Action register, Action unregister,
        string dependency, bool patch)
    {
        Harmony harmony = null;
        bool registering = false;
        try
        {
            if (RetiredFile(id) is string file)
                throw new InvalidOperationException(
                    $"{id} is retired. Close the game and move {file} out of the game folder. Check BepInEx/plugins and its subfolders.");
            // Chainloader 在 Awake 返回后仍会登记被禁用的实例。
            if (id != Panel.Id)
                RequireActive(Panel.Id);
            if (LobbySync.IsBundled(id))
                RequireSameRelease(id);
            if (dependency != null)
                RequireActive(dependency);

            if (patch)
            {
                var assembly = plugin.GetType().Assembly;
                // HarmonyX 2.9 遇到部分类型无法加载时会跳过它们。先让原始加载异常传到这里。
                _ = assembly.GetTypes();
                harmony = new Harmony(id);
                harmony.PatchAll(assembly);
            }
            registering = true;
            register?.Invoke();
        }
        catch (Exception error)
        {
            plugin.enabled = false;
            try
            {
                harmony?.UnpatchSelf();
            }
            catch (Exception cleanup)
            {
                error = new AggregateException(error, cleanup);
            }
            try
            {
                if (registering)
                    unregister?.Invoke();
            }
            catch (Exception cleanup)
            {
                error = new AggregateException(error, cleanup);
            }
            Debug.LogException(new InvalidOperationException($"[{id}] Initialization failed. Plugin disabled.", error));
        }
    }

    private static void RequireActive(string id)
    {
        if (!Chainloader.PluginInfos.TryGetValue(id, out var info) || !info?.Instance || !info.Instance.isActiveAndEnabled)
            throw new InvalidOperationException($"Required plugin {id} is inactive.");
    }

    // 只换了一部分 DLL 时，旧插件照样能加载，到对局里才出错。
    // 反过来核心更旧时，BepInEx 按依赖里的最低版本拒绝加载其余插件，走不到这里。
    private static void RequireSameRelease(string id)
    {
        string own = Chainloader.PluginInfos[id].Metadata.Version.ToString();
        if (own != Panel.Version)
            throw new InvalidOperationException(
                $"{id} {own} does not match {Panel.Id} {Panel.Version}. Replace all five Rat Lab DLLs with the same release.");
    }
}
