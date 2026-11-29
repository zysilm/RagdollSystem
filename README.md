# Ragdoll System

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin for FFXIV that applies ragdoll physics to your character, and optionally to nearby enemies (monsters included), when they die in-game. Bodies collapse under gravity, joints respect their limits, and the body settles on the ground, in water, and against the characters around it.

This is the ragdoll of [FFXIV-CombatSimulator](https://github.com/zysilm/FFXIV-CombatSimulator) on its own, for players who do not want the combat simulation. Both plugins use the same physics library, [AdvancedRagdoll](https://github.com/zysilm/AdvancedRagdoll).

## Installation

Open Dalamud Settings in-game (`/xlsettings`) and follow these steps:

1. Click the **Experimental** tab.
2. Paste the following URL into the empty box at the bottom of **Custom Plugin Repositories**:
   ```
   https://raw.githubusercontent.com/zysilm/FFXIV-CombatSimulator/main/pluginmaster.json
   ```
3. Click the **+** button, then click **Save**.
4. Open the Plugin Installer (`/xlplugins`) and search for **Ragdoll System**.

> The plugin manifest ships in the FFXIV-CombatSimulator repository's `pluginmaster.json`, which lists both plugins side by side. Installing **Ragdoll System** from that repo does not install Combat Simulator.

## Features

- **Ragdoll on real deaths**: when your HP drops to 0, physics takes the body over from the death animation; when you are revived the ragdoll ends. **Ragdoll starts** chooses the moment: after a fixed delay, near the end of the death animation, when the body falls fastest, when it has landed, or when it has stopped moving.
- **Death guidance**: what the body does when physics takes over (Limp, Knee buckle, Hold the legs, Hold the pose, Slow slump, or Auto).
- **Ground and water**: sampled or exact ground collision, and bodies that float in water.
- **Nearby characters**: your body collides with the nearest characters around it (enemies, NPCs, other players), as a capsule per bone or with their exact models.
- **Dropped weapons**: the weapon leaves the hand at death and falls with its own physics.
- **Hair and soft tissue**: flexible hair guides (also while alive), and jiggle bones of body-mod skeletons, with optional squash and stretch.
- **Enemy ragdolls (opt-in)**: nearby enemies ragdoll when they die, with their own delay and a cap on how many at once.
- **Armor detachment (optional)**: selected gear comes off at the knockout or when the ragdoll starts, falling as physical pieces or hanging half off the body (uses Glamourer when installed). Can also apply to humanoid enemies.

All effects are client-side only: nothing is sent to the server.

## Usage

Open the window with `/ragdoll` (or the settings button in the plugin installer).

| Page | Sections |
|---|---|
| **Ragdoll** | Ragdoll Trigger (Enable Ragdoll, Ragdoll Now, Ragdoll starts, Activation Delay, Death guidance), Ground Detection, Weapon Drop, Hair Physics, Soft Tissue, NPC Ragdoll, Mesh Collision [Experimental], NPC Collision, and Reset All to Defaults. |
| **Armor Detachment** | Armor Detachment (trigger, pieces, how they come off, Detach Now), Armor Detachment: Enemies. |

### Commands

| Command | Description |
|---------|-------------|
| `/ragdoll` | Toggle the settings window. |

### Upgrading from 2.x

3.0 replaces the plugin's own physics with the AdvancedRagdoll library. Your settings are kept where they still mean something; the fine-tuning options of 2.x (gravity, damping, solver, per-bone tables, bone profiles, guided-collapse tuning, hair strand parameters, collision shapes) are gone, the library's tuned values apply. A 2.x configuration keeps its fixed activation delay ("Ragdoll starts" is set to *After a fixed delay*), and "Knee buckle on death" becomes the *Knee buckle* death guidance.

### With Combat Simulator

Both plugins can be installed together. Combat Simulator ragdolls simulated deaths, Ragdoll System real ones. While Combat Simulator is loaded, Ragdoll System's hair physics runs only during its own ragdoll (Combat Simulator has its own live hair).

## Building from source

```bash
git clone https://github.com/zysilm/RagdollSystem.git
dotnet build RagdollSystem/RagdollSystem.csproj -c Release
```

Requirements: .NET 10.0 SDK and a local Dalamud install (the CI workflow downloads the latest Dalamud distribution to `$DALAMUD_HOME`). NuGet restores `Dalamud.NET.Sdk 15.0.0`, `AdvancedRagdoll` and `BepuPhysics` (exact versions in `RagdollSystem/packages.lock.json`).

The build output lives at `RagdollSystem/bin/Release/`. The `release.yaml` workflow builds and publishes a release on every push to `main`.

## Code shared with Combat Simulator

The ragdoll's game side (the host files of the library: skeleton and mesh access, ground and water queries, dropped weapons, armor detachment and its clones, Glamourer IPC) is not written here: it is copied from FFXIV-CombatSimulator with `tools/Sync-FromCombatSim.ps1`, which reads the files listed in `tools/sync-files.txt` from a given Combat Simulator commit, renames the namespace, and records the commit in `SYNCED_FROM`. Each such file starts with a "Synced from FFXIV-CombatSimulator" line; change it there and sync, never here.

```powershell
powershell -ExecutionPolicy Bypass -File tools/Sync-FromCombatSim.ps1 -Commit <combat simulator commit>
```

The plugin's own files are `Plugin.cs`, `Configuration.cs`, `Game/` (death detection, the bodies, the nearby colliders) and `Gui/`.

## Credits

- Physics: [AdvancedRagdoll](https://github.com/zysilm/AdvancedRagdoll), built on [BEPUphysics2](https://github.com/bepu/bepuphysics2) by Ross Nordby
- Built on [Dalamud](https://github.com/goatcorp/Dalamud) by goatcorp

## License

Licensed under the [Mozilla Public License 2.0](LICENSE).
