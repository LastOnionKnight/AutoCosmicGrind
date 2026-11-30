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
            // Try AutoHook IPC SetPluginState(true)
            try
            {
                var sub = Plugin.PluginInterface.GetIpcSubscriber<bool, object>("AutoHook.SetPluginState");
                sub.InvokeAction(true);
            }
            catch { }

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

    public void ApplyPreset(string base64Preset)
    {
        if (string.IsNullOrWhiteSpace(base64Preset)) return;
        try
        {
            var sub = Plugin.PluginInterface.GetIpcSubscriber<string, object>("AutoHook.CreateAndSelectAnonymousPreset");
            sub.InvokeAction(base64Preset);
            Plugin.Log.Info("[Auto Cosmic Grind] Injected anonymous AutoHook preset.");
        }
        catch (Exception ex)
        {
            Plugin.Log.Debug(ex, "Could not inject AutoHook preset via IPC.");
        }
    }

    public unsafe void StopFishing()
    {
        try
        {
            // 1. Invoke AutoHook IPC to disable the plugin engine immediately
            try
            {
                var sub = Plugin.PluginInterface.GetIpcSubscriber<bool, object>("AutoHook.SetPluginState");
                sub.InvokeAction(false);
            }
            catch { }

            try
            {
                var subCast = Plugin.PluginInterface.GetIpcSubscriber<bool, object>("AutoHook.SetAutoCastState");
                subCast.InvokeAction(false);
            }
            catch { }

            // 2. Process command /ahstop
            if (Plugin.CommandManager.Commands.ContainsKey("/ahstop"))
            {
                Plugin.CommandManager.ProcessCommand("/ahstop");
            }

            // 3. Stand up / Quit fishing action 299
            var am = ActionManager.Instance();
            if (am != null)
            {
                if (am->GetActionStatus(ActionType.Action, 299) == 0)
                {
                    am->UseAction(ActionType.Action, 299); // Quit Fishing (299)
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to quit fishing.");
        }
    }
}
