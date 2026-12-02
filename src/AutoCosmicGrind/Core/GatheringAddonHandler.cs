using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System;

namespace AutoCosmicGrind.Core;

public unsafe class GatheringAddonHandler
{
    private DateTime lastGatherActionTime = DateTime.MinValue;
    private bool usedBuffsOnThisNode = false;
    private int currentSlotIndex = 0;

    public bool IsAddonOpen()
    {
        var addonPtr = Plugin.GameGui.GetAddonByName("Gathering");
        if (addonPtr.Address == nint.Zero) return false;
        var addon = (AddonGathering*)(nint)addonPtr;
        return addon != null && addon->AtkUnitBase.IsVisible;
    }

    public bool IsAddonReady()
    {
        var addonPtr = Plugin.GameGui.GetAddonByName("Gathering");
        if (addonPtr.Address == nint.Zero) return false;
        var addon = (AddonGathering*)(nint)addonPtr;
        return addon != null && addon->AtkUnitBase.IsVisible && addon->AtkUnitBase.IsReady;
    }

    public void OnNodeOpened()
    {
        usedBuffsOnThisNode = false;
        currentSlotIndex = 0;
        lastGatherActionTime = DateTime.UtcNow.AddMilliseconds(300); // slight initial delay
    }

    public bool ProcessGatheringCycle()
    {
        if (!IsAddonReady())
            return false;

        var now = DateTime.UtcNow;
        if ((now - lastGatherActionTime).TotalMilliseconds < 750)
            return false; // pace actions smoothly

        var player = Plugin.Objects.LocalPlayer;
        if (player == null)
            return false;

        // Try applying GP buffs if not already used on this node
        if (!usedBuffsOnThisNode && Plugin.Config.UseYieldSkills)
        {
            if (TryApplyGpBuffs(player.ClassJob.RowId, player.CurrentGp))
            {
                usedBuffsOnThisNode = true;
                lastGatherActionTime = now.AddMilliseconds(400);
                return false;
            }
            usedBuffsOnThisNode = true; // don't keep trying if insufficient GP
        }

        // Fire gather callback on the first valid populated slot (or matching filter)
        var addonPtr = Plugin.GameGui.GetAddonByName("Gathering");
        if (addonPtr.Address == nint.Zero)
            return false;
        var addon = (AddonGathering*)(nint)addonPtr;
        if (addon == null || !addon->AtkUnitBase.IsVisible || !addon->AtkUnitBase.IsReady)
            return false;

        int slotToClick = FindBestSlot(addon, Plugin.Config.TargetItemFilter);
        if (slotToClick < 0)
            return false;

        currentSlotIndex = slotToClick;

        var values = stackalloc AtkValue[2];
        values[0].Type = AtkValueType.Int;
        values[0].Int = 0;
        values[1].Type = AtkValueType.Int;
        values[1].Int = currentSlotIndex;

        addon->AtkUnitBase.FireCallback(2, values, true);
        lastGatherActionTime = now;
        Plugin.Config.TotalItemsGathered++;
        Plugin.Config.Save();

        return true;
    }

    private static int FindBestSlot(AddonGathering* addon, string filter)
    {
        int firstValid = -1;
        var itemIds = addon->ItemIds;
        var itemSheet = Plugin.Data?.GetExcelSheet<Lumina.Excel.Sheets.Item>();

        for (int i = 0; i < itemIds.Length; i++)
        {
            uint itemId = itemIds[i];
            if (itemId == 0) continue;

            if (firstValid == -1)
                firstValid = i;

            if (!string.IsNullOrWhiteSpace(filter) && itemSheet != null && itemSheet.TryGetRow(itemId, out var row))
            {
                var itemName = row.Name.ExtractText();
                if (itemName.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }

        return firstValid;
    }

    private bool TryApplyGpBuffs(uint classJobId, uint currentGp)
    {
        if (currentGp < Plugin.Config.MinGpForYield)
            return false;

        var actionManager = ActionManager.Instance();
        if (actionManager == null)
            return false;

        uint actionId = 0;

        if (classJobId == 16) // Miner
        {
            if (currentGp >= 500)
                actionId = 241; // King's Yield II (+2 yield)
            else if (currentGp >= 100)
                actionId = 272; // Bountiful Yield II (+1-3 yield)
        }
        else if (classJobId == 17) // Botanist
        {
            if (currentGp >= 500)
                actionId = 224; // Blessed Harvest II (+2 yield)
            else if (currentGp >= 100)
                actionId = 273; // Bountiful Harvest II (+1-3 yield)
        }

        if (actionId > 0 && actionManager->GetActionStatus(ActionType.Action, actionId) == 0)
        {
            actionManager->UseAction(ActionType.Action, actionId);
            Plugin.Log.Info($"[Auto Cosmic Grind] Applied gathering buff: {actionId} at {currentGp} GP");
            return true;
        }

        return false;
    }
}
