using Dalamud.Plugin.Ipc;
using System;
using System.Globalization;
using System.Numerics;
using AutoCosmicGrind.Core;

namespace AutoCosmicGrind.IPC;

public sealed class VnavmeshIpc
{
    private readonly ICallGateSubscriber<bool> isReadySubscriber;
    private readonly ICallGateSubscriber<Vector3, bool, bool> moveSubscriber;
    private readonly ICallGateSubscriber<bool> isRunningSubscriber;
    private readonly ICallGateSubscriber<bool> pathfindInProgressSubscriber;
    private readonly ICallGateSubscriber<object?> stopSubscriber;

    public VnavmeshIpc()
    {
        var pi = Plugin.PluginInterface;
        // Verified exact IPC signatures registered by vnavmesh.dll
        isReadySubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
        moveSubscriber = pi.GetIpcSubscriber<Vector3, bool, bool>("vnavmesh.SimpleMove.PathfindAndMoveTo");
        isRunningSubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
        pathfindInProgressSubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
        stopSubscriber = pi.GetIpcSubscriber<object?>("vnavmesh.Path.Stop");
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
            try { return pathfindInProgressSubscriber.InvokeFunc(); }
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

    public bool MoveTo(Vector3 destination, bool fly = true)
    {
        Plugin.Log.Info($"[Auto Cosmic Grind] Initiating pathfinding to ({destination.X:F1}, {destination.Y:F1}, {destination.Z:F1}), fly={fly}...");
        LogManager.State($"[Navigating] Moving to ({destination.X:F1}, {destination.Y:F1}, {destination.Z:F1}) (fly={fly})");

        string x = destination.X.ToString("F2", CultureInfo.InvariantCulture);
        string y = destination.Y.ToString("F2", CultureInfo.InvariantCulture);
        string z = destination.Z.ToString("F2", CultureInfo.InvariantCulture);
        string cmd = fly ? $"/vnav flyto {x} {y} {z}" : $"/vnav moveto {x} {y} {z}";

        // 1. Primary: Direct vnavmesh SimpleMove IPC
        bool ipcOk = false;
        try
        {
            ipcOk = moveSubscriber.InvokeFunc(destination, fly);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "vnavmesh SimpleMove IPC call threw exception.");
        }

        // 2. Also send chat command if IPC failed or if flying (to guarantee takeoff trigger)
        if (!ipcOk || fly)
        {
            try
            {
                Plugin.CommandManager.ProcessCommand(cmd);
                Plugin.Log.Info($"[Auto Cosmic Grind] Executed vnav movement command: {cmd}");
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.Error(ex, "Failed to execute fallback vnav command.");
            }
        }

        return ipcOk;
    }

    public void Stop()
    {
        try
        {
            stopSubscriber.InvokeAction();
        }
        catch { }

        try
        {
            Plugin.CommandManager.ProcessCommand("/vnav stop");
        }
        catch { }
    }
}
