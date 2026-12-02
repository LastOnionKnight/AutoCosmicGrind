using System;
using System.Numerics;
using AutoCosmicGrind.IPC;

namespace AutoCosmicGrind.Core;

public enum StallKind
{
    None,
    NavWedge,
    Idle
}

public sealed class MoveStallTracker
{
    private Vector3? anchor;
    private Vector3? target;
    private float bestTargetDistance = float.MaxValue;
    private int lastWaypointCount;
    private bool followedOnce;
    private bool pathInterrupted;
    private long navWedgeSinceMs = Environment.TickCount64;
    private long idleSinceMs = Environment.TickCount64;

    public void Reset()
    {
        anchor = null;
        target = null;
        bestTargetDistance = float.MaxValue;
        lastWaypointCount = 0;
        followedOnce = false;
        pathInterrupted = false;
        navWedgeSinceMs = Environment.TickCount64;
        idleSinceMs = Environment.TickCount64;
    }

    public StallKind Check(Vector3 playerPos, VnavmeshIpc vnavmesh)
    {
        long tickCount = Environment.TickCount64;
        bool isMoving = vnavmesh.IsMoving;
        bool isBusy = isMoving || vnavmesh.IsPathfinding;

        if (isBusy)
        {
            idleSinceMs = tickCount;
        }
        else if (tickCount - idleSinceMs >= 5000)
        {
            idleSinceMs = tickCount;
            return StallKind.Idle;
        }

        if (!isMoving)
        {
            if (followedOnce)
            {
                pathInterrupted = true;
            }
            if (!followedOnce || !isBusy)
            {
                navWedgeSinceMs = tickCount;
            }
            return StallKind.None;
        }

        followedOnce = true;
        int numWaypoints = vnavmesh.NumWaypoints();

        if (numWaypoints == -1 ? DisplacedFromAnchor(playerPos) : ClosedOnWaypoint(vnavmesh, numWaypoints, playerPos))
        {
            navWedgeSinceMs = tickCount;
            return StallKind.None;
        }

        // If stalled in same spot for 2.5 seconds while supposedly moving: NavWedge!
        if (tickCount - navWedgeSinceMs >= 2500)
        {
            navWedgeSinceMs = tickCount;
            return StallKind.NavWedge;
        }

        return StallKind.None;
    }

    private bool DisplacedFromAnchor(Vector3 position)
    {
        if (anchor.HasValue && Vector3.Distance(anchor.Value, position) <= 1.2f)
        {
            return false;
        }
        anchor = position;
        return true;
    }

    private bool ClosedOnWaypoint(VnavmeshIpc vnavmesh, int waypointCount, Vector3 position)
    {
        bool progressMade = target.HasValue && !pathInterrupted && waypointCount < lastWaypointCount;
        bool resetTarget = !target.HasValue || pathInterrupted || waypointCount > lastWaypointCount;

        if (progressMade || resetTarget)
        {
            pathInterrupted = false;
            lastWaypointCount = waypointCount;
            target = vnavmesh.CurrentWaypoint();

            bestTargetDistance = target.HasValue ? Vector3.Distance(position, target.Value) : float.MaxValue;

            if (!target.HasValue)
            {
                return DisplacedFromAnchor(position);
            }
            return progressMade;
        }

        if (!target.HasValue)
        {
            return DisplacedFromAnchor(position);
        }

        float dist = Vector3.Distance(position, target.Value);
        if (dist >= bestTargetDistance - 0.8f)
        {
            return false;
        }

        bestTargetDistance = dist;
        return true;
    }
}
