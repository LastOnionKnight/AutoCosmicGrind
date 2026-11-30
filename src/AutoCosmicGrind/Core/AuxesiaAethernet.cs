using System;
using System.Collections.Generic;
using System.Numerics;

namespace AutoCosmicGrind.Core;

public readonly record struct SectorHub(
    uint Id,
    string Name,
    Vector3 Position,
    uint EventObjectId
);

public static class AuxesiaAethernet
{
    // Planet Auxesia (Territory 1319) Sector Hubs & Transpoints
    public static readonly SectorHub BaseCamp = new(1, "Moongate Hub", new Vector3(291.0f, 206.2f, 402.6f), 2015052);
    public static readonly SectorHub Timberlodge = new(16, "The Timberlodge", new Vector3(258.7f, 57.1f, 354.7f), 2015422);
    public static readonly SectorHub FullBloomGardens = new(17, "Full Bloom Gardens", new Vector3(-226.8f, 57.1f, -560.5f), 2015423);
    public static readonly SectorHub PileusPergola = new(18, "Pileus Pergola", new Vector3(-243.8f, 57.1f, 319.7f), 2015424);
    public static readonly SectorHub SylvanStacks = new(19, "Sylvan Stacks", new Vector3(-600.4f, 57.1f, -375.6f), 2015425);
    public static readonly SectorHub StratostoneStand = new(20, "Stratostone Stand", new Vector3(-675.3f, 57.1f, 620.4f), 2015426);

    public static readonly IReadOnlyList<SectorHub> AllHubs = new[]
    {
        BaseCamp,
        Timberlodge,
        FullBloomGardens,
        PileusPergola,
        SylvanStacks,
        StratostoneStand
    };

    public static SectorHub FindClosestHub(Vector3 position)
    {
        SectorHub closest = BaseCamp;
        float minDistSq = float.MaxValue;

        foreach (var hub in AllHubs)
        {
            float dSq = Vector3.DistanceSquared(position, hub.Position);
            if (dSq < minDistSq)
            {
                minDistSq = dSq;
                closest = hub;
            }
        }

        return closest;
    }

    /// <summary>
    /// Returns true if destination is at or near Base Camp (within 90m) and player is further than 100m away,
    /// indicating Stellar Return (Duty Action 1) should be executed to save minutes of mountain running.
    /// </summary>
    public static bool ShouldUseReturnToBase(Vector3 playerPos, Vector3 destination)
    {
        float distToDest = Vector3.Distance(playerPos, destination);
        float destToBase = Vector3.Distance(destination, BaseCamp.Position);

        // If destination is near base and player is more than 80m away: return is faster!
        return destToBase <= 90.0f && distToDest > 80.0f;
    }

    /// <summary>
    /// Evaluates if traveling via a sector hub is significantly faster than cross-country running across Planet Auxesia.
    /// </summary>
    public static bool IsHubShortcutFaster(Vector3 from, Vector3 to, out SectorHub bestHub)
    {
        bestHub = default;
        float directDist = Vector3.Distance(from, to);
        if (directDist < 300.0f)
            return false; // Direct travel is already close enough

        var targetHub = FindClosestHub(to);
        float distFromHubToTarget = Vector3.Distance(targetHub.Position, to);

        // If hub drops player within 150m of target and direct travel was > 300m:
        if (distFromHubToTarget + 80.0f < directDist)
        {
            bestHub = targetHub;
            return true;
        }

        return false;
    }
}
