using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System;

namespace AutoCosmicGrind.Core;

public enum MechaOpHandling : int
{
    AutoAccept = 0, // Auto-accept prompt & participate
    Ignore = 1,     // Auto-decline prompt & continue gathering
    Manual = 2      // Notify only, do not click prompt
}

public class MechaOpsHandler
{
    private DateTime lastActionTime = DateTime.MinValue;

    public unsafe bool IsMechaOpActive
    {
        get
        {
            var mgr = WKSManager.Instance();
            if (mgr == null) return false;

            // Check Mecha Event Module for active event flags
            if (mgr->MechaEventModule != null && mgr->MechaEventModule->CurrentEvent != null)
            {
                var ev = mgr->MechaEventModule->CurrentEvent;
                if ((ev->EventProgress > 0 && ev->Flags.HasFlag(WKSMechaEventFlag.IsEventActive)) ||
                    ev->Flags.HasFlag(WKSMechaEventFlag.PilotRegistrationOpen) ||
                    ev->Flags.HasFlag(WKSMechaEventFlag.GroundSupportTeleportOpen))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public unsafe int EventProgress
    {
        get
        {
            var mgr = WKSManager.Instance();
            if (mgr != null && mgr->MechaEventModule != null && mgr->MechaEventModule->CurrentEvent != null)
            {
                var ev = mgr->MechaEventModule->CurrentEvent;
                if (ev->EventProgressMax > 0)
                    return (int)((float)ev->EventProgress / ev->EventProgressMax * 100f);
            }
            return 0;
        }
    }

    public unsafe int PersonalProgress
    {
        get
        {
            var mgr = WKSManager.Instance();
            if (mgr != null && mgr->MechaEventModule != null && mgr->MechaEventModule->CurrentEvent != null)
            {
                return mgr->MechaEventModule->CurrentEvent->Contribution;
            }
            return 0;
        }
    }

    public unsafe void Update()
    {
        if (!Plugin.Config.IsRunning) return;
        if (!Plugin.StellarMissions.IsInCosmicExploration) return;

        var now = DateTime.UtcNow;
        if ((now - lastActionTime).TotalMilliseconds < 1000) return;

        var ptr = Plugin.GameGui.GetAddonByName("SelectYesno");
        if (ptr.Address == nint.Zero) return;

        var addon = (AddonSelectYesno*)ptr.Address;
        if (addon == null || !addon->AtkUnitBase.IsVisible || !addon->AtkUnitBase.IsReady) return;

        string prompt = string.Empty;
        if (addon->PromptText != null)
        {
            prompt = addon->PromptText->NodeText.ToString();
        }

        // 1. Mission Commence Confirmation: "Commence selected mission?"
        if (!string.IsNullOrWhiteSpace(prompt) &&
            prompt.Contains("Commence selected mission", StringComparison.OrdinalIgnoreCase))
        {
            lastActionTime = now;
            LogManager.Mission("Auto-confirming 'Commence selected mission?' dialog.");
            ClickButton(&addon->AtkUnitBase, 0); // 0 = Yes
            return;
        }

        // 2. Check if this SelectYesno is explicitly related to Mecha-Op / Emergency Mission
        bool isMechaPrompt = !string.IsNullOrWhiteSpace(prompt) &&
                             (prompt.Contains("mecha", StringComparison.OrdinalIgnoreCase) ||
                              prompt.Contains("emergency", StringComparison.OrdinalIgnoreCase) ||
                              prompt.Contains("operation", StringComparison.OrdinalIgnoreCase) ||
                              prompt.Contains("pilot", StringComparison.OrdinalIgnoreCase));

        if (!isMechaPrompt) return;

        lastActionTime = now;

        switch (Plugin.Config.MechaOpBehavior)
        {
            case MechaOpHandling.AutoAccept:
                Plugin.Log.Info($"[Auto Cosmic Grind] Auto-accepting Mecha-Op prompt: '{prompt}'");
                Plugin.Chat.Print("[Auto Cosmic Grind] Auto-accepted Mecha-Op emergency operation!");
                ClickButton(&addon->AtkUnitBase, 0); // 0 = Yes
                break;

            case MechaOpHandling.Ignore:
                Plugin.Log.Info($"[Auto Cosmic Grind] Auto-declining Mecha-Op prompt to continue gathering.");
                ClickButton(&addon->AtkUnitBase, 1); // 1 = No
                break;

            case MechaOpHandling.Manual:
                // Leave for player
                break;
        }
    }

    private unsafe void ClickButton(AtkUnitBase* addon, int index)
    {
        if (addon == null) return;
        var values = stackalloc AtkValue[1];
        values[0].Type = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType.Int;
        values[0].Int = index;
        addon->FireCallback(1, values, true);
    }
}
