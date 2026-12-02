using Dalamud.Plugin.Ipc;
using FFXIVClientStructs.FFXIV.Client.Game;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using AutoCosmicGrind.Core;

namespace AutoCosmicGrind.IPC;

public class AutoHookIntegration
{
    private List<string>? cachedPresets = null;
    private DateTime lastPresetReadTime = DateTime.MinValue;
    private ushort lastConfiguredMissionId = 0;

    public bool IsInstalled =>
        Plugin.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "AutoHook" && p.IsLoaded) ||
        Plugin.CommandManager.Commands.ContainsKey("/ahstart");

    public void OpenAutoHookUI()
    {
        try
        {
            if (Plugin.CommandManager.Commands.ContainsKey("/autohook"))
            {
                Plugin.CommandManager.ProcessCommand("/autohook");
            }
            else if (Plugin.CommandManager.Commands.ContainsKey("/ahcfg"))
            {
                Plugin.CommandManager.ProcessCommand("/ahcfg");
            }
            else if (Plugin.CommandManager.Commands.ContainsKey("/ah"))
            {
                Plugin.CommandManager.ProcessCommand("/ah");
            }
            LogManager.Ipc("AutoHook", "Opened AutoHook UI.");
        }
        catch (Exception ex)
        {
            LogManager.Warn("AutoHook", $"Failed to open AutoHook UI: {ex.Message}");
        }
    }

    public List<string> GetAvailablePresets()
    {
        if (cachedPresets != null && (DateTime.UtcNow - lastPresetReadTime).TotalSeconds < 10.0)
            return cachedPresets;

        var list = new List<string>();
        try
        {
            var configPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "XIVLauncher", "pluginConfigs", "AutoHook.json");

            if (File.Exists(configPath))
            {
                var json = File.ReadAllText(configPath);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("HookPresets", out var hp) &&
                    hp.TryGetProperty("CustomPresets", out var cp) &&
                    cp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var elem in cp.EnumerateArray())
                    {
                        if (elem.TryGetProperty("PresetName", out var pn))
                        {
                            var s = pn.GetString();
                            if (!string.IsNullOrWhiteSpace(s))
                                list.Add(s);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to parse AutoHook presets from AutoHook.json.");
        }

        cachedPresets = list;
        lastPresetReadTime = DateTime.UtcNow;
        return list;
    }

    public string? FindPresetForMission(ushort missionId, string? missionName)
    {
        var presets = GetAvailablePresets();
        string idTag = $"[{missionId}]";

        // 1. Search for exact prefix or match e.g. "[1670] EX: Large Aquatic Organism Distribution Survey "
        var match = presets.FirstOrDefault(p => p.StartsWith(idTag, StringComparison.OrdinalIgnoreCase) || p.Contains(idTag, StringComparison.OrdinalIgnoreCase));
        if (match != null) return match;

        // 2. Search for mission name substring
        if (!string.IsNullOrWhiteSpace(missionName))
        {
            string clean = missionName.Replace("\uE0BE", "").Trim();
            match = presets.FirstOrDefault(p => p.Contains(clean, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }

        return null;
    }

    public bool SelectPreset(string presetName)
    {
        if (string.IsNullOrWhiteSpace(presetName)) return false;
        try
        {
            Plugin.CommandManager.ProcessCommand($"/ahpreset {presetName}");
            Plugin.Chat.Print($"[Auto Cosmic Grind] Selected AutoHook Preset: '{presetName}'");
            LogManager.Ipc("AutoHook", $"Command: /ahpreset {presetName} executed.");
            return true;
        }
        catch (Exception ex)
        {
            LogManager.Warn("AutoHook", $"Failed to select preset '{presetName}': {ex.Message}");
            return false;
        }
    }

    public unsafe void SetBait(uint baitId)
    {
        if (baitId == 0) return;
        try
        {
            // Resolve localized bait name from Lumina Item sheet (AutoHook /ahbait throws on raw numeric IDs)
            var itemSheet = Plugin.Data?.GetExcelSheet<Lumina.Excel.Sheets.Item>();
            if (itemSheet != null && itemSheet.TryGetRow(baitId, out var itemRow))
            {
                var baitName = itemRow.Name.ExtractText().Trim();
                if (!string.IsNullOrWhiteSpace(baitName))
                {
                    Plugin.CommandManager.ProcessCommand($"/ahbait {baitName}");
                    LogManager.Ipc("AutoHook", $"Set bait to '{baitName}' (ID #{baitId}).");
                }
            }
        }
        catch (Exception ex)
        {
            LogManager.Warn("AutoHook", $"Failed to set bait: {ex.Message}");
        }
    }

    public unsafe bool StartAutoHook(ushort missionId, string? missionName = null, uint requiredBaitId = 0, string? base64Preset = null)
    {
        bool anySuccess = false;

        try
        {
            if (lastConfiguredMissionId != missionId)
            {
                lastConfiguredMissionId = missionId;
                LogManager.Ipc("AutoHook", $"Configuring AutoHook & commencing fishing session for Mission #{missionId} ({missionName})...");

                // 1. Enable AutoHook Engine & AutoCast via IPC & Command
                try
                {
                    var subState = Plugin.PluginInterface.GetIpcSubscriber<bool, object?>("AutoHook.SetPluginState");
                    subState.InvokeAction(true);
                }
                catch { }

                try
                {
                    var subCast = Plugin.PluginInterface.GetIpcSubscriber<bool, object?>("AutoHook.SetAutoCastState");
                    subCast.InvokeAction(true);
                }
                catch { }

                Plugin.CommandManager.ProcessCommand("/ahon");

                // 2. Automatically find and select the mission preset
                string? matchedPreset = FindPresetForMission(missionId, missionName);
                if (!string.IsNullOrEmpty(matchedPreset))
                {
                    LogManager.Ipc("AutoHook", $"Found exact AutoHook preset: '{matchedPreset}'. Selecting preset...");
                    SelectPreset(matchedPreset);
                    anySuccess = true;
                }
                else if (!string.IsNullOrWhiteSpace(Plugin.Config.AutoHookCustomPreset))
                {
                    SelectPreset(Plugin.Config.AutoHookCustomPreset);
                }
                else if (!string.IsNullOrWhiteSpace(missionName))
                {
                    SelectPreset(missionName);
                }

                // 3. Inject anonymous preset if provided for this mission
                if (!string.IsNullOrWhiteSpace(base64Preset))
                {
                    ApplyPreset(base64Preset);
                }

                // 4. Equip required mission bait only if no matched AutoHook preset was found
                if (string.IsNullOrEmpty(matchedPreset) && requiredBaitId != 0)
                {
                    SetBait(requiredBaitId);
                }

                // 5. Open AutoHook UI if configured or user-requested
                if (Plugin.Config.OpenAutoHookUiOnStart)
                {
                    OpenAutoHookUI();
                }
            }

            // 6. Start fishing session via AutoHook's official start command
            Plugin.CommandManager.ProcessCommand("/ahstart");

            // 7. Dispatch Action 289 (Cast) directly if ready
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
            lastConfiguredMissionId = 0;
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

            // 2. Process command /ahoff
            try
            {
                Plugin.CommandManager.ProcessCommand("/ahoff");
            }
            catch { }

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
