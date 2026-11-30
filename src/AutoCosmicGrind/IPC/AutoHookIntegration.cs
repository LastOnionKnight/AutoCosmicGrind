using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game;
using System;
using System.Linq;
using AutoCosmicGrind.Core;

namespace AutoCosmicGrind.IPC;

public class AutoHookIntegration
{
    public bool IsInstalled =>
        Plugin.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "AutoHook" && p.IsLoaded) ||
        Plugin.CommandManager.Commands.ContainsKey("/ahstart");

    public unsafe bool StartAutoHook()
    {
        LogManager.Ipc("AutoHook", "Initiating AutoHook fishing session...");
        bool anySuccess = false;

        try
        {
            // 1. Try AutoHook IPC SetPluginState(true)
            try
            {
                var subState = Plugin.PluginInterface.GetIpcSubscriber<bool, object?>("AutoHook.SetPluginState");
                subState.InvokeAction(true);
                LogManager.Ipc("AutoHook", "IPC: SetPluginState(true) invoked.");
                anySuccess = true;
            }
            catch (Exception ex)
            {
                LogManager.Warn("AutoHook", $"IPC SetPluginState failed: {ex.Message}");
            }

            // 2. Try AutoHook IPC StartFishing (direct session start)
            try
            {
                var subStart = Plugin.PluginInterface.GetIpcSubscriber<object?>("AutoHook.StartFishing");
                subStart.InvokeAction();
                LogManager.Ipc("AutoHook", "IPC: StartFishing() invoked.");
                anySuccess = true;
            }
            catch (Exception ex)
            {
                LogManager.Warn("AutoHook", $"IPC StartFishing failed: {ex.Message}");
            }

            // 3. Fallback chat commands: /ahon and /ahstart
            if (Plugin.CommandManager.Commands.ContainsKey("/ahon"))
            {
                Plugin.CommandManager.ProcessCommand("/ahon");
                LogManager.Ipc("AutoHook", "Executed /ahon.");
                anySuccess = true;
            }

            if (Plugin.CommandManager.Commands.ContainsKey("/ahstart"))
            {
                Plugin.CommandManager.ProcessCommand("/ahstart");
                LogManager.Ipc("AutoHook", "Executed /ahstart.");
                anySuccess = true;
            }

            // 4. Standalone Cast Action fallback (289)
            var am = ActionManager.Instance();
            if (am != null && am->GetActionStatus(ActionType.Action, 289) == 0)
            {
                am->UseAction(ActionType.Action, 289);
                LogManager.Ipc("AutoHook", "Dispatched Action 289 (Cast) directly.");
                anySuccess = true;
            }

            return anySuccess;
        }
        catch (Exception ex)
        {
            LogManager.Error("AutoHook", "Failed to start AutoHook fishing", ex);
        }
        return false;
    }

    public void ApplyPreset(string base64Preset)
    {
        if (string.IsNullOrWhiteSpace(base64Preset)) return;
        try
        {
            var sub = Plugin.PluginInterface.GetIpcSubscriber<string, object?>("AutoHook.CreateAndSelectAnonymousPreset");
            sub.InvokeAction(base64Preset);
            LogManager.Ipc("AutoHook", "Injected anonymous AutoHook preset via IPC.");
        }
        catch (Exception ex)
        {
            LogManager.Warn("AutoHook", $"Could not inject preset via IPC: {ex.Message}");
        }
    }

    public unsafe void StopFishing()
    {
        try
        {
            LogManager.Ipc("AutoHook", "Stopping fishing session...");

            // 1. Invoke AutoHook IPC to disable the plugin engine immediately
            try
            {
                var sub = Plugin.PluginInterface.GetIpcSubscriber<bool, object?>("AutoHook.SetPluginState");
                sub.InvokeAction(false);
            }
            catch { }

            try
            {
                var subCast = Plugin.PluginInterface.GetIpcSubscriber<bool, object?>("AutoHook.SetAutoCastState");
                subCast.InvokeAction(false);
            }
            catch { }

            // 2. Process command /ahoff (AutoHook's disable command, /ahstop does not exist)
            if (Plugin.CommandManager.Commands.ContainsKey("/ahoff"))
            {
                Plugin.CommandManager.ProcessCommand("/ahoff");
            }

            // 3. Stand up / Quit fishing action 299
            var am = ActionManager.Instance();
            if (am != null)
            {
                if (am->GetActionStatus(ActionType.Action, 299) == 0)
                {
                    am->UseAction(ActionType.Action, 299); // Quit Fishing
                    LogManager.Ipc("AutoHook", "Dispatched Action 299 (Quit Fishing).");
                }
            }
        }
        catch (Exception ex)
        {
            LogManager.Error("AutoHook", "Failed to stop fishing", ex);
        }
    }
}
