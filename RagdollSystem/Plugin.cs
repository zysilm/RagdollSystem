// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using RagdollSystem.Animation;
using RagdollSystem.Core;
using RagdollSystem.Game;
using RagdollSystem.Gui;
using RagdollSystem.Integration;
using RagdollSystem.Safety;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace RagdollSystem;

/// <summary>
/// Ragdoll physics on real deaths. The physics is the AdvancedRagdoll library; its game side (the host files under
/// Animation/, Core/, Dev/, Integration/ and Safety/) is synced from FFXIV-CombatSimulator (tools/Sync-FromCombatSim.ps1).
/// This file, <see cref="Bodies"/>, <see cref="DeathDetector"/>, <see cref="NearbyColliders"/>, the configuration and
/// the window are this plugin's own.
/// </summary>
public sealed class RagdollSystemPlugin : IDalamudPlugin
{
    private const string CommandName = "/ragdoll";

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commandManager;
    private readonly IClientState clientState;
    private readonly IFramework framework;
    private readonly IPluginLog log;

    private readonly Configuration config;
    private readonly BoneTransformService boneTransformService;
    private readonly MovementBlockHook movementBlockHook;
    private readonly GlamourerIpc glamourerIpc;
    private readonly Bodies bodies;
    private readonly DeathDetector deathDetector;
    private readonly MainWindow mainWindow;

    public RagdollSystemPlugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IClientState clientState,
        IObjectTable objectTable,
        IFramework framework,
        IGameInteropProvider gameInterop,
        IDataManager dataManager,
        IGameGui gameGui,
        IChatGui chatGui,
        ICondition condition,
        ISigScanner sigScanner,
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.commandManager = commandManager;
        this.clientState = clientState;
        this.framework = framework;
        this.log = log;

        Services.Init(pluginInterface, clientState, objectTable, framework,
            gameInterop, dataManager, gameGui, chatGui, condition, log);

        config = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        config.Initialize(pluginInterface);

        boneTransformService = new BoneTransformService(gameInterop, sigScanner, log);
        // The ragdoll host wants it, for a body it moves by its object position; this plugin never moves a character
        // the server owns, so its hooks stay disabled (nothing is blocked, nothing is detoured).
        movementBlockHook = new MovementBlockHook(gameInterop, clientState, log);
        glamourerIpc = new GlamourerIpc(pluginInterface, log);
        bodies = new Bodies(config, boneTransformService, movementBlockHook, glamourerIpc, objectTable, pluginInterface, log);
        deathDetector = new DeathDetector(clientState, objectTable, log, bodies.IsHelperClone);
        mainWindow = new MainWindow(config, bodies, log);

        deathDetector.OnPlayerDeath += OnPlayerDeath;
        deathDetector.OnPlayerRevive += OnPlayerRevive;
        deathDetector.OnNpcDeath += OnNpcDeath;

        commandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open Ragdoll System settings.",
        });

        pluginInterface.UiBuilder.Draw += OnDraw;
        pluginInterface.UiBuilder.OpenMainUi += OnOpenMainUi;
        pluginInterface.UiBuilder.OpenConfigUi += OnOpenMainUi;
        framework.Update += OnFrameworkUpdate;
        clientState.TerritoryChanged += OnTerritoryChanged;
        clientState.Logout += OnLogout;

        log.Info($"Ragdoll System {typeof(RagdollSystemPlugin).Assembly.GetName().Version} loaded.");
    }

    public void Dispose()
    {
        framework.Update -= OnFrameworkUpdate;
        clientState.TerritoryChanged -= OnTerritoryChanged;
        clientState.Logout -= OnLogout;
        pluginInterface.UiBuilder.Draw -= OnDraw;
        pluginInterface.UiBuilder.OpenMainUi -= OnOpenMainUi;
        pluginInterface.UiBuilder.OpenConfigUi -= OnOpenMainUi;
        commandManager.RemoveHandler(CommandName);

        deathDetector.OnPlayerDeath -= OnPlayerDeath;
        deathDetector.OnPlayerRevive -= OnPlayerRevive;
        deathDetector.OnNpcDeath -= OnNpcDeath;
        deathDetector.Dispose();

        bodies.Dispose();
        movementBlockHook.Dispose();
        boneTransformService.Dispose();

        log.Info("Ragdoll System unloaded.");
    }

    private void OnCommand(string command, string args)
    {
        config.ShowMainWindow = !config.ShowMainWindow;
        config.Save();
    }

    private void OnDraw()
    {
        if (config.ShowMainWindow)
            mainWindow.Draw();
    }

    private void OnOpenMainUi()
    {
        config.ShowMainWindow = true;
        config.Save();
    }

    private void OnFrameworkUpdate(IFramework fw)
    {
        try
        {
            var dt = (float)Math.Clamp(fw.UpdateDelta.TotalSeconds, 0.0, 0.1);
            deathDetector.Tick(config.EnableRagdoll && config.EnableNpcDeathRagdoll);
            bodies.Tick(dt);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Ragdoll System: error in framework update");
        }
    }

    private void OnPlayerDeath(nint address)
    {
        log.Info("Ragdoll: player death detected");
        bodies.OnPlayerDeath(address);
    }

    private void OnPlayerRevive(nint address)
    {
        log.Info("Ragdoll: player revived");
        bodies.OnPlayerRevive(address);
        RestoreCharacterMotion(address);
    }

    private void OnNpcDeath(nint address, uint gameObjectId) => bodies.OnNpcDeath(address);

    private void OnTerritoryChanged(uint territoryId)
    {
        log.Info($"Ragdoll: territory changed to {territoryId} — all bodies removed");
        bodies.ClearAll();
        deathDetector.Reset();
    }

    private void OnLogout(int type, int code)
    {
        try
        {
            bodies.ClearAll();
            deathDetector.Reset();
        }
        catch (Exception ex)
        {
            log.Warning(ex, "Ragdoll: cleanup at logout failed");
        }
    }

    /// <summary>A revived player whose animation the ragdoll froze moves again, even if the ragdoll could not restore it.</summary>
    private unsafe void RestoreCharacterMotion(nint address)
    {
        if (address == nint.Zero || !AreaChange.WorldSafeForNativeWrites) return;
        ((Character*)address)->Timeline.OverallSpeed = 1.0f;
    }
}
