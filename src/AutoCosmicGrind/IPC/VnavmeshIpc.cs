using Dalamud.Plugin.Ipc;
using System;
using System.Numerics;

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
        isReadySubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
        moveSubscriber = pi.GetIpcSubscriber<Vector3, bool, bool>("vnavmesh.Nav.PathfindAndMoveTo");
        isRunningSubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.IsRunning");
        pathfindInProgressSubscriber = pi.GetIpcSubscriber<bool>("vnavmesh.Nav.PathfindInProgress");
        stopSubscriber = pi.GetIpcSubscriber<object?>("vnavmesh.Nav.Stop");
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
        try
        {
            return moveSubscriber.InvokeFunc(destination, fly);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to invoke vnavmesh PathfindAndMoveTo.");
            return false;
        }
    }

    public void Stop()
    {
        try
        {
            stopSubscriber.InvokeAction();
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to invoke vnavmesh Stop.");
        }
    }
}
