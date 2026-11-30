using System;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace AutoCosmicGrind.Core;

/// <summary>
/// Mirrors AutoDailyTribes' JobSwitcher: locates and equips player gearsets via RaptureGearsetModule.
/// </summary>
public static unsafe class JobSwitcher
{
    public static int FindGearsetForJob(byte classJobId)
    {
        var module = RaptureGearsetModule.Instance();
        if (module == null) return -1;

        for (int i = 0; i < 100; i++)
        {
            if (module->IsValidGearset(i))
            {
                var entry = module->GetGearset(i);
                if (entry != null && entry->ClassJob == classJobId)
                {
                    return i;
                }
            }
        }
        return -1;
    }

    public static bool EquipGearset(int gearsetId)
    {
        var module = RaptureGearsetModule.Instance();
        if (module == null) return false;
        return module->EquipGearset((byte)gearsetId, 0) == 0;
    }

    public static bool SwitchToJob(byte classJobId)
    {
        int gearset = FindGearsetForJob(classJobId);
        if (gearset >= 0)
        {
            return EquipGearset(gearset);
        }
        return false;
    }
}
