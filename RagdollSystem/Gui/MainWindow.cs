// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using RagdollSystem.Game;

namespace RagdollSystem.Gui;

/// <summary>
/// The settings window. The Ragdoll page mirrors FFXIV-CombatSimulator's Ragdoll tab (same headers, options, labels
/// and help texts) without what only a simulated battle has; the Armor Detachment page is its Armor Detachment
/// sections (<see cref="MainWindow"/>.ArmorDetachment.cs).
/// </summary>
public partial class MainWindow
{
    private readonly Configuration config;
    private readonly Bodies bodies;
    private readonly IPluginLog log;

    private static readonly string[] TabNames = { "Ragdoll", "Armor Detachment" };
    private int selectedTab;

    private static readonly string[] WeaponCollisionLabels = { "Simple", "Body mesh", "Full mesh" };
    private static readonly string[] SoftTissueLabels = { "Off", "Mod bones", "All bones", "All bones except digits" };
    private static readonly string[] SquashLabels = { "Off", "Subtle", "Normal", "Strong" };
    private static readonly float[] SquashIntensities = { 0f, 0.25f, 0.5f, 1f };
    private static readonly string[] MeshCollisionPerformanceLabels = { "Quality", "Balanced", "Performance" };
    private static readonly int[] MaxNpcChoices = { 1, 2, 3, 5, 8, 10, 15, 20 };
    private static readonly string[] MaxNpcLabels = Array.ConvertAll(MaxNpcChoices, n => n.ToString());

    internal MainWindow(Configuration config, Bodies bodies, IPluginLog log)
    {
        this.config = config;
        this.bodies = bodies;
        this.log = log;
    }

