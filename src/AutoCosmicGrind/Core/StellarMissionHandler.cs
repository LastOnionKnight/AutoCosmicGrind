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

    // 8 Canonical Cosmic Exploration Fishing Waters on Planet Auxesia
    public static readonly Vector3 PondAquaculture = new(530.0f, 57.15f, 50.0f);
    public static readonly Vector3 FaceAquaculture = new(535.0f, 57.15f, 52.0f);

    public static readonly Vector3 PondTimberpond = new(-70.0f, 57.15f, 641.0f);
    public static readonly Vector3 FaceTimberpond = new(-68.0f, 57.15f, 645.0f);

    public static readonly Vector3 PondBotanifish = new(583.0f, 186.61f, 767.0f);
    public static readonly Vector3 FaceBotanifish = new(586.0f, 186.61f, 772.0f);

    public static readonly Vector3 PondFullBloom = new(-232.0f, 57.10f, -456.0f);
    public static readonly Vector3 FaceFullBloom = new(-232.0f, 57.10f, -450.0f);

    public static readonly Vector3 PondMechanism = new(-633.0f, 57.10f, 248.0f);
    public static readonly Vector3 FaceMechanism = new(-635.0f, 57.10f, 245.0f);

    public static readonly Vector3 PondLargeMutant = new(-604.0f, 57.10f, -542.0f);
    public static readonly Vector3 FaceLargeMutant = new(-605.0f, 57.10f, -540.0f);

    public static readonly Vector3 PondStratostone = new(-684.0f, 57.10f, 630.0f);
    public static readonly Vector3 FaceStratostone = new(-686.0f, 57.10f, 632.0f);

    public static readonly Vector3 PondMasterBotanifish = new(674.0f, 186.61f, 570.0f);
    public static readonly Vector3 FaceMasterBotanifish = new(678.0f, 186.61f, 573.0f);

    public static readonly (Vector3 Spot, Vector3 Face)[] AllPonds = new[]
    {
        (PondAquaculture, FaceAquaculture),
        (PondTimberpond, FaceTimberpond),
        (PondBotanifish, FaceBotanifish),
        (PondFullBloom, FaceFullBloom),
        (PondMechanism, FaceMechanism),
        (PondLargeMutant, FaceLargeMutant),
        (PondStratostone, FaceStratostone),
        (PondMasterBotanifish, FaceMasterBotanifish)
    };

    public static bool TryGetNearbyPond(Vector3 playerPos, out (Vector3 Spot, Vector3 Face) pond)
    {
        foreach (var p in AllPonds)
        {
            if (Vector3.Distance(playerPos, p.Spot) <= 25.0f)
            {
                pond = p;
                return true;
            }
        }
        pond = default;
        return false;
    }

    public static (Vector3 Spot, Vector3 Face) ResolvePondFromMarker(int x, int y)
    {
        float targetX = x - 1024f;
        float targetZ = y - 1024f;

        (Vector3 Spot, Vector3 Face) bestPond = (PondBotanifish, FaceBotanifish);
        float minDistanceSq = float.MaxValue;

        foreach (var p in AllPonds)
        {
            float dx = targetX - p.Spot.X;
            float dz = targetZ - p.Spot.Z;
            float dSq = (dx * dx) + (dz * dz);
            if (dSq < minDistanceSq)
            {
                minDistanceSq = dSq;
                bestPond = p;
            }
        }

        return bestPond;
    }

    public static Vector3 ResolveClusterFromMarker(int markerX, int markerY)
    {
        float worldX = markerX - 1024.0f;
        float worldZ = markerY - 1024.0f;
        // Planet Auxesia surface elevation: 186m for upper spires/terraces, 57m for lower valley
        float worldY = (worldX > 300 && worldZ > 500) ? 186.6f : 57.1f;
        return new Vector3(worldX, worldY, worldZ);
    }

    private static readonly Dictionary<ushort, MissionInfo> MissionCache = new();

    public static MissionInfo GetMissionInfo(ushort missionId)
    {
        if (MissionCache.TryGetValue(missionId, out var cached))
            return cached;

        // Dynamic resolution from Lumina game data across all 11 classes (never call ActiveMissionName here - prevents recursion!)
        string name = $"Stellar Mission #{missionId}";
        try
        {
            var sheet = Plugin.Data.GetExcelSheet<Lumina.Excel.Sheets.WKSMissionUnit>();
            if (sheet != null && sheet.TryGetRow(missionId, out var row))
            {
                var rawName = row.Name.ExtractText().Replace("\uE0BE", "").Trim();
                if (!string.IsNullOrWhiteSpace(rawName))
                    name = rawName;

                byte job = 18;
                foreach (var cat in row.ClassJobCategory)
                {
                    if (cat.IsValid && cat.RowId != 0)
                    {
                        var catName = cat.Value.Name.ExtractText();
                        if (string.IsNullOrWhiteSpace(catName)) continue;
                        if (catName.Contains("MIN")) { job = 16; break; }
                        if (catName.Contains("BTN")) { job = 17; break; }
                        if (catName.Contains("FSH")) { job = 18; break; }
                        if (catName.Contains("CRP")) { job = 8; break; }
                        if (catName.Contains("BSM")) { job = 9; break; }
                        if (catName.Contains("ARM")) { job = 10; break; }
                        if (catName.Contains("GSM")) { job = 11; break; }
                        if (catName.Contains("LTW")) { job = 12; break; }
                        if (catName.Contains("WVR")) { job = 13; break; }
                        if (catName.Contains("ALC")) { job = 14; break; }
                        if (catName.Contains("CUL")) { job = 15; break; }
                        job = 8;
                        break;
                    }
                }

                if (job >= 8 && job <= 15)
                {
                    // Crafters synthesize at work bench / base camp
                    var info = new MissionInfo(missionId, name, job, 100, AuxesiaBaseSpot, Vector3.Zero, 0, string.Empty);
                    MissionCache[missionId] = info;
                    return info;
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
                                var info = new MissionInfo(missionId, name, 18, 100, pond.Spot, pond.Face, 48083, string.Empty);
                                MissionCache[missionId] = info;
                                return info;
                            }
                            else if (job == 16 || job == 17)
                            {
                                var cluster = ResolveClusterFromMarker(marker.X, marker.Y);
                                var info = new MissionInfo(missionId, name, job, 100, cluster, Vector3.Zero, 0, string.Empty);
                                MissionCache[missionId] = info;
                                return info;
                            }
                        }
                    }
                }

                if (job == 16 || job == 17)
                {
                    var info = new MissionInfo(missionId, name, job, 100, new Vector3(300f, 57.1f, 400f), Vector3.Zero, 0, string.Empty);
                    MissionCache[missionId] = info;
                    return info;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, $"Failed to dynamically resolve mission #{missionId} from Lumina.");
        }

        // Safe fallback
        var fallback = new MissionInfo(
            missionId,
            name,
            18,
            100,
            PondBotanifish,
            FaceBotanifish,
            48083,
            string.Empty
        );
        MissionCache[missionId] = fallback;
        return fallback;
    }

    public unsafe bool IsInCosmicExploration
    {
        get
        {
            var mgr = WKSManager.Instance();
            return mgr != null && mgr->IsLoaded && mgr->TerritoryId != 0;
        }
    }

    public unsafe ushort CurrentTerritoryId
    {
        get
        {
            var mgr = WKSManager.Instance();
            if (mgr != null && mgr->IsLoaded && mgr->TerritoryId != 0)
                return mgr->TerritoryId;
            return (ushort)Plugin.ClientState.TerritoryType;
        }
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

            // 2. Native WKSManager rank check (Bronze=1, Silver=2, Gold=3)
            var currentRank = (int)mgr->State.CurrentMission.Rank;
            if (Plugin.Config.RequireGoldRating)
            {
                if (currentRank >= 3) return true; // Gold
            }
            else
            {
                if (currentRank >= 2) return true; // Silver or higher
            }

            // 3. Direct Lumina WKSMissionUnit Silver/Gold requirements (fast & independent of UI addon)
            var sheet = Plugin.Data?.GetExcelSheet<Lumina.Excel.Sheets.WKSMissionUnit>();
            if (sheet != null && sheet.TryGetRow(curId, out var row))
            {
                if (Plugin.Config.RequireGoldRating && row.GoldStarRequirement > 0)
                    return curScore >= row.GoldStarRequirement;
                if (row.SilverStarRequirement > 0)
                    return curScore >= row.SilverStarRequirement;
            }

            // 4. Fallback: Bronze rank or addon requirements
            if (!Plugin.Config.RequireGoldRating && currentRank >= 1)
                return true;

            var (silver, gold, _) = GetMissionRequirementsFromAddon();
            if (silver > 0)
            {
                if (Plugin.Config.RequireGoldRating && gold > 0)
                    return curScore >= gold;
                return curScore >= silver;
            }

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

    public static ushort GetRecipeForMission(ushort missionId, byte job = 0)
    {
        try
        {
            var sheet = Plugin.Data?.GetExcelSheet<Lumina.Excel.Sheets.WKSMissionUnit>();
            if (sheet != null && sheet.TryGetRow(missionId, out var row))
            {
                if (row.WKSMissionRecipe.IsValid)
                {
                    var recVal = row.WKSMissionRecipe.Value;
                    int jobIdx = (job >= 8 && job <= 15) ? (job - 8) : -1;
                    if (jobIdx >= 0 && jobIdx < recVal.Recipe.Count && recVal.Recipe[jobIdx].IsValid)
                    {
                        var target = recVal.Recipe[jobIdx];
                        if (target.RowId != 0) return (ushort)target.RowId;
                    }

                    foreach (var r in recVal.Recipe)
                    {
                        if (r.IsValid && r.RowId != 0)
                        {
                            return (ushort)r.RowId;
                        }
                    }
                }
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
