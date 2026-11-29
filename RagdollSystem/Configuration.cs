// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using Dalamud.Plugin;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RagdollSystem.Animation;

namespace RagdollSystem;

/// <summary>Ragdoll page > Mounts &amp; NPCs > "Exact character collision": a capsule per bone, or the other characters'
/// rendered models (the stored numbers are FFXIV-CombatSimulator's; 1 and 3 were retired there).</summary>
public enum RagdollNpcCollisionMode
{
    BoneCapsule = 0,
    Mesh = 2,
}

/// <summary>
/// The plugin's settings. The option names, meanings and defaults are FFXIV-CombatSimulator's (the shared host files
/// read them by name); the exceptions are marked. The class keeps its name: Dalamud saves it as
/// "RagdollSystem.Configuration, RagdollSystem", and a saved file only loads into a type of that name.
/// </summary>
[Serializable]
public class Configuration : IPluginConfiguration
{
    /// <summary>1: up to 2.8 (its own physics, per-bone tables). 2: from 3.0 (AdvancedRagdoll); see
    /// <see cref="MigrateFromVersion1"/>. A new install starts at 2.</summary>
    public int Version { get; set; } = CurrentVersion;
    private const int CurrentVersion = 2;

    /// <summary>Everything in the saved file that is not an option any more. The migrations read what they need from
    /// it; then it is cleared (this plugin has no private module whose keys it must keep).</summary>
    [JsonExtensionData]
    public IDictionary<string, JToken>? RetiredFields { get; set; }

    public bool ShowMainWindow { get; set; } = false;
    public float SidebarWidth { get; set; } = 130f;

    // ---- Ragdoll Trigger ----
    public bool EnableRagdoll { get; set; } = true;
    public float RagdollActivationDelay { get; set; } = 1.0f;
    // When physics takes over from the death animation: index into RagdollTrigger.Labels (0 = after the delay above).
    // A config saved by 2.8 (fixed delay only) is set to 0 once (MigrateFromVersion1).
    public int RagdollTriggerMode { get; set; } = 5;
    public RagdollDeathGuidance RagdollDeathGuidance { get; set; } = RagdollDeathGuidance.Limp;

    // ---- Ground Detection ----
    public bool ExtendTerrainDetection { get; set; } = false;
    public bool RagdollExactGroundCollision { get; set; } = false;
    public bool RagdollWaterBuoyancy { get; set; } = true;
    public int RagdollWaterLiquid { get; set; } = 0;

    // ---- Weapon Drop ----
    public bool WeaponDropMeshCollision { get; set; } = false;
    public bool WeaponBodyMeshContacts { get; set; } = false;

    // ---- Hair Physics ----
    public bool RagdollHairPhysics { get; set; } = false;
    public bool RagdollHairBodyMesh { get; set; } = false;

    // ---- Soft Tissue ----
    public bool RagdollSoftTissueModBones { get; set; } = true;
    public string RagdollSoftTissueBonePrefixes { get; set; } = "iv_, ya_";
    public int RagdollSoftTissueScope { get; set; } = 0;
    public bool RagdollSoftTissueCollision { get; set; } = false;
    public bool RagdollSquashStretch { get; set; } = false;
    public float RagdollSquashIntensity { get; set; } = 0.5f;

    // ---- NPC Ragdoll (RagdollSystem: real deaths of nearby enemies, opt-in) ----
    public bool EnableNpcDeathRagdoll { get; set; } = false;
    // RagdollSystem only: a real enemy fades out a few seconds after it dies, so its fixed delay is its own.
    public float NpcRagdollActivationDelay { get; set; } = 0.5f;
    // RagdollSystem only: how many enemy bodies ragdoll at once; the oldest goes first.
    public int MaxNpcRagdolls { get; set; } = 5;
    public bool NpcRagdollFineDetail { get; set; } = false;

    // ---- Mounts & NPCs (collision with the characters around the body) ----
    public bool RagdollNpcCollision { get; set; } = true;
    public bool RagdollNpcCollisionAutoSize { get; set; } = true;
    public float RagdollNpcCollisionScale { get; set; } = 0.0001f;
    public RagdollNpcCollisionMode RagdollNpcCollisionMode { get; set; } = RagdollNpcCollisionMode.BoneCapsule;
    [JsonIgnore] public bool NpcCollisionActive => RagdollNpcCollision;

