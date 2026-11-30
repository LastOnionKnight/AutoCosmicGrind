using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.WKS;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace AutoCosmicGrind.Core;

public record MissionInfo(
    ushort Id,
    string Name,
    uint JobId,
    int Level,
    Vector3 FishingSpot,
    Vector3 FacePosition,
    uint RequiredBaitId,
    string AutoHookPreset
);

public class StellarMissionHandler
{
    // Auxesia Central Mission Counter / Base coordinates (Phasingway / Researchingway / Alerot)
    public static readonly Vector3 FallbackBaseSpot = new(291.0f, 206.2f, 402.6f);
    private static Vector3 cachedBaseSpot = FallbackBaseSpot;

    public static Vector3 AuxesiaBaseSpot
    {
        get
        {
            var player = Plugin.Objects.LocalPlayer;
            if (player != null)
            {
                foreach (var obj in Plugin.Objects)
                {
                    if (obj == null) continue;
                    if (obj.ObjectKind != Dalamud.Game.ClientState.Objects.Enums.ObjectKind.EventNpc) continue;
                    var name = obj.Name.TextValue;
                    if (name.Contains("Phasingway", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Researchingway", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Alerot", StringComparison.OrdinalIgnoreCase))
                    {
                        cachedBaseSpot = obj.Position;
                        return obj.Position;
                    }
                }
            }
            return cachedBaseSpot;
        }
    }

    // Well-known Dawntrail Cosmic Exploration missions
    public static readonly Dictionary<ushort, MissionInfo> KnownMissions = new()
    {
        [1663] = new MissionInfo(
            1663,
            "Emerald Springs Specimen Survey",
            18, // FSH
            100,
            new Vector3(-685.48f, 57.15f, 448.15f),
            new Vector3(-684.29f, 57.14f, 449.44f),
            48083, // Auxesia Bait
            "AH6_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"
        ),
        [1664] = new MissionInfo(
            1664,
            "Aquatic Mechanism Operational Survey",
            18,
            100,
            new Vector3(-215.0f, 57.0f, -467.0f), // Full Bloom Fountain
            new Vector3(-215.0f, 57.0f, -460.0f),
            48083,
            string.Empty
        ),
        [1670] = new MissionInfo(
            1670,
            "Freshwater Arthrolure Testing",
            18,
            100,
            new Vector3(-215.0f, 57.0f, -467.0f), // Full Bloom Fountain
            new Vector3(-215.0f, 57.0f, -460.0f),
            48083,
            string.Empty
        ),
        [1665] = new MissionInfo(
            1665,
            "Valuable Northern-central Specimens",
            18,
            100,
            new Vector3(-685.48f, 57.15f, 448.15f),
            new Vector3(-684.29f, 57.14f, 449.44f),
            48083,
            string.Empty
        ),
        [1666] = new MissionInfo(
            1666,
            "EX: Northern-central Specimen Survey",
            18,
            100,
            new Vector3(-685.48f, 57.15f, 448.15f),
            new Vector3(-684.29f, 57.14f, 449.44f),
            48083,
            string.Empty
        ),
        [1660] = new MissionInfo(
            1660,
            "Botanifish Research",
            18,
            90,
            new Vector3(570.18f, 186.61f, 768.71f),
            new Vector3(575.00f, 186.61f, 775.00f),
            48083,
            string.Empty
        ),
        [1658] = new MissionInfo(
            1658,
            "Sprouting Towerling Environmental Survey",
            18,
            90,
            new Vector3(-685.48f, 57.15f, 448.15f),
            new Vector3(-684.29f, 57.14f, 449.44f),
            48083,
            string.Empty
        ),
        [1659] = new MissionInfo(
            1659,
            "Cosmic Tarantula Testing",
            18,
            90,
            new Vector3(570.18f, 186.61f, 768.71f),
            new Vector3(575.00f, 186.61f, 775.00f),
            48083,
            string.Empty
        ),
        [1661] = new MissionInfo(
            1661,
            "Valuable Ruin Specimens",
            18,
            90,
            new Vector3(570.18f, 186.61f, 768.71f),
            new Vector3(575.00f, 186.61f, 775.00f),
            48083,
            string.Empty
        ),
        [1662] = new MissionInfo(
            1662,
            "Aquatic Flora Distribution Survey",
            18,
            90,
            new Vector3(-685.48f, 57.15f, 448.15f),
            new Vector3(-684.29f, 57.14f, 449.44f),
            48083,
            string.Empty
        ),
        [1650] = new MissionInfo(
            1650,
            "Aquaculture Impact Survey",
            18,
            10,
            new Vector3(-683.17f, 56.18f, 410.53f),
            new Vector3(-681.86f, 56.15f, 409.36f),
            48083,
            string.Empty
        ),
        [1651] = new MissionInfo(
            1651,
            "Timberpond Environmental Survey",
            18,
            10,
            new Vector3(-714.26f, 57.07f, 400.39f),
            new Vector3(-715.62f, 57.07f, 398.90f),
            48083,
            string.Empty
        ),
        [1671] = new MissionInfo(
            1671,
            "Large Aquatic Specimen Distribution Survey",
            18,
            50,
            new Vector3(-718.85f, 57.17f, 429.20f),
            new Vector3(-720.61f, 57.15f, 429.68f),
            48083,
            string.Empty
        ),
        [1657] = new MissionInfo(
            1657,
            "Valuable Southern-central Specimens",
            18, // FSH
            50,
            new Vector3(-685.48f, 57.15f, 448.15f),
            new Vector3(-684.29f, 57.14f, 449.44f),
            48083, // Auxesia Bait
            string.Empty
        )
    };

