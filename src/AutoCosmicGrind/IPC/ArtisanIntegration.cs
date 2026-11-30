using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace AutoCosmicGrind.IPC;

/// <summary>
/// IPC integration with the Artisan crafting automation plugin.
/// </summary>
public class ArtisanIntegration
{
    private readonly ICallGateSubscriber<ushort, int, object>? craftX;
    private readonly ICallGateSubscriber<bool>? isBusy;
    private readonly ICallGateSubscriber<bool, object>? setEnduranceStatus;
    private readonly ICallGateSubscriber<bool>? getEnduranceStatus;
    private readonly ICallGateSubscriber<bool, object>? setStopRequest;

    public bool IsAvailable { get; private set; }

    public ArtisanIntegration(IDalamudPluginInterface pi)
    {
        try
        {
            craftX = pi.GetIpcSubscriber<ushort, int, object>("Artisan.CraftX");
            isBusy = pi.GetIpcSubscriber<bool>("Artisan.IsBusy");
            setEnduranceStatus = pi.GetIpcSubscriber<bool, object>("Artisan.SetEnduranceStatus");
            getEnduranceStatus = pi.GetIpcSubscriber<bool>("Artisan.GetEnduranceStatus");
            setStopRequest = pi.GetIpcSubscriber<bool, object>("Artisan.SetStopRequest");
            IsAvailable = true;
        }
        catch
        {
            IsAvailable = false;
        }
    }

    public bool CraftItem(ushort recipeId, int amount = 1)
    {
        try
        {
            craftX?.InvokeAction(recipeId, amount);
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Failed to invoke Artisan.CraftX");
            return false;
        }
    }

    public bool IsCrafting()
    {
        try
        {
            return isBusy?.InvokeFunc() ?? false;
        }
        catch
        {
            return false;
        }
    }

    public void StopCrafting()
    {
        try
        {
            setStopRequest?.InvokeAction(true);
        }
        catch { }
    }
}