    // ---- Mesh Collision [Experimental] ----
    public bool RagdollMeshVolumes { get; set; } = false;
    public int RagdollMeshContactQuality { get; set; } = 50;
    public bool RagdollMeshCollisionLod { get; set; } = true;
    public float RagdollMeshLodToleranceMm { get; set; } = 5.5f;
    // A rebuild counter, not an option (Refresh Mesh); not saved.
    [JsonIgnore] public int RagdollMeshCacheRevision { get; private set; }
    public void RefreshRagdollMeshCache() => RagdollMeshCacheRevision = unchecked(RagdollMeshCacheRevision + 1);

    // ---- Not options here: what the shared host files ask, fixed for this plugin ----
    [JsonIgnore] public bool RagdollAnatomicalRom => false;
    [JsonIgnore] public bool RagdollVerboseLog => false;
    [JsonIgnore] public bool EnableCombatCompanions => false;
    [JsonIgnore] public bool PartyCompanionDeathRagdoll => false;
    [JsonIgnore] public bool KoStripAllies => false;
    [JsonIgnore] public List<string> DismemberPocBones { get; } = new();

    // ---- Armor Detachment ----
    public Dev.ArmorDetachmentTrigger KoStripTrigger { get; set; } = Dev.ArmorDetachmentTrigger.Off;
    public bool KoStripHead { get; set; } = true;
    public bool KoStripBody { get; set; } = true;
    public bool KoStripHands { get; set; } = true;
    public bool KoStripLegs { get; set; } = true;
    public bool KoStripFeet { get; set; } = false;
    public bool KoStripEars { get; set; } = false;
    public bool KoStripNeck { get; set; } = false;
    public bool KoStripWrists { get; set; } = false;
    public bool KoStripRFinger { get; set; } = false;
    public bool KoStripLFinger { get; set; } = false;
    public bool KoStripEnemies { get; set; } = false;
    public bool KoStripPhysicsDrop { get; set; } = true;
    public bool KoStripPhysicsDropClothing { get; set; } = true;
    // RagdollSystem default on (Combat Simulator: off): after a real death the Return teleport is an area change, the
    // moment a dropped piece still alive can crash the game.
    public bool KoStripCloneAutoExpireEnabled { get; set; } = true;
    public float KoStripCloneAutoExpireSeconds { get; set; } = 2f;
    public const int KoStripClothHoldPresetDefault = 5;
    public int KoStripClothHoldPreset { get; set; } = KoStripClothHoldPresetDefault;
    public int KoStripTopHolds { get; set; } =
        AdvancedRagdoll.Attachment.GarmentTether.TopWaist | AdvancedRagdoll.Attachment.GarmentTether.TopCollar |
        AdvancedRagdoll.Attachment.GarmentTether.TopLeftUpperArm | AdvancedRagdoll.Attachment.GarmentTether.TopLeftForearm |
        AdvancedRagdoll.Attachment.GarmentTether.TopRightUpperArm | AdvancedRagdoll.Attachment.GarmentTether.TopRightForearm;
    public int KoStripLowerHolds { get; set; } = 0;
    public int KoStripHangPull { get; set; } = 1;
    public float KoStripTopSlideDistance { get; set; } = 0.09f;
    public float KoStripLowerSlideDistance { get; set; } = 0.18f;

    [NonSerialized] private IDalamudPluginInterface? pluginInterface;

    public void Initialize(IDalamudPluginInterface pi)
    {
        pluginInterface = pi;
        var changed = false;
        if (Version < CurrentVersion)
        {
            MigrateFromVersion1();
            Version = CurrentVersion;
            changed = true;
        }
        changed |= Normalize();
        if (RetiredFields is { Count: > 0 })
        {
            RetiredFields.Clear();
            changed = true;
        }
        if (changed)
            Save();
    }

    public void Save() => pluginInterface?.SavePluginConfig(this);

