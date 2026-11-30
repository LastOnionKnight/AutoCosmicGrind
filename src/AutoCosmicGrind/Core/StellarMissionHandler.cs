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

    // 6 Canonical Cosmic Exploration Fishing Waters on Planet Auxesia
    public static readonly Vector3 PondBotanifish = new(570.18f, 186.61f, 768.71f);
    public static readonly Vector3 FaceBotanifish = new(575.00f, 186.61f, 775.00f);

    public static readonly Vector3 PondFullBloom = new(-215.00f, 57.00f, -467.00f);
    public static readonly Vector3 FaceFullBloom = new(-215.00f, 57.00f, -460.00f);

    public static readonly Vector3 PondTimberpond = new(-685.48f, 57.15f, 448.15f);
    public static readonly Vector3 FaceTimberpond = new(-684.29f, 57.14f, 449.44f);

    public static readonly Vector3 PondAquaculture = new(-718.85f, 57.17f, 429.20f);
    public static readonly Vector3 FaceAquaculture = new(-720.61f, 57.15f, 429.68f);

    public static readonly Vector3 PondMechanism = new(-714.26f, 57.07f, 400.39f);
    public static readonly Vector3 FaceMechanism = new(-715.62f, 57.07f, 398.90f);

    public static readonly Vector3 PondStratostone = new(-715.00f, 57.00f, 415.00f);
    public static readonly Vector3 FaceStratostone = new(-716.00f, 57.00f, 416.00f);

    // Complete mapping of all 28 Cosmic Exploration Fisher Missions (1650-1677) + Mecha-Ops
    public static readonly Dictionary<ushort, MissionInfo> KnownMissions = new()
    {
        [1650] = new MissionInfo(1650, "Aquaculture Impact Survey", 18, 10, PondAquaculture, FaceAquaculture, 48083, string.Empty),
        [1651] = new MissionInfo(1651, "Timberpond Specimen Survey", 18, 10, PondTimberpond, FaceTimberpond, 48083, string.Empty),
        [1652] = new MissionInfo(1652, "Timberpond Environmental Survey", 18, 10, PondAquaculture, FaceAquaculture, 48083, string.Empty),
        [1653] = new MissionInfo(1653, "Regular Base Resupply", 18, 10, PondTimberpond, FaceTimberpond, 48083, string.Empty),
        [1654] = new MissionInfo(1654, "Large Aquatic Specimen Distribution Survey", 18, 50, PondAquaculture, FaceAquaculture, 48083, string.Empty),
        [1655] = new MissionInfo(1655, "Auxesia Bait Suitability Testing", 18, 50, PondTimberpond, FaceTimberpond, 48083, string.Empty),
        [1656] = new MissionInfo(1656, "Large Aquatic Specimen Collection", 18, 50, PondAquaculture, FaceAquaculture, 48083, string.Empty),
        [1657] = new MissionInfo(1657, "Valuable Southern-central Specimens", 18, 50, PondTimberpond, FaceTimberpond, 48083, string.Empty),
        [1658] = new MissionInfo(1658, "Sprouting Towerling Environmental Survey", 18, 90, PondBotanifish, FaceBotanifish, 48083, string.Empty),
        [1659] = new MissionInfo(1659, "Cosmic Tarantula Testing", 18, 90, PondFullBloom, FaceFullBloom, 48083, string.Empty),
        [1660] = new MissionInfo(1660, "Botanifish Research", 18, 90, PondBotanifish, FaceBotanifish, 48083, string.Empty),
        [1661] = new MissionInfo(1661, "Valuable Ruin Specimens", 18, 90, PondFullBloom, FaceFullBloom, 48083, string.Empty),
        [1662] = new MissionInfo(1662, "Aquatic Flora Distribution Survey", 18, 90, PondBotanifish, FaceBotanifish, 48083, string.Empty),
        [1663] = new MissionInfo(1663, "Emerald Springs Specimen Survey", 18, 100, PondBotanifish, FaceBotanifish, 48083, string.Empty),
        [1664] = new MissionInfo(1664, "Freshwater Arthrolure Testing", 18, 100, PondFullBloom, FaceFullBloom, 48083, string.Empty),
        [1665] = new MissionInfo(1665, "Aquatic Mechanism Operational Survey", 18, 100, PondMechanism, FaceMechanism, 48083, string.Empty),
        [1666] = new MissionInfo(1666, "Emerald Springs Environmental Survey", 18, 100, PondBotanifish, FaceBotanifish, 48083, string.Empty),
        [1667] = new MissionInfo(1667, "Valuable Northern-central Specimens", 18, 100, PondFullBloom, FaceFullBloom, 48083, string.Empty),
        [1668] = new MissionInfo(1668, "Aquatic Mechanism Distribution Survey", 18, 100, PondMechanism, FaceMechanism, 48083, string.Empty),
        [1669] = new MissionInfo(1669, "EX: Northern-central Specimen Survey", 18, 100, PondFullBloom, FaceFullBloom, 48083, string.Empty),
        [1670] = new MissionInfo(1670, "EX: Large Aquatic Organism Distribution Survey", 18, 100, PondMechanism, FaceMechanism, 48083, string.Empty),
        [1671] = new MissionInfo(1671, "EX: Large Mutant Distribution Survey", 18, 100, PondFullBloom, FaceFullBloom, 48083, string.Empty),
        [1672] = new MissionInfo(1672, "EX+: Full Bloom Fountain Specimen Survey", 18, 100, PondFullBloom, FaceFullBloom, 48083, string.Empty),
        [1673] = new MissionInfo(1673, "EX+: Western Nervure Cultivation Survey", 18, 100, PondMechanism, FaceMechanism, 48083, string.Empty),
        [1674] = new MissionInfo(1674, "EX+: Stratostone Shores Environmental Survey", 18, 100, PondStratostone, FaceStratostone, 48083, string.Empty),
        [1675] = new MissionInfo(1675, "Master: Botanifish Diversity Survey", 18, 100, PondBotanifish, FaceBotanifish, 48083, string.Empty),
        [1676] = new MissionInfo(1676, "Master: Botanifish Ecosystem Survey", 18, 100, PondBotanifish, FaceBotanifish, 48083, string.Empty),
        [1677] = new MissionInfo(1677, "Master: Legendary Botanifish Survey", 18, 100, PondBotanifish, FaceBotanifish, 48083, string.Empty),
        [1698] = new MissionInfo(1698, "Luminescent Aquatic Flora", 18, 100, PondMechanism, FaceMechanism, 48083, string.Empty),
        [1699] = new MissionInfo(1699, "Incense Materials", 18, 100, PondFullBloom, FaceFullBloom, 48083, string.Empty)
    };

    public static (Vector3 Spot, Vector3 Face) ResolvePondFromMarker(int x, int y)
    {
        // Botanifish / Emerald Springs: near (1607, 1791) or (1698, 1594)
        if (x > 1400 && y > 1500)
            return (PondBotanifish, FaceBotanifish);

        // Full Bloom Fountain / Northern: near (792, 568) or (420, 482)
        if (y < 800)
            return (PondFullBloom, FaceFullBloom);

        // Timberpond / Southern-central: near (954, 1665)
        if (x > 800 && y > 1400)
            return (PondTimberpond, FaceTimberpond);

        // Aquaculture: near (1554, 1074)
        if (x > 1300 && y < 1400)
            return (PondAquaculture, FaceAquaculture);

        // Stratostone Shores: near (340, 1654)
        if (x < 500 && y > 1400)
            return (PondStratostone, FaceStratostone);

        // Default to Western Nervure / Mechanism
        return (PondMechanism, FaceMechanism);
    }

    public static Vector3 ResolveClusterFromMarker(int markerX, int markerY)
    {
        float worldX = markerX - 1024.0f;
        float worldZ = markerY - 1024.0f;
        // Planet Auxesia surface elevation: 186m for upper spires/terraces, 57m for lower valley
        float worldY = (worldX > 300 && worldZ > 500) ? 186.6f : 57.1f;
        return new Vector3(worldX, worldY, worldZ);
    }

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

        // Dynamic resolution from Lumina game data if not in static dictionary
        string name = $"Stellar Mission #{missionId}";
        try
        {
            var sheet = Plugin.Data.GetExcelSheet<Lumina.Excel.Sheets.WKSMissionUnit>();
            if (sheet != null && sheet.TryGetRow(missionId, out var row))
            {
                name = row.Name.ExtractText().Replace("\uE0BE", "").Trim();
                byte job = 18;
                foreach (var cat in row.ClassJobCategory)
                {
                    if (cat.IsValid)
                    {
                        var catName = cat.Value.Name.ExtractText();
                        if (catName.Contains("MIN")) job = 16;
                        else if (catName.Contains("BTN")) job = 17;
                        else if (catName.Contains("FSH")) job = 18;
                    }
                }

                foreach (var todo in row.MissionToDo)
                {
                    if (todo.IsValid && todo.Value.MapMarker.IsValid)
                    {
                        var marker = todo.Value.MapMarker.Value;
                        if (marker.X != 0 || marker.Y != 0)
                        {
                            if (job == 18)
                            {
                                var pond = ResolvePondFromMarker(marker.X, marker.Y);
                                return new MissionInfo(missionId, name, 18, 100, pond.Spot, pond.Face, 48083, string.Empty);
                            }
                            else
                            {
                                var cluster = ResolveClusterFromMarker(marker.X, marker.Y);
                                return new MissionInfo(missionId, name, job, 100, cluster, Vector3.Zero, 0, string.Empty);
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, $"Failed to dynamically resolve mission #{missionId} from Lumina.");
        }

        // Safe fallback to Botanifish pond
        return new MissionInfo(
            missionId,
            name,
            18,
            100,
            PondBotanifish,
            FaceBotanifish,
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
            if (id != 0)
                return GetMissionInfo(id).Name;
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

    public static ushort GetRecipeForMission(ushort missionId)
    {
        try
        {
            var sheet = Plugin.Data?.GetExcelSheet<Lumina.Excel.Sheets.WKSMissionUnit>();
            if (sheet != null && sheet.TryGetRow(missionId, out var row))
            {
                return (ushort)row.WKSMissionRecipe.RowId;
            }
        }
        catch { }
        return 0;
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