    private static void HelpMarker(string desc)
    {
        ImGui.SameLine();
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            ImGui.TextDisabled(FontAwesomeIcon.InfoCircle.ToIconString());
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 20.0f);
            ImGui.TextUnformatted(desc);
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
    }

    public void Draw()
    {
        var showWindow = config.ShowMainWindow;
        ImGui.SetNextWindowSize(new Vector2(560, 600), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin("Ragdoll System", ref showWindow))
        {
            SetShown(showWindow);
            ImGui.End();
            return;
        }
        SetShown(showWindow);

        var contentHeight = ImGui.GetContentRegionAvail().Y;
        var totalWidth = ImGui.GetContentRegionAvail().X;
        var sidebarWidth = Math.Clamp(config.SidebarWidth, 80f, Math.Max(80f, totalWidth - 150f));

        ImGui.BeginChild("##sidebar", new Vector2(sidebarWidth, contentHeight), true);
        for (var i = 0; i < TabNames.Length; i++)
        {
            if (ImGui.Selectable(TabNames[i], selectedTab == i))
                selectedTab = i;
        }
        ImGui.EndChild();

        ImGui.SameLine();
        ImGui.Button("##splitter", new Vector2(4, contentHeight));
        if (ImGui.IsItemActive())
        {
            config.SidebarWidth = sidebarWidth + ImGui.GetIO().MouseDelta.X;
            config.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor((ImGuiMouseCursor)5); // ResizeEW

        ImGui.SameLine();

        ImGui.BeginChild("##content", new Vector2(0, contentHeight), true);
        switch (selectedTab)
        {
            case 0:
                DrawRagdollSection();
                DrawNpcCollisionSection();
                ImGui.Separator();
                if (ImGui.Button("Reset All to Defaults##ragdollpage"))
                    config.ResetRagdollPageDefaults();
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Restore every option of the plugin to its default.\n" +
                                     "Leaves Enable Ragdoll and Detach armor alone: resetting them would switch the feature off.");
                break;
            case 1:
                DrawArmorDetachmentEntrySection();
                DrawArmorDetachmentOthersSection();
                break;
        }
        ImGui.EndChild();

        ImGui.End();
    }

    private void SetShown(bool shown)
    {
        if (shown == config.ShowMainWindow) return;
        config.ShowMainWindow = shown;
        config.Save();
    }

    private void DrawRagdollSection()
    {
        if (ImGui.CollapsingHeader("Ragdoll Trigger", ImGuiTreeNodeFlags.DefaultOpen))
        {
            var enabled = config.EnableRagdoll;
            if (ImGui.Checkbox("Enable Ragdoll##ragdoll", ref enabled))
            {
                config.EnableRagdoll = enabled;
                config.Save();
            }
            HelpMarker("Replace the death animation with ragdoll physics when your character dies in game.");

            if (config.EnableRagdoll)
            {
                ImGui.Indent();

                var ragdollActive = bodies.PlayerRagdoll.IsActive;
                if (ImGui.Checkbox("Ragdoll Now", ref ragdollActive))
                {
                    var player = Core.Services.ObjectTable.LocalPlayer;
                    if (player != null)
                        bodies.TogglePlayerRagdollNow(player.Address, ragdollActive);
                }
                HelpMarker("Instantly toggle ragdoll on the player character (a test: you stay alive).");

                ImGui.Separator();

                var triggerMode = (int)AdvancedRagdoll.RagdollTrigger.ClampMode(config.RagdollTriggerMode);
                ImGui.SetNextItemWidth(360);
                if (ImGui.Combo("Ragdoll starts##ragdoll", ref triggerMode, AdvancedRagdoll.RagdollTrigger.Labels, AdvancedRagdoll.RagdollTrigger.Labels.Length))
                {
                    config.RagdollTriggerMode = triggerMode;
                    config.Save();
                }
                HelpMarker("When physics takes the body over from the death animation.\n" +
                           "After a fixed delay: the number of seconds below.\n" +
                           "One frame before the death animation ends: the animation plays out, and physics catches its last frame.\n" +
                           "At 90% of the death animation: a little earlier, while the body still has some motion.\n" +
                           "When the body falls fastest: as soon as the body's middle drops fast, or at the fastest point of a slower fall.\n" +
                           "When the body has landed: once it has come down and stopped falling.\n" +
                           "When the body has stopped moving: once the death animation has moved the body and it then lies still, for deaths that end in seconds of stillness.\n" +
                           "The last five also start when the death animation runs out, and never later than 30 seconds.");

                if (triggerMode == (int)AdvancedRagdoll.RagdollTriggerMode.FixedDelay)
                {
                    var delay = config.RagdollActivationDelay;
                    ImGui.SetNextItemWidth(360);
                    if (ImGui.SliderFloat("##ragdoll_activation_delay", ref delay, 0.0f, AdvancedRagdoll.RagdollTrigger.MaximumWait, "%.1f"))
                    {
                        config.RagdollActivationDelay = delay;
                        config.Save();
                    }
                    var step = 0f;
                    ImGui.SameLine();
                    if (ImGui.Button("-##ragdoll_delay_dec")) step = -0.1f;
                    ImGui.SameLine();
                    if (ImGui.Button("+##ragdoll_delay_inc")) step = 0.1f;
                    if (step != 0f)
                    {
                        config.RagdollActivationDelay = MathF.Round(
                            Math.Clamp(config.RagdollActivationDelay + step, 0.0f, AdvancedRagdoll.RagdollTrigger.MaximumWait), 1);
                        config.Save();
                    }
                    ImGui.SameLine();
                    ImGui.TextUnformatted("Activation Delay (s)");
                    HelpMarker("Seconds after death before ragdoll physics take over.");
                }

                var guidance = Math.Max(0, Array.IndexOf(RagdollDeathGuidances.DropdownOrder, config.RagdollDeathGuidance));
                ImGui.SetNextItemWidth(360);
                if (ImGui.Combo("Death guidance##ragdoll", ref guidance, RagdollDeathGuidances.DropdownLabels, RagdollDeathGuidances.DropdownLabels.Length))
                {
                    config.RagdollDeathGuidance = RagdollDeathGuidances.DropdownOrder[guidance];
                    config.Save();
                }
                HelpMarker("What the body does when physics takes it over. The same for you and enemies.\n" +
                           "A hold lasts until the body is touched: someone walking over the body ends it within 0.3 s.\n" +
                           "The two Hold choices do nothing on a body that still stands.\n" +
                           string.Join("\n", RagdollDeathGuidances.DropdownHelp));

                ImGui.Unindent();
            }
        }

        if (config.EnableRagdoll && ImGui.CollapsingHeader("Ground Detection"))
        {
            ImGui.Indent();

            var extendTerrain = config.ExtendTerrainDetection;
            if (ImGui.Checkbox("Extend Terrain Detection##ragdoll", ref extendTerrain))
            {
                config.ExtendTerrainDetection = extendTerrain;
                config.Save();
            }
            HelpMarker("Also build ground collision under the characters around the body, not just the death spot. " +
                       "Costs extra raycasts at activation — may cause a brief hitch. Default off.");
            if (config.ExtendTerrainDetection)
                ImGui.TextColored(new Vector4(1f, 0.75f, 0.2f, 1f), "Warning: may cause severe stuttering.");

            var exactGround = config.RagdollExactGroundCollision;
            if (ImGui.Checkbox("Exact ground collision##ragdoll", ref exactGround))
            {
                config.RagdollExactGroundCollision = exactGround;
                config.Save();
            }
            HelpMarker("Off: the ground is a grid of heights sampled every metre, which smooths over steps, edges and props.\n" +
                       "On: the ground under your own body is the game's own collision mesh, triangle for triangle.\n" +
                       "Enemies keep the sampled grid, so many of them dying at once costs nothing extra.\n" +
                       "Takes effect at the next ragdoll. Not used together with Rendered Mesh Body Collision. Default off.");

            var liquid = config.RagdollWaterBuoyancy ? Math.Clamp(config.RagdollWaterLiquid, 0, AdvancedRagdoll.WaterBuoyancy.LiquidLabels.Length - 1) + 1 : 0;
            ImGui.SetNextItemWidth(Math.Clamp(ImGui.GetContentRegionAvail().X * 0.6f, 220f, 380f));
            if (ImGui.BeginCombo("Float in water##ragdoll", liquid == 0 ? "Off" : AdvancedRagdoll.WaterBuoyancy.LiquidLabels[liquid - 1]))
            {
                if (ImGui.Selectable("Off", liquid == 0))
                {
                    config.RagdollWaterBuoyancy = false;
                    config.Save();
                }
                for (var i = 0; i < AdvancedRagdoll.WaterBuoyancy.LiquidLabels.Length; i++)
                {
                    if (!ImGui.Selectable(AdvancedRagdoll.WaterBuoyancy.LiquidLabels[i], liquid == i + 1)) continue;
                    config.RagdollWaterBuoyancy = true;
                    config.RagdollWaterLiquid = i;
                    config.Save();
                }
                ImGui.EndCombo();
            }
            HelpMarker("A body in water is lifted and slowed by it: it rises to the surface, floats chest up and\n" +
                       "rides the swell. Works where the game itself has a water surface (anywhere you can fish or swim).\n" +
                       "Water: floats as a real body does, with only a little showing above the surface.\n" +
                       "Dense liquid: the water is twice as heavy and carries about half of the body above the surface.");

            ImGui.Unindent();
        }

        if (config.EnableRagdoll && ImGui.CollapsingHeader("Weapon Drop"))
        {
            ImGui.Indent();
            var weaponCollision = config.WeaponDropMeshCollision ? 2 : config.WeaponBodyMeshContacts ? 1 : 0;
            ImGui.SetNextItemWidth(200f);
            if (ImGui.Combo("Weapon collision##weapondrop", ref weaponCollision, WeaponCollisionLabels, WeaponCollisionLabels.Length))
            {
                config.WeaponDropMeshCollision = weaponCollision == 2;
                config.WeaponBodyMeshContacts = weaponCollision >= 1;
                config.Save();
            }
            HelpMarker("On death the weapon detaches from the hand and falls with its own physics.\n" +
                       "Simple (default): the weapon is a box and lands on approximate body capsules.\n" +
                       "Body mesh: it lands on a coarse copy of the rendered body surface. The local player's surface is cached in advance; other characters are captured when their weapon drops (may hitch briefly).\n" +
                       "Full mesh: the weapon's own shape is also fitted from its mesh (up to 24 parts). May cause stuttering at death.\n" +
                       "Applies to new weapon drops.");
            if (weaponCollision >= 1)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton("Refresh Mesh##weapondropMeshRefresh")) config.RefreshRagdollMeshCache();
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Recapture cached body surfaces. Use after changing Glamourer, race, model, outfit or scale.");
            }
            if (weaponCollision == 2)
                ImGui.TextColored(new Vector4(1f, 0.75f, 0.2f, 1f), "Warning: may cause severe stuttering.");
            ImGui.Unindent();
        }

        if (ImGui.CollapsingHeader("Hair Physics"))
        {
            ImGui.Indent();

            var hairPhysics = config.RagdollHairPhysics;
            if (ImGui.Checkbox("Enable Hair Physics##ragdoll", ref hairPhysics))
            {
                config.RagdollHairPhysics = hairPhysics;
                config.Save();
            }
            HelpMarker("Simulate flexible hair guides with persistent hairstyle curvature, " +
                       "with head-driven inertia/whip and ground contact. Uses loaded mesh weights to fit long hair guides. " +
                       "Runs immediately while enabled, including normal animation.\n" +
                       "While Combat Simulator is loaded, it runs only during this plugin's ragdoll (Combat Simulator has its own).");

            if (config.RagdollHairPhysics)
            {
                ImGui.Indent();
                var hairBodyMesh = config.RagdollHairBodyMesh;
                if (ImGui.Checkbox("Collide with body mesh##hairrig", ref hairBodyMesh))
                {
                    config.RagdollHairBodyMesh = hairBodyMesh;
                    config.Save();
                }
                HelpMarker("Hair rests on a smoothed copy of the rendered body (shoulders, back, chest) instead of approximate body capsules. Off by default (capsules).");
                ImGui.Unindent();
            }

            ImGui.Unindent();
        }

        if (config.EnableRagdoll && ImGui.CollapsingHeader("Soft Tissue"))
        {
            ImGui.Indent();

            var softTissue = config.RagdollSoftTissueModBones ? 1 + Math.Clamp(config.RagdollSoftTissueScope, 0, 2) : 0;
            ImGui.SetNextItemWidth(220);
            if (ImGui.Combo("Soft tissue##softtissue", ref softTissue, SoftTissueLabels, SoftTissueLabels.Length))
            {
                config.RagdollSoftTissueModBones = softTissue > 0;
                if (softTissue > 0) config.RagdollSoftTissueScope = softTissue - 1;
                config.Save();
            }
            HelpMarker("Extra bones simulated as jiggle bodies during ragdoll.\n" +
                       "Mod bones (default): extra bones from body-mod skeletons (Rue/YAS/IVCS lineage), excluding fingers and toes. Does nothing on vanilla skeletons.\n" +
                       "All bones: every skeleton bone that is not already a ragdoll body, vanilla bones included (experimental).\n" +
                       "All bones except digits: the same, minus fingers and toes.\n" +
                       "Discovered bones are listed in the plugin log on ragdoll activation. Takes effect on next ragdoll activation.");

            var softCollision = config.RagdollSoftTissueCollision;
            if (ImGui.Checkbox("Soft tissue collision (experimental)##softtissue", ref softCollision))
            {
                config.RagdollSoftTissueCollision = softCollision;
                config.Save();
            }
            HelpMarker("Soft bones also collide with the GROUND, so flesh pressed against the floor " +
                       "reacts instead of sinking in. Body contact stays off regardless. Costs extra contact pairs. " +
                       "Takes effect on next ragdoll activation.");

            var squash = config.RagdollSquashStretch ? SquashLevelIndex(config.RagdollSquashIntensity) : 0;
            ImGui.SetNextItemWidth(220);
            if (ImGui.Combo("Squash & stretch (experimental)##softtissue", ref squash, SquashLabels, SquashLabels.Length))
            {
                config.RagdollSquashStretch = squash > 0;
                if (squash > 0) config.RagdollSquashIntensity = SquashIntensities[squash];
                config.Save();
            }
            HelpMarker("Soft bones visibly compress on hard impacts and flatten against the ground once " +
                       "the corpse settles, with a springy rebound. Writes per-bone scale into the skeleton pose.");

            ImGui.Unindent();
        }

        if (config.EnableRagdoll && ImGui.CollapsingHeader("NPC Ragdoll"))
        {
            ImGui.Indent();

            var npcRagdoll = config.EnableNpcDeathRagdoll;
            if (ImGui.Checkbox("Ragdoll enemies on death##npcragdoll", ref npcRagdoll))
            {
                config.EnableNpcDeathRagdoll = npcRagdoll;
                config.Save();
            }
            HelpMarker("Apply ragdoll physics to nearby enemies (battle NPCs) when they die in game. Off by default.");

            if (config.EnableNpcDeathRagdoll)
            {
                if (AdvancedRagdoll.RagdollTrigger.ClampMode(config.RagdollTriggerMode) == AdvancedRagdoll.RagdollTriggerMode.FixedDelay)
                {
                    var npcDelay = config.NpcRagdollActivationDelay;
                    ImGui.SetNextItemWidth(220);
                    if (ImGui.SliderFloat("Enemy activation delay (s)##npcragdoll", ref npcDelay, 0.0f, 5.0f, "%.1f"))
                    {
                        config.NpcRagdollActivationDelay = npcDelay;
                        config.Save();
                    }
                    HelpMarker("Seconds after an enemy dies before its ragdoll starts (Ragdoll starts: After a fixed delay).\n" +
                               "Enemies fade out a few seconds after they die, so this is shorter than yours.");
                }

                var maxIndex = Math.Max(0, Array.IndexOf(MaxNpcChoices, config.MaxNpcRagdolls));
                if (MaxNpcChoices[maxIndex] != config.MaxNpcRagdolls)
                    maxIndex = NearestIndex(MaxNpcChoices, config.MaxNpcRagdolls);
                ImGui.SetNextItemWidth(120);
                if (ImGui.Combo("Enemy bodies at once##npcragdoll", ref maxIndex, MaxNpcLabels, MaxNpcLabels.Length))
                {
                    config.MaxNpcRagdolls = MaxNpcChoices[maxIndex];
                    config.Save();
                }
                HelpMarker("How many enemy bodies ragdoll at the same time. When one more dies, the oldest body goes.");

                var fineDetail = config.NpcRagdollFineDetail;
                if (ImGui.Checkbox("Fine physics for everyone##npcragdollfine", ref fineDetail))
                {
                    config.NpcRagdollFineDetail = fineDetail;
                    config.Save();
                }
                HelpMarker("Off (default): enemies' bodies use lighter physics than yours, and their dropped weapons " +
                           "land on simple body shapes instead of the body mesh. Many bodies on the ground stay smooth.\n" +
                           "On: everyone's body and weapon get the same detail as yours. Costlier with many bodies.\n" +
                           "Applies to bodies that fall after the change.");
            }

            ImGui.Unindent();
        }

        if (config.EnableRagdoll && ImGui.CollapsingHeader("Mesh Collision [Experimental]##ragdollMeshCollisionSection"))
        {
            ImGui.Indent();
            var meshVolumes = config.RagdollMeshVolumes;
            if (ImGui.Checkbox("Rendered Mesh Body Collision##ragdollMeshVolumes", ref meshVolumes))
            {
                config.RagdollMeshVolumes = meshVolumes;
                config.RefreshRagdollMeshCache();
                config.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Captures visible body/equipment surfaces once into a session cache. Body parts keep fixed collision shapes during ragdoll; no live skin or mesh refit. Unsupported regions use fallback volumes. Off by default.\nRefresh after Glamourer, race, model, outfit or scale changes. Fixed joint surfaces may differ from animated skin.\n\n" +
                                 bodies.PlayerRagdoll.MeshGeometryStatus);
            if (meshVolumes)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton("Refresh Mesh##ragdollMeshRefresh")) config.RefreshRagdollMeshCache();
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Replace the cached mesh with the current model and pose. Use after changing Glamourer, race, model, outfit or scale. An active ragdoll will restart with the new cache.");

                var performance = config.RagdollMeshCollisionLod ? 2 : config.RagdollMeshContactQuality >= 100 ? 0 : 1;
                ImGui.SetNextItemWidth(200f);
                if (ImGui.Combo("Mesh collision performance##ragdollMeshPerformance", ref performance,
                        MeshCollisionPerformanceLabels, MeshCollisionPerformanceLabels.Length))
                {
                    config.RagdollMeshCollisionLod = performance == 2;
                    if (performance == 2) config.RagdollMeshLodToleranceMm = 5.5f;
                    config.RagdollMeshContactQuality = performance == 0 ? 100 : 50;
                    config.Save();
                }
                HelpMarker("Quality: full collision surfaces and the most thorough body-to-body contact search.\n" +
                           "Balanced: full surfaces, contact search reduced by half.\n" +
                           "Performance (default): also simplifies the collision surfaces (5.5 mm target error), built in the background. " +
                           "Can visibly change ground contact and body contours.\n" +
                           "Surface simplification takes effect on the next ragdoll activation; contact search applies immediately.");
            }
            ImGui.Unindent();
        }
    }

    private void DrawNpcCollisionSection()
    {
        if (!ImGui.CollapsingHeader("NPC Collision"))
            return;

        var npcCollision = config.RagdollNpcCollision;
        if (ImGui.Checkbox("Enable NPC Collision##npccol", ref npcCollision))
        {
            config.RagdollNpcCollision = npcCollision;
            config.Save();
        }
        HelpMarker($"Your body collides with the characters around it (enemies, NPCs and other players): the nearest " +
                   $"{NearbyColliders.MaxCount} within {NearbyColliders.Radius:0} m when your ragdoll starts, a collision volume per bone.");

        using (ImRaii.Disabled(!config.RagdollNpcCollision))
        {
            var exactCharacters = config.RagdollNpcCollisionMode == RagdollNpcCollisionMode.Mesh;
            if (ImGui.Checkbox("Exact character collision##npccolmode", ref exactCharacters))
            {
                config.RagdollNpcCollisionMode = exactCharacters ? RagdollNpcCollisionMode.Mesh : RagdollNpcCollisionMode.BoneCapsule;
                config.Save();
            }
        }
        HelpMarker("Off: other characters are a capsule per bone.\n" +
                   "On: your own body collides with the exact models of the characters around it, triangle for triangle, " +
                   "following their bones.\n" +
                   "Enemies' bodies keep the capsules. Needs Enable NPC Collision. Takes effect at the next ragdoll. Default off.");
    }

    private static int SquashLevelIndex(float intensity)
    {
        var best = 1;
        for (var i = 2; i < SquashIntensities.Length; i++)
            if (MathF.Abs(SquashIntensities[i] - intensity) < MathF.Abs(SquashIntensities[best] - intensity))
                best = i;
        return best;
    }

    private static int NearestIndex(int[] choices, int value)
    {
        var best = 0;
        for (var i = 1; i < choices.Length; i++)
            if (Math.Abs(choices[i] - value) < Math.Abs(choices[best] - value))
                best = i;
        return best;
    }
}
