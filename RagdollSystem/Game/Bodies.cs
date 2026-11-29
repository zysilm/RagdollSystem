// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using RagdollSystem.Animation;
using RagdollSystem.Dev;
using RagdollSystem.Integration;

namespace RagdollSystem.Game;

/// <summary>
/// The bodies of real deaths: the player's ragdoll (one controller for the session, so hair physics also runs while
/// alive), enemies' ragdolls (queued, one started per frame and staggered, at most <see cref="Configuration.MaxNpcRagdolls"/>),
/// dropped weapons and armour coming off. The RagdollSystem counterpart of Combat Simulator's CorpseModule, driven by
/// <see cref="DeathDetector"/> instead of the combat engine.
/// </summary>
internal sealed class Bodies : IDisposable
{
    // As Combat Simulator: one NPC ragdoll built per frame, and a burst fanned out by up to 1.2 s.
    private const int NpcActivationsPerFrame = 1;
    private const float NpcStagger = 0.2f;
    private const float NpcMaxStagger = 1.2f;
    private const float SummaryIntervalSeconds = 10f;
    private const float CombatSimCheckIntervalSeconds = 2f;

    private readonly Configuration config;
    private readonly BoneTransformService boneService;
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly IPluginLog log;
    private readonly NearbyColliders colliders;

    private readonly Dictionary<nint, RagdollController> npcRagdolls = new();
    private readonly List<nint> npcOrder = new(); // oldest first
    private readonly Queue<nint> pendingNpcs = new();
    private readonly HashSet<nint> pendingNpcSet = new();
    private float npcStaggerBudget;
    private float summaryTimer;
    private float combatSimCheckTimer;

    public RagdollController PlayerRagdoll { get; }
    public WeaponDropController WeaponDrop { get; }
    public DismembermentController Clones { get; }
    public KoStripController ArmorDetachment { get; }

    /// <summary>Combat Simulator is loaded: it runs the same live hair physics on the player when its own option is on,
    /// so this plugin's hair then runs only while its ragdoll is active (two writers would fight).</summary>
    public bool CombatSimulatorLoaded { get; private set; }

    public int NpcRagdollCount => npcRagdolls.Count;

    public Bodies(Configuration config, BoneTransformService boneService, Safety.MovementBlockHook movementBlock,
        GlamourerIpc glamourer, IObjectTable objectTable, IDalamudPluginInterface pluginInterface, IPluginLog log)
    {
        this.config = config;
        this.boneService = boneService;
        this.pluginInterface = pluginInterface;
        this.log = log;

        DismembermentController? clones = null;
        colliders = new NearbyColliders(objectTable, address => clones?.IsHelperClone(address) == true);

        PlayerRagdoll = new RagdollController(boneService, colliders.AddAroundPlayer, movementBlock, config, log);
        WeaponDrop = new WeaponDropController(boneService, config, log, PlayerRagdoll);

        // No death animation for a separated head here (this plugin has no separation); the armour pieces never use it.
        clones = Clones = new DismembermentController(boneService, glamourer, null, objectTable, config, log);
        Clones.PlayerRagdollController = PlayerRagdoll;
        Clones.EnemyNpcIdentityResolver = address =>
            objectTable.CreateObjectReference(address) is Dalamud.Game.ClientState.Objects.Types.IBattleNpc bnpc
                ? (bnpc.BaseId, bnpc.NameId) : (0u, 0u);
        Clones.RagdollFor = RagdollFor;

        ArmorDetachment = new KoStripController(config, glamourer, Clones, log);
        ArmorDetachment.RagdollPhysicsStarted = address => RagdollFor(address)?.PhysicsStarted == true;

        UpdateCombatSimulatorLoaded();
    }

    /// <summary>The ragdoll driving a body: an enemy's own, else the player's when it is the player's.</summary>
    private RagdollController? RagdollFor(nint address)
        => npcRagdolls.TryGetValue(address, out var npc) ? npc
            : PlayerRagdoll.IsActive && PlayerRagdoll.TargetCharacterAddress == address ? PlayerRagdoll
            : null;

    /// <summary>For the helper clones' own checks (death detection, colliders).</summary>
    public bool IsHelperClone(nint address) => Clones.IsHelperClone(address);

    // ---- The player ----

    public void OnPlayerDeath(nint address)
    {
        if (!config.EnableRagdoll || address == nint.Zero) return;
        PlayerRagdoll.SetDismemberedBones(Array.Empty<string>());
        PlayerRagdoll.Activate(address);
        // At the moment of death, not after the ragdoll delay.
        WeaponDrop.SpawnFor(address);
        // Now ("On KO") or when the ragdoll starts ("On ragdoll activated").
        ArmorDetachment.StripOnKo(address);
        // The nearby characters are gathered when the physics starts (the library logs "NPC bone collision — N NPCs").
        log.Info($"Ragdoll: player died — ragdoll armed (collision with the nearest {NearbyColliders.MaxCount} " +
                 $"characters within {NearbyColliders.Radius:0} m)");
    }

    public void OnPlayerRevive(nint address)
    {
        PlayerRagdoll.Deactivate();
        WeaponDrop.RemoveFor(address);
        ArmorDetachment.Reset();
        Clones.RemoveAll();
    }

    /// <summary>Ragdoll page > Ragdoll Trigger > "Ragdoll Now".</summary>
    public void TogglePlayerRagdollNow(nint address, bool on)
    {
        if (on) PlayerRagdoll.Activate(address);
        else PlayerRagdoll.Deactivate();
    }

    // ---- Enemies ----

