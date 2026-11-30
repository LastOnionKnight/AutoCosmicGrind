using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace AutoCosmicGrind.Core;

public class GatheringNodeTracker
{
    private readonly Dictionary<ulong, DateTime> blacklistedNodes = new();

    public void BlacklistNode(ulong entityId, double seconds = 25.0)
    {
        blacklistedNodes[entityId] = DateTime.UtcNow.AddSeconds(seconds);
    }

    public void ClearBlacklist()
    {
        blacklistedNodes.Clear();
    }

    private void PruneBlacklist()
    {
        var now = DateTime.UtcNow;
        var expired = blacklistedNodes.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList();
        foreach (var id in expired)
        {
            blacklistedNodes.Remove(id);
        }
    }

    public IGameObject? GetNextNode(Vector3 playerPos, float searchRadius, string filter)
    {
        PruneBlacklist();

        IGameObject? bestNode = null;
        float bestDistSq = searchRadius * searchRadius;

        foreach (var obj in Plugin.Objects)
        {
            if (obj == null) continue;
            if (obj.ObjectKind != ObjectKind.GatheringPoint) continue;
            if (!obj.IsTargetable) continue;
            if (blacklistedNodes.ContainsKey(obj.EntityId)) continue;

            if (!string.IsNullOrWhiteSpace(filter))
            {
                var name = obj.Name.TextValue;
                if (!name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    continue;
            }

            var distSq = Vector3.DistanceSquared(playerPos, obj.Position);
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestNode = obj;
            }
        }

        return bestNode;
    }

    public float GetNearestNodeDistance(Vector3 playerPos, float searchRadius, string filter)
    {
        var node = GetNextNode(playerPos, searchRadius, filter);
        return node != null ? Vector3.Distance(playerPos, node.Position) : -1.0f;
    }
}