    public static MissionInfo GetMissionInfo(ushort missionId)
    {
        if (KnownMissions.TryGetValue(missionId, out var info))
            return info;

        var player = Plugin.Objects.LocalPlayer;
        if (player != null && Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing])
        {
            // Player is already actively fishing at the target hole
            return new MissionInfo(
                missionId,
                $"Stellar Mission #{missionId}",
                18,
                100,
                player.Position,
                player.Position,
                48083,
                string.Empty
            );
        }

        // Dynamic fallback for any other Auxesia Fisher mission
        return new MissionInfo(
            missionId,
            $"Stellar Mission #{missionId}",
            18,
            100,
            new Vector3(-685.48f, 57.15f, 448.15f),
            new Vector3(-684.29f, 57.14f, 449.44f),
            48083,
            string.Empty
        );
    }

    public unsafe bool IsWKSMissionAddonOpen
    {
        get
        {
            var ptr = Plugin.GameGui.GetAddonByName("WKSMission");
            if (ptr.Address == nint.Zero) return false;
            var addon = (AtkUnitBase*)ptr.Address;
            return addon != null && addon->IsVisible;
        }
    }

    public unsafe ushort ActiveMissionId
    {
        get
        {
            var mgr = WKSManager.Instance();
            if (mgr == null) return 0;
            return mgr->State.CurrentMission.MissionUnitRowId;
        }
    }

    public int MissionCatchesThisRun { get; set; } = 0;
    public int RequiredCatchesForMission { get; set; } = 1;
    public uint StartingScoreThisRun { get; set; } = 0;
    public ushort LastTrackedMissionId { get; set; } = 0;
    public DateTime MissionStartTime { get; set; } = DateTime.MinValue;

    public unsafe uint ActiveMissionScore
    {
        get
        {
            var mgr = WKSManager.Instance();
            if (mgr == null) return 0;
            return mgr->State.CurrentMission.ScoreUInt;
        }
    }

    public unsafe (uint Silver, uint Gold, uint Current) GetMissionRequirementsFromAddon()
    {
        try
        {
            var ptr = Plugin.GameGui.GetAddonByName("WKSMissionInfomation");
            if (ptr.Address == nint.Zero) return (0, 0, 0);
            var addon = (AtkUnitBase*)ptr.Address;
            if (addon == null || !addon->IsVisible) return (0, 0, 0);

            uint silver = 0, gold = 0, current = 0;
            var numbers = new List<uint>();
            for (int i = 0; i < addon->UldManager.NodeListCount; i++)
            {
                var node = addon->UldManager.NodeList[i];
                if (node == null || node->Type != NodeType.Text) continue;
                var textNode = (AtkTextNode*)node;
                var text = textNode->NodeText.ToString();
                if (string.IsNullOrWhiteSpace(text)) continue;

                var clean = text.Replace(",", "").Trim();
                if (uint.TryParse(clean, out var val) && val > 0)
                {
                    numbers.Add(val);
                }
            }

            if (numbers.Count >= 2)
            {
                numbers.Sort();
                silver = numbers[^2];
                gold = numbers[^1];
            }
            return (silver, gold, current);
        }
        catch
        {
            return (0, 0, 0);
        }
    }

    public unsafe bool IsActiveMissionComplete
    {
        get
        {
            var mgr = WKSManager.Instance();
            if (mgr == null) return false;
            var curId = mgr->State.CurrentMission.MissionUnitRowId;
            if (curId == 0)
            {
                LastTrackedMissionId = 0;
                MissionCatchesThisRun = 0;
                return false;
            }

            // Track mission ID changes
            if (curId != LastTrackedMissionId)
            {
                LastTrackedMissionId = curId;
                MissionCatchesThisRun = 0;
                StartingScoreThisRun = mgr->State.CurrentMission.ScoreUInt;
                MissionStartTime = DateTime.UtcNow;
                LogManager.Mission($"Mission active: #{curId} ({ActiveMissionName}). Baseline score: {StartingScoreThisRun}");
            }

            // Require minimum 2 seconds after acceptance to prevent race conditions
            if ((DateTime.UtcNow - MissionStartTime).TotalSeconds < 2.0)
                return false;

            uint curScore = mgr->State.CurrentMission.ScoreUInt;

            // 1. Custom target score if explicitly set by user (> 1)
            if (Plugin.Config.TargetScorePerMission > 1 && curScore >= (uint)Plugin.Config.TargetScorePerMission)
                return true;

            // 2. Read requirements from the active Mission in Progress window
            var (silver, gold, _) = GetMissionRequirementsFromAddon();
            if (silver > 0)
            {
                if (Plugin.Config.RequireGoldRating && gold > 0)
                    return curScore >= gold;
                return curScore >= silver;
            }

            // 3. Catches/gathered items in this run reached requirement
            if (RequiredCatchesForMission > 0 && MissionCatchesThisRun >= RequiredCatchesForMission)
                return true;

            return false;
        }
    }

    public static Dalamud.Game.ClientState.Objects.Types.IGameObject? FindDebriefingNpc()
    {
        // 1. Researchingway
        foreach (var obj in Plugin.Objects)
        {
            if (obj == null) continue;
            if (obj.ObjectKind != Dalamud.Game.ClientState.Objects.Enums.ObjectKind.EventNpc) continue;
            var name = obj.Name.TextValue;
            if (name.Contains("Researchingway", StringComparison.OrdinalIgnoreCase))
                return obj;
        }

        // 2. Phasingway / Alerot fallback
        foreach (var obj in Plugin.Objects)
        {
            if (obj == null) continue;
            if (obj.ObjectKind != Dalamud.Game.ClientState.Objects.Enums.ObjectKind.EventNpc) continue;
            var name = obj.Name.TextValue;
            if (name.Contains("Phasingway", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Alerot", StringComparison.OrdinalIgnoreCase))
                return obj;
        }

        return null;
    }

    private static DateTime lastDialogueActionTime = DateTime.MinValue;

    public static unsafe bool ProcessDebriefingDialogue()
    {
        var now = DateTime.UtcNow;
        if ((now - lastDialogueActionTime).TotalMilliseconds < 500)
            return false;

        // 1. Talk addon
        var talkPtr = Plugin.GameGui.GetAddonByName("Talk");
        if (talkPtr.Address != nint.Zero)
        {
            var talk = (AtkUnitBase*)talkPtr.Address;
            if (talk != null && talk->IsVisible && talk->IsReady)
            {
                lastDialogueActionTime = now;
                ClickAddon(talk, 0);
                return true;
            }
        }

        // 2. SelectString addon (Options list)
        var selPtr = Plugin.GameGui.GetAddonByName("SelectString");
        if (selPtr.Address != nint.Zero)
        {
            var sel = (AtkUnitBase*)selPtr.Address;
            if (sel != null && sel->IsVisible && sel->IsReady)
            {
                lastDialogueActionTime = now;
                ClickAddon(sel, 0);
                return true;
            }
        }

        // 3. SelectYesno addon
        var yesnoPtr = Plugin.GameGui.GetAddonByName("SelectYesno");
        if (yesnoPtr.Address != nint.Zero)
        {
            var yesno = (AtkUnitBase*)yesnoPtr.Address;
            if (yesno != null && yesno->IsVisible && yesno->IsReady)
            {
                lastDialogueActionTime = now;
                ClickAddon(yesno, 0);
                return true;
            }
        }

        return false;
    }

    public static unsafe void ClickAddon(AtkUnitBase* addon, int index)
    {
        if (addon == null) return;
        var values = stackalloc AtkValue[1];
        values[0].Type = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType.Int;
        values[0].Int = index;
        addon->FireCallback(1, values, true);
    }

    public unsafe string ActiveMissionName
    {
        get
        {
            var id = ActiveMissionId;
            if (id != 0 && KnownMissions.TryGetValue(id, out var info))
                return info.Name;
            if (id != 0)
                return $"Stellar Mission #{id}";
            return "None";
        }
    }

    public unsafe bool InitiateMission(ushort missionId)
    {
        try
        {
            // If mounted, dismount first and wait for foot condition
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
            {
                LogManager.Mission("Character mounted. Dismounting before initiating mission...");
                Plugin.CommandManager.ProcessCommand("/dismount");
                return false;
            }

            var agent = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentWKSMission.Instance();
            if (agent != null)
            {
                LogManager.Mission($"Initiating Stellar Mission #{missionId} via AgentWKSMission...");
                agent->StartMission(missionId);
                return true;
            }

            var mgr = WKSManager.Instance();
            if (mgr != null && mgr->MissionModule != null)
            {
                LogManager.Mission($"Initiating Stellar Mission #{missionId} via WKSManager...");
                mgr->MissionModule->InitiateMission(missionId);
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            LogManager.Error("StellarMissions", $"Failed to initiate Stellar Mission #{missionId}", ex);
        }
        return false;
    }

    public unsafe bool ReportMission()
    {
        try
        {
            var mgr = WKSManager.Instance();
            if (mgr != null && mgr->MissionModule != null)
            {
                LogManager.Mission($"Turning in completed Stellar Mission #{ActiveMissionId} ({ActiveMissionName}) via WKSManager...");
                mgr->MissionModule->ReportMission();
                return true;
            }
        }
        catch (Exception ex)
        {
            LogManager.Error("StellarMissions", "Failed to turn in Stellar Mission.", ex);
        }
        return false;
    }

    public unsafe void OpenMissionMenu()
    {
        try
        {
            var agent = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentWKSMission.Instance();
            if (agent != null)
            {
                agent->Show();
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to open WKSMission agent.");
        }
    }

    public unsafe void FacePosition(Vector3 targetPos)
    {
        try
        {
            var am = ActionManager.Instance();
            if (am != null)
            {
                Vector3 pos = targetPos;
                am->AutoFaceTargetPosition(&pos);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Failed to auto-face fishing target.");
        }
    }
}