    public void OnNpcDeath(nint address)
    {
        if (address == nint.Zero || !config.EnableRagdoll || !config.EnableNpcDeathRagdoll) return;
        // The enemy's armour comes off with the player's settings ("Enemies" ticked; humanoids wearing equipment).
        ArmorDetachment.StripOtherOnKo(address, ally: false);
        if (npcRagdolls.ContainsKey(address) || !pendingNpcSet.Add(address)) return;
        pendingNpcs.Enqueue(address);
    }

    public void Tick(float deltaTime)
    {
        npcStaggerBudget = MathF.Max(0f, npcStaggerBudget - deltaTime);

        combatSimCheckTimer -= deltaTime;
        if (combatSimCheckTimer <= 0f)
        {
            combatSimCheckTimer = CombatSimCheckIntervalSeconds;
            UpdateCombatSimulatorLoaded();
        }
        PlayerRagdoll.RunAnimatedHair = !CombatSimulatorLoaded;

        // Committing a detachment writes the source's equipment and spawns clones; the game frees actors during an
        // area change while the local player is still there, so it waits (Core.AreaChange).
        if (!Core.AreaChange.InProgress) ArmorDetachment.Tick(deltaTime);
        else if (ArmorDetachment.HasWork) Core.AreaChange.NoteSkipped("armour detachment paused");

        RemoveFinishedNpcRagdolls();

        if (!config.EnableRagdoll || !config.EnableNpcDeathRagdoll)
        {
            pendingNpcs.Clear();
            pendingNpcSet.Clear();
        }
        for (var i = 0; i < NpcActivationsPerFrame && pendingNpcs.Count > 0 && !Core.AreaChange.InProgress; i++)
        {
            var address = pendingNpcs.Dequeue();
            pendingNpcSet.Remove(address);
            ActivateNpc(address);
        }

        summaryTimer -= deltaTime;
        if (summaryTimer <= 0f)
        {
            summaryTimer = SummaryIntervalSeconds;
            if (PlayerRagdoll.IsActive || npcRagdolls.Count > 0 || pendingNpcs.Count > 0)
                log.Info($"Ragdoll: player {(PlayerRagdoll.IsActive ? PlayerRagdoll.PhysicsStarted ? "physics" : "armed" : "off")}, " +
                         $"enemies {npcRagdolls.Count} (+{pendingNpcs.Count} queued, max {config.MaxNpcRagdolls}), " +
                         $"live hair {(PlayerRagdoll.RunAnimatedHair ? "on" : "off (Combat Simulator loaded)")}");
        }
    }

    private void ActivateNpc(nint address)
    {
        if (address == nint.Zero || npcRagdolls.ContainsKey(address)) return;

        // The weapon is released at once; only the body waits for the activation delay.
        WeaponDrop.SpawnFor(address);

        while (npcRagdolls.Count >= Math.Max(1, config.MaxNpcRagdolls) && npcOrder.Count > 0)
            RemoveNpc(npcOrder[0], "the oldest of the maximum");

        // Lightweight: no collision with other characters and no movement hook, so the plugin never writes the
        // position of a character the server owns.
        var controller = new RagdollController(boneService, config, log);
        controller.SetDismemberedBones(Array.Empty<string>());
        controller.Activate(address, config.NpcRagdollActivationDelay,
            AdvancedRagdoll.RagdollTrigger.ClampMode(config.RagdollTriggerMode), npcStaggerBudget);
        npcStaggerBudget = MathF.Min(npcStaggerBudget + NpcStagger, NpcMaxStagger);
        npcRagdolls[address] = controller;
        npcOrder.Add(address);
        log.Info($"Ragdoll: enemy 0x{address:X} died — ragdoll armed ({npcRagdolls.Count} of at most {config.MaxNpcRagdolls})");
    }

    /// <summary>Enemy bodies whose character is gone (it faded out, or its slot was reused) deactivate themselves; drop
    /// them here.</summary>
    private void RemoveFinishedNpcRagdolls()
    {
        for (var i = npcOrder.Count - 1; i >= 0; i--)
        {
            var address = npcOrder[i];
            if (npcRagdolls.TryGetValue(address, out var controller) && controller.IsActive) continue;
            RemoveNpc(address, null);
        }
    }

    private void RemoveNpc(nint address, string? why)
    {
        if (npcRagdolls.Remove(address, out var controller))
            controller.Dispose();
        npcOrder.Remove(address);
        WeaponDrop.RemoveFor(address);
        if (why != null) log.Info($"Ragdoll: enemy 0x{address:X} body removed ({why})");
    }

    /// <summary>Zone change, logout, unload: everything goes.</summary>
    public void ClearAll()
    {
        pendingNpcs.Clear();
        pendingNpcSet.Clear();
        foreach (var controller in npcRagdolls.Values)
            controller.Dispose();
        npcRagdolls.Clear();
        npcOrder.Clear();
        PlayerRagdoll.Deactivate();
        WeaponDrop.RemoveAll();
        Clones.RemoveAll();
        ArmorDetachment.Reset();
    }

    private void UpdateCombatSimulatorLoaded()
    {
        try
        {
            CombatSimulatorLoaded = pluginInterface.InstalledPlugins.Any(p => p.IsLoaded && p.InternalName == "CombatSimulator");
        }
        catch (Exception ex)
        {
            log.Warning(ex, "Ragdoll: could not list the installed plugins");
        }
    }

    public void Dispose()
    {
        // The order of Combat Simulator: armour detachment, the ragdoll, dropped weapons, the clones.
        ArmorDetachment.Dispose();
        foreach (var controller in npcRagdolls.Values)
            controller.Dispose();
        npcRagdolls.Clear();
        PlayerRagdoll.Dispose();
        WeaponDrop.Dispose();
        Clones.Dispose();
    }
}
