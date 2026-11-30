using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game;
using System;
using System.Linq;

namespace AutoCosmicGrind.IPC;

public class AutoHookIntegration
{
    public bool IsInstalled =>
        Plugin.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "AutoHook" && p.IsLoaded) ||
        Plugin.CommandManager.Commands.ContainsKey("/ahstart");

    public unsafe bool StartAutoHook()
    {
        try
        {
            if (Plugin.CommandManager.Commands.ContainsKey("/ahstart"))
            {
                Plugin.CommandManager.ProcessCommand("/ahstart");
                Plugin.Log.Info("[Auto Cosmic Grind] Started AutoHook via /ahstart.");
                return true;
            }
            else
            {
                // Fallback: Use standard Cast action (289)
                var am = ActionManager.Instance();
                if (am != null && am->GetActionStatus(ActionType.Action, 289) == 0)
                {
                    am->UseAction(ActionType.Action, 289);
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to invoke AutoHook.");
        }
        return false;
    }

    public unsafe void StopFishing()
    {
        try
        {
            var am = ActionManager.Instance();
            if (am != null && am->GetActionStatus(ActionType.Action, 299) == 0)
            {
                am->UseAction(ActionType.Action, 299); // Quit Fishing (299)
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to quit fishing.");
        }
    }
}
