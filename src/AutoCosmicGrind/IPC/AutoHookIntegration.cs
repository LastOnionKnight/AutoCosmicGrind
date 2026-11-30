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

    public void OpenAutoHookUI()
    {
        try
        {
            if (Plugin.CommandManager.Commands.ContainsKey("/ah"))
            {
                Plugin.CommandManager.ProcessCommand("/ah");
            }
            else if (Plugin.CommandManager.Commands.ContainsKey("/autohook"))
            {
                Plugin.CommandManager.ProcessCommand("/autohook");
            }
            LogManager.Ipc("AutoHook", "Opened AutoHook UI.");
        }
        catch (Exception ex)
        {
            LogManager.Warn("AutoHook", $"Failed to open AutoHook UI: {ex.Message}");
        }
    }

    public bool SelectPreset(string presetName)
    {
        if (string.IsNullOrWhiteSpace(presetName)) return false;
        bool anySuccess = false;

        // 1. Try SetPreset IPC
        try
        {
            var sub = Plugin.PluginInterface.GetIpcSubscriber<string, object?>("AutoHook.SetPreset");
            sub.InvokeAction(presetName);
            LogManager.Ipc("AutoHook", $"IPC: AutoHook.SetPreset('{presetName}') invoked.");
            anySuccess = true;
        }
        catch { }

        // 2. Fallback command: /ahpreset <name>
        try
        {
            Plugin.CommandManager.ProcessCommand($"/ahpreset {presetName}");
            LogManager.Ipc("AutoHook", $"Command: /ahpreset {presetName} executed.");
            anySuccess = true;
        }
        catch { }

        return anySuccess;
    }

    public unsafe bool StartAutoHook(string? missionName = null, string? base64Preset = null)
    {
        LogManager.Ipc("AutoHook", "Configuring AutoHook & commencing fishing session...");
        bool anySuccess = false;

        try
        {
            // 1. Select appropriate preset / options
            if (!string.IsNullOrWhiteSpace(missionName))
            {
                SelectPreset(missionName);
            }

            if (!string.IsNullOrWhiteSpace(Plugin.Config.AutoHookCustomPreset))
            {
                SelectPreset(Plugin.Config.AutoHookCustomPreset);
            }
            else
            {
                SelectPreset("Cosmic Exploration");
                SelectPreset("Cosmic");
            }

            // 2. Invalidate/Inject anonymous preset if provided for this mission
            if (!string.IsNullOrWhiteSpace(base64Preset))
            {
                ApplyPreset(base64Preset);
            }

            // 3. Enable AutoHook Engine & AutoCast via IPC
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

            try
            {
                var subCast = Plugin.PluginInterface.GetIpcSubscriber<bool, object?>("AutoHook.SetAutoCastState");
                subCast.InvokeAction(true);
                LogManager.Ipc("AutoHook", "IPC: SetAutoCastState(true) invoked.");
                anySuccess = true;
            }
            catch { }

            // 4. Fallback chat commands: /ahon and /ahstart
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

            // 5. Pull up AutoHook UI if configured
            if (Plugin.Config.OpenAutoHookUiOnStart)
            {
                OpenAutoHookUI();
            }

            // 6. Commence fishing: Dispatch Action 289 (Cast) directly if ready
            var am = ActionManager.Instance();
            if (am != null && am->GetActionStatus(ActionType.Action, 289) == 0)
            {
                am->UseAction(ActionType.Action, 289);
                LogManager.Ipc("AutoHook", "Dispatched Action 289 (Cast) to commence fishing.");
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
