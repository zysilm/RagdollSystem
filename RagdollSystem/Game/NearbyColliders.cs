// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Plugin.Services;

namespace RagdollSystem.Game;

/// <summary>
/// The characters a ragdoll collides with (the collider candidates of the shared host, Combat Simulator's combat
/// targets): the nearest living characters around the body — enemies, other NPCs that fight, and other players — at
/// most <see cref="MaxCount"/> within <see cref="Radius"/> metres. The library reads them once, when the body's physics
/// starts. The body itself is skipped by the library.
/// </summary>
internal sealed class NearbyColliders
{
    public const float Radius = 20f;
    public const int MaxCount = 12;

    private readonly IObjectTable objectTable;
    private readonly Func<nint, bool> isHelperClone;
    private readonly List<(float DistanceSq, AdvancedRagdoll.Hosting.ColliderCandidate Candidate)> found = new();

    /// <param name="isHelperClone">True for the plugin's own clones (dropped armour pieces): never colliders.</param>
    public NearbyColliders(IObjectTable objectTable, Func<nint, bool> isHelperClone)
    {
        this.objectTable = objectTable;
        this.isHelperClone = isHelperClone;
    }

    /// <summary>The number handed out by the last call, for the log.</summary>
    public int LastCount { get; private set; }

    /// <summary>Adds the candidates around the local player (whose body it is, or who stands where NPCs die).</summary>
    public void AddAroundPlayer(List<AdvancedRagdoll.Hosting.ColliderCandidate> destination)
    {
        var player = objectTable.LocalPlayer;
        if (player == null) { LastCount = 0; return; }
        AddAround(player.Position, player.Address, destination);
    }

    private void AddAround(Vector3 centre, nint skip, List<AdvancedRagdoll.Hosting.ColliderCandidate> destination)
    {
        found.Clear();
        var radiusSq = Radius * Radius;
        foreach (var obj in objectTable)
        {
            if (obj == null || obj.Address == nint.Zero || obj.Address == skip) continue;
            if (obj.ObjectKind is not (ObjectKind.BattleNpc or ObjectKind.Pc)) continue;
            if (isHelperClone(obj.Address)) continue;
            var d = Vector3.DistanceSquared(obj.Position, centre);
            if (d > radiusSq) continue;
            found.Add((d, new AdvancedRagdoll.Hosting.ColliderCandidate(obj.Address, true, obj.Name.TextValue)));
        }
        found.Sort((a, b) => a.DistanceSq.CompareTo(b.DistanceSq));
        var count = Math.Min(MaxCount, found.Count);
        for (var i = 0; i < count; i++)
            destination.Add(found[i].Candidate);
        LastCount = count;
    }
}
