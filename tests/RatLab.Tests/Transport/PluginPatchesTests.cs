using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport;

[Collection("Network transport")]
public sealed class PluginPatchesTests : IDisposable
{
    private const string Module = "ratlab.advanced";
    private readonly BaseUnityPlugin _plugin = new();
    private readonly List<Exception> _errors = new();

    public PluginPatchesTests()
    {
        Chainloader.PluginInfos[Panel.Id] = new PluginInfo { Instance = new BaseUnityPlugin() };
        Chainloader.PluginInfos[Module] = new PluginInfo
        {
            Metadata = new BepInPlugin(Module, "", Panel.Version),
            Instance = _plugin
        };
        Harmony.Installed.Add(Panel.Id);
        Debug.ExceptionLogged = _errors.Add;
    }

    public void Dispose()
    {
        Round.Shutdown();
        Debug.ExceptionLogged = null;
        Chainloader.PluginInfos.Clear();
        Harmony.Installed.Clear();
        Harmony.Failure = null;
        GameManager.instance = null;
        NetworkManager.Singleton = null;
    }

    private Exception Failure()
    {
        var logged = Assert.IsType<InvalidOperationException>(Assert.Single(_errors));
        Assert.Contains(Module, logged.Message);
        Assert.False(_plugin.enabled);
        Assert.Equal(Panel.Id, Assert.Single(Harmony.Installed));
        return logged.InnerException;
    }

    [Fact]
    public void FailedPatchRemovesOnlyItsOwnerBeforeRegistration()
    {
        Harmony.Failure = new MissingMethodException("Patch target");
        bool registered = false;
        PluginPatches.Install(_plugin, Module, () => registered = true);
        Assert.Same(Harmony.Failure, Failure());
        Assert.False(registered);
    }

    [Fact]
    public void DisabledBaseCannotStartDependentPatches()
    {
        Chainloader.PluginInfos[Panel.Id].Instance.enabled = false;
        PluginPatches.Install(_plugin, Module);
        Assert.Contains(Panel.Id, Failure().Message);
    }

    [Fact]
    public void AnOlderBundledDllIsDisabledAndNamedBeforeItsPatches()
    {
        Chainloader.PluginInfos[Module].Metadata = new BepInPlugin(Module, "", "0.0.1");
        PluginPatches.Install(_plugin, Module);
        Assert.Contains($"{Module} 0.0.1 is older than {Panel.Id} {Panel.Version}", Failure().Message);
    }

    [Fact]
    public void AnExternalPluginKeepsItsOwnVersion()
    {
        const string id = "example.teabreak";
        var plugin = new BaseUnityPlugin();
        Chainloader.PluginInfos[id] = new PluginInfo { Metadata = new BepInPlugin(id, "", "1.1.0"), Instance = plugin };
        PluginPatches.Install(plugin, id);
        Assert.Empty(_errors);
        Assert.True(plugin.enabled);
        Assert.Contains(id, Harmony.Installed);
    }

    [Fact]
    public void FailedRegistrationReleasesCallbacksAndDisablesTheModule()
    {
        NetworkManager.Singleton = new NetworkManager { IsHost = true };
        GameManager.instance = new GameManager();
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        var failure = new InvalidOperationException("Settings registration failed");
        bool installed = false, called = false;
        void Observe(GameManager game) => called = true;
        PluginPatches.Install(_plugin, Module, () =>
        {
            installed = Harmony.Installed.Contains(Module);
            Round.Started += Observe;
            throw failure;
        }, () => Round.Started -= Observe);
        Assert.True(installed);
        Assert.Same(failure, Failure());
        typeof(Round).GetMethod("Begin", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, [GameManager.instance]);
        Assert.True(Round.Active);
        Assert.False(called);
    }
}