    /// <summary>
    /// A config saved by 2.8: its own physics' options (gravity, solver, per-bone tables, bone profiles, the guided
    /// collapse tuning, hair rig, NPC solver, collision shapes, follow, duration) are gone, the library's fixed values
    /// apply. What still has a meaning is carried over the way FFXIV-CombatSimulator carried it over:
    /// <list type="bullet">
    /// <item>"Ragdoll starts" did not exist: physics started after the delay, so it is set to that (0).</item>
    /// <item>"Knee buckle on death" (GuidedCollapse.Enabled) becomes Death guidance Knee buckle, off becomes Limp.</item>
    /// <item>"Detach armor" (KoStripEnabled / KoStripOnHitEnabled) becomes the one trigger setting.</item>
    /// <item>The garment behaviours that were merged (cloth hold presets) map to the ones that remain.</item>
    /// </list>
    /// </summary>
    internal void MigrateFromVersion1()
    {
        RagdollTriggerMode = (int)AdvancedRagdoll.RagdollTriggerMode.FixedDelay;

        var fields = RetiredFields;
        if (fields == null)
            return;

        static bool Flag(IDictionary<string, JToken> f, string name)
            => f.TryGetValue(name, out var token) && token.Type == JTokenType.Boolean && token.Value<bool>();

        if (fields.TryGetValue("GuidedCollapse", out var guided))
        {
            var enabled = guided is JObject o && o.TryGetValue("Enabled", out var token)
                          && token.Type == JTokenType.Boolean && token.Value<bool>();
            RagdollDeathGuidance = RagdollDeathGuidances.FromRetiredKneeBuckleSwitch(enabled);
        }

        if (fields.ContainsKey("KoStripEnabled") || fields.ContainsKey("KoStripOnHitEnabled"))
            KoStripTrigger = Dev.ArmorDetachmentTriggers.FromRetiredSwitches(Flag(fields, "KoStripEnabled"), Flag(fields, "KoStripOnHitEnabled"));

        KoStripClothHoldPreset = KoStripClothHoldPreset switch
        {
            1 or 5 => KoStripClothHoldPreset,
            4 => 5,
            // The retired presets (Natural, Quick, Clingy, Slide to floor) all dropped the garment.
            _ => 1,
        };
    }

    /// <summary>Values the current options cannot hold, brought into range (every load). True when one changed.</summary>
    private bool Normalize()
    {
        var changed = false;
        // Convex hull (1) is gone; the animated mesh (3) is the mesh it refined (as in Combat Simulator).
        var mode = (int)RagdollNpcCollisionMode == 3 || RagdollNpcCollisionMode == RagdollNpcCollisionMode.Mesh
            ? RagdollNpcCollisionMode.Mesh : RagdollNpcCollisionMode.BoneCapsule;
        if (mode != RagdollNpcCollisionMode) { RagdollNpcCollisionMode = mode; changed = true; }

        var guidance = RagdollDeathGuidances.Clamp(RagdollDeathGuidance);
        if (guidance != RagdollDeathGuidance) { RagdollDeathGuidance = guidance; changed = true; }

        var trigger = (int)AdvancedRagdoll.RagdollTrigger.ClampMode(RagdollTriggerMode);
        if (trigger != RagdollTriggerMode) { RagdollTriggerMode = trigger; changed = true; }

        var maxNpc = Math.Clamp(MaxNpcRagdolls, 1, 20);
        if (maxNpc != MaxNpcRagdolls) { MaxNpcRagdolls = maxNpc; changed = true; }
        return changed;
    }

    // ---- Reset All to Defaults (the Ragdoll page) ----

    /// <summary>Restore every option on the pages to its default, except the two master switches (resetting them would
    /// turn the feature off) and the window state.</summary>
    public void ResetRagdollPageDefaults()
    {
        var defaults = new Configuration();
        foreach (var property in typeof(Configuration).GetProperties(
                     System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0) continue;
            if (property.GetCustomAttributes(typeof(JsonIgnoreAttribute), true).Length > 0) continue;
            if (property.Name is nameof(EnableRagdoll) or nameof(KoStripTrigger) or nameof(Version)
                or nameof(ShowMainWindow) or nameof(SidebarWidth) or nameof(RetiredFields)) continue;
            property.SetValue(this, property.GetValue(defaults));
        }
        Save();
    }

    /// <summary>Restore every Armor Detachment option except its trigger.</summary>
    public void ResetArmorDetachmentDefaults()
    {
        var defaults = new Configuration();
        foreach (var property in typeof(Configuration).GetProperties(
                     System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0) continue;
            if (!property.Name.StartsWith("KoStrip", StringComparison.Ordinal) || property.Name == nameof(KoStripTrigger)) continue;
            property.SetValue(this, property.GetValue(defaults));
        }
        Save();
    }
}
