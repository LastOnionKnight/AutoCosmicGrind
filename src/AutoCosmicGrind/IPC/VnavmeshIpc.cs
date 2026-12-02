using Dalamud.Plugin.Ipc;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using AutoCosmicGrind.Core;

namespace AutoCosmicGrind.IPC;

public sealed class VnavmeshIpc
{
    private readonly ICallGateSubscriber<bool> isReadySubscriber;
    private readonly ICallGateSubscriber<Vector3, bool, bool> moveSubscriber;
    private readonly ICallGateSubscriber<Vector3, bool, float, bool> moveCloseToSubscriber;
    private readonly ICallGateSubscriber<bool> isRunningSubscriber;
    private readonly ICallGateSubscriber<bool> pathfindInProgressSubscriber;
    private readonly ICallGateSubscriber<bool> navPathfindInProgressSubscriber;
    private readonly ICallGateSubscriber<object?> stopSubscriber;
    private readonly ICallGateSubscriber<int> numWaypointsSubscriber;
    private readonly ICallGateSubscriber<List<Vector3>> listWaypointsSubscriber;
    private readonly ICallGateSubscriber<float> getToleranceSubscriber;
    private readonly ICallGateSubscriber<Vector3, bool, float, Vector3?> pointOnFloorSubscriber;

    public VnavmeshIpc()
    {
        var pi = Plugin.PluginInterface;
        // Verified exact IPC signatures registered by vnavmesh.dll
        isReadySubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
        moveSubscriber = pi.GetIpcSubscriber<Vector3, bool, bool>("vnavmesh.SimpleMove.PathfindAndMoveTo");
        moveCloseToSubscriber = pi.GetIpcSubscriber<Vector3, bool, float, bool>("vnavmesh.SimpleMove.PathfindAndMoveCloseTo");
        isRunningSubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
        pathfindInProgressSubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
        navPathfindInProgressSubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.PathfindInProgress");
        stopSubscriber = pi.GetIpcSubscriber<object?>("vnavmesh.Path.Stop");
        numWaypointsSubscriber = pi.GetIpcSubscriber<int>("vnavmesh.Path.NumWaypoints");
        listWaypointsSubscriber = pi.GetIpcSubscriber<List<Vector3>>("vnavmesh.Path.ListWaypoints");
        getToleranceSubscriber = pi.GetIpcSubscriber<float>("vnavmesh.Path.GetTolerance");
        pointOnFloorSubscriber = pi.GetIpcSubscriber<Vector3, bool, float, Vector3?>("vnavmesh.Query.Mesh.PointOnFloor");
    }

    public bool IsAvailable
    {
        get
        {
            try { return isReadySubscriber.InvokeFunc(); }
            catch { return false; }
        }
    }

    public bool IsPathfinding
    {
        get
        {
            try
            {
                if (pathfindInProgressSubscriber.InvokeFunc()) return true;
                return navPathfindInProgressSubscriber.InvokeFunc();
            }
            catch { return false; }
        }
    }

    public bool IsMoving
    {
        get
        {
            try { return isRunningSubscriber.InvokeFunc(); }
            catch { return false; }
        }
    }

    public int NumWaypoints()
    {
        try { return numWaypointsSubscriber.InvokeFunc(); }
        catch { return -1; }
    }

    public Vector3? CurrentWaypoint()
    {
        try
        {
            var list = listWaypointsSubscriber.InvokeFunc();
            return (list != null && list.Count > 0) ? list[0] : null;
        }
        catch { return null; }
    }

    public float GetTolerance()
    {
        try { return getToleranceSubscriber.InvokeFunc(); }
        catch { return 0f; }
    }

    public Vector3? PointOnFloor(Vector3 point, bool allowUnlandable = false, float halfExtentXZ = 5f)
    {
        try { return pointOnFloorSubscriber.InvokeFunc(point, allowUnlandable, halfExtentXZ); }
        catch { return null; }
    }

    public bool MoveCloseTo(Vector3 destination, bool fly = false, float tolerance = 3.0f)
    {
        Plugin.Log.Info($"[Auto Cosmic Grind] Initiating pathfind to ({destination.X:F1}, {destination.Y:F1}, {destination.Z:F1}), fly={fly}, tolerance={tolerance:F1}m...");
        LogManager.State($"[Navigating] Moving to ({destination.X:F1}, {destination.Y:F1}, {destination.Z:F1}) (fly={fly})");

        // 1. Primary: Direct vnavmesh SimpleMove.PathfindAndMoveCloseTo IPC
        bool ipcOk = false;
        try
        {
            ipcOk = moveCloseToSubscriber.InvokeFunc(destination, fly, tolerance);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "vnavmesh SimpleMove.PathfindAndMoveCloseTo call threw exception. Falling back to PathfindAndMoveTo.");
            try
            {
                ipcOk = moveSubscriber.InvokeFunc(destination, fly);
            }
            catch { }
        }

        // 2. Fallback: Chat command ONLY if IPC failed
        if (!ipcOk)
        {
            try
            {
                string x = destination.X.ToString("F2", CultureInfo.InvariantCulture);
                string y = destination.Y.ToString("F2", CultureInfo.InvariantCulture);
                string z = destination.Z.ToString("F2", CultureInfo.InvariantCulture);
                string cmd = fly ? $"/vnav flyto {x} {y} {z}" : $"/vnav moveto {x} {y} {z}";
                Plugin.CommandManager.ProcessCommand(cmd);
                Plugin.Log.Info($"[Auto Cosmic Grind] Executed vnav fallback command: {cmd}");
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "Failed to execute fallback vnav command.");
            }
        }

        return ipcOk;
    }

    public bool MoveTo(Vector3 destination, bool fly = false)
    {
        return MoveCloseTo(destination, fly, 3.0f);
    }

    public void Stop()
    {
        if (!IsMoving && !IsPathfinding)
            return;

        try
        {
            stopSubscriber.InvokeAction();
            return;
        }
        catch { }

        try
        {
            Plugin.CommandManager.ProcessCommand("/vnav stop");
        }
        catch { }
    }
}
