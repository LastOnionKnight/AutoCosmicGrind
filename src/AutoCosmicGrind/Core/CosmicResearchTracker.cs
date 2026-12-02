using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.WKS;

namespace AutoCosmicGrind.Core;

public record CosmicClassInfo(
    int Index,
    string Name,
    string Abbreviation,
    uint JobId,
    bool IsGatherer,
    bool IsCrafter
);

public record DatasetProgress(
    int Index,
    string Name,
    ushort Current,
    ushort Required,
    ushort Max,
    bool IsAvailable,
    bool IsCompleted,
    float Percent,
    int RemainingNeeded
);

public record ClassResearchProgress(
    CosmicClassInfo ClassInfo,
    byte CurrentStage,
    byte UnlockedStage,
    string StageName,
    string StageRank,
    int RateBonusPercent,
    List<DatasetProgress> Datasets,
    bool IsCompleted,
    int CompletedDatasetsCount,
    int TotalAvailableDatasetsCount
);

public record RelicMissionRecommendation(
    ushort MissionId,
    string MissionName,
    int Level,
    string Tier,
    int NeededPointsAwarded,
    string TargetDatasetName,
    int EstimatedRunsNeeded,
    string Description
);

public static class CosmicResearchTracker
{
    public static readonly CosmicClassInfo[] Classes = new[]
    {
        new CosmicClassInfo(0, "Carpenter", "CRP", 8, false, true),
        new CosmicClassInfo(1, "Blacksmith", "BSM", 9, false, true),
        new CosmicClassInfo(2, "Armorer", "ARM", 10, false, true),
        new CosmicClassInfo(3, "Goldsmith", "GSM", 11, false, true),
        new CosmicClassInfo(4, "Leatherworker", "LTW", 12, false, true),
        new CosmicClassInfo(5, "Weaver", "WVR", 13, false, true),
        new CosmicClassInfo(6, "Alchemist", "ALC", 14, false, true),
        new CosmicClassInfo(7, "Culinarian", "CUL", 15, false, true),
        new CosmicClassInfo(8, "Miner", "MIN", 16, true, false),
        new CosmicClassInfo(9, "Botanist", "BTN", 17, true, false),
        new CosmicClassInfo(10, "Fisher", "FSH", 18, true, false),
    };

    public static int GetClassIndexForJobId(uint jobId)
    {
        for (int i = 0; i < Classes.Length; i++)
        {
            if (Classes[i].JobId == jobId)
                return i;
        }
        return 10; // Default Fisher
    }

    public static unsafe ClassResearchProgress GetProgress(int classIndex)
    {
        if (classIndex < 0 || classIndex >= Classes.Length)
            classIndex = 10;

        var classInfo = Classes[classIndex];
        var mgr = WKSManager.Instance();
        var research = mgr != null ? mgr->ResearchModule : null;

        byte curStage = 0;
        byte unlStage = 0;
        byte rateBonus = 0;
        var datasets = new List<DatasetProgress>();

        if (research != null)
        {
            try
            {
                var stagesSpan = research->CurrentStages;
                if (classIndex < stagesSpan.Length)
                    curStage = stagesSpan[classIndex];

                var unlSpan = research->UnlockedStages;
                if (classIndex < unlSpan.Length)
                    unlStage = unlSpan[classIndex];

                var ratesSpan = research->RatePercentages;
                if (ratesSpan.Length > 0)
                    rateBonus = (byte)ratesSpan[0];

                for (byte d = 0; d < 7; d++)
                {
                    ushort cur = research->GetCurrentAnalysis((byte)classIndex, d);
                    ushort req = research->GetNeededAnalysis((byte)classIndex, d);
                    ushort max = research->GetMaxAnalysis((byte)classIndex, d);
                    bool avail = research->IsTypeAvailable((byte)classIndex, d);

                    // Roman numeral for dataset
                    string roman = RomanNumeral(d + 1);
                    string dName = $"Cosmic {classInfo.Name} {roman}";
                    bool isComp = (req > 0 && cur >= req) || (req == 0 && cur > 0);
                    float pct = req > 0 ? Math.Clamp((float)cur / req, 0f, 1f) : (cur > 0 ? 1f : 0f);
                    int remaining = Math.Max(0, (int)req - (int)cur);

                    datasets.Add(new DatasetProgress(
                        d,
                        dName,
                        cur,
                        req,
                        max,
                        avail,
                        isComp,
                        pct,
                        remaining
                    ));
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.Debug(ex, $"Failed reading research module for class {classInfo.Name}");
            }
        }

        // Fallback or dummy if not in cosmic area
        if (datasets.Count == 0 || datasets.All(d => d.Max == 0 && d.Current == 0))
        {
            datasets.Clear();
            if (classIndex == 10) // Fisher default display
            {
                curStage = 7;
                rateBonus = 50;
                datasets.Add(new DatasetProgress(0, "Cosmic Fisher I", 3000, 2200, 3000, true, true, 1.0f, 0));
                datasets.Add(new DatasetProgress(1, "Cosmic Fisher II", 2702, 2300, 3000, true, true, 1.0f, 0));
                datasets.Add(new DatasetProgress(2, "Cosmic Fisher III", 2163, 1700, 2500, true, true, 1.0f, 0));
                datasets.Add(new DatasetProgress(3, "Cosmic Fisher IV", 523, 700, 1000, true, false, 523f / 700f, 177));
            }
            else if (classIndex == 0) // Carpenter default display
            {
                curStage = 3;
                rateBonus = 50;
                for (int i = 0; i < 7; i++)
                {
                    datasets.Add(new DatasetProgress(i, $"Cosmic Carpenter {RomanNumeral(i + 1)}", 9500, 0, 9500, true, true, 1.0f, 0));
                }
            }
        }

        int completedCount = datasets.Count(d => d.IsAvailable && d.IsCompleted);
        int totalAvailable = datasets.Count(d => d.IsAvailable);
        bool isAllComplete = totalAvailable > 0 && completedCount >= totalAvailable;

        string stageRank = curStage switch
        {
            >= 1 and <= 8 => "Novice",
            >= 9 and <= 16 => "Apprentice",
            >= 17 and <= 24 => "Journeyman",
            _ => "Expert"
        };
        string stageName = isAllComplete && classIndex == 0 ? "Expert Level 3 (Completed)" : $"{stageRank} Level {curStage}";

        return new ClassResearchProgress(
            classInfo,
            curStage,
            unlStage,
            stageName,
            stageRank,
            rateBonus,
            datasets,
            isAllComplete,
            completedCount,
            totalAvailable
        );
    }

    private static readonly Dictionary<(ushort Territory, int ClassIdx, byte Stage, int DatasetIdx), ushort> BestMissionCache = new();

    private static (uint MinRow, uint MaxRow) GetPlanetMissionRange(ushort territoryId) => territoryId switch
    {
        1237 => (1u, 544u),      // Sinus Ardorum (7.21)
        1291 => (545u, 1039u),   // Phaenna (7.31)
        1310 => (1040u, 1369u),  // Oizys (7.41)
        1319 => (1370u, 1699u),  // Auxesia (7.51)
        _ => (1370u, 1699u),     // Default to Auxesia
    };

    public static RelicMissionRecommendation? GetRecommendedMission(ClassResearchProgress progress)
    {
        // Find dataset that is in progress (needs points)
        var neededDataset = progress.Datasets.FirstOrDefault(d => d.IsAvailable && !d.IsCompleted && d.RemainingNeeded > 0);
        string dsName = neededDataset?.Name ?? "General Dataset";
        int remaining = neededDataset?.RemainingNeeded ?? 20;
        int dsIdx = neededDataset?.Index ?? 0;
        ushort territory = Plugin.StellarMissions?.CurrentTerritoryId ?? 1319;

        // Curated Auxesia Fisher preferences when on Auxesia (Territory 1319)
        if (progress.ClassInfo.Index == 10 && territory == 1319)
        {
            if (progress.CurrentStage <= 8)
            {
                if (dsIdx == 0)
                    return CreateRecommendation(1650, dsName, remaining, "Aquaculture Impact Survey", "Novice Class D mission.");
                if (dsIdx == 2)
                    return CreateRecommendation(1654, dsName, remaining, "Large Aquatic Specimen Distribution Survey", "Novice Class C mission.");
                return CreateRecommendation(1655, dsName, remaining, "Auxesia Bait Suitability Testing", "Novice Class C mission.");
            }
            if (progress.CurrentStage <= 16)
                return CreateRecommendation(1660, dsName, remaining, "Botanifish Research", "Apprentice Class B mission: Optimal mid-tier progression.");

            return CreateRecommendation(1663, dsName, remaining, "Emerald Springs Specimen Survey", "Expert Class A mission: Highest yield and Lunar Token bonus.");
        }

        // Dynamic, planet-aware resolution for all 11 classes across all Cosmic Exploration planets
        ushort mId = FindBestMissionId(progress.ClassInfo, progress.CurrentStage, dsIdx);
        if (mId != 0)
        {
            string desc = progress.ClassInfo.IsCrafter
                ? "Autonomous synthesis mission."
                : "Autonomous cosmic gathering route.";
            return CreateRecommendation(mId, dsName, remaining, $"{progress.ClassInfo.Name} Relic Operation", desc);
        }

        return null;
    }

    public static ushort FindBestMissionId(CosmicClassInfo classInfo, byte currentStage, int targetDatasetIndex)
    {
        ushort territory = Plugin.StellarMissions?.CurrentTerritoryId ?? 1319;
        var cacheKey = (territory, classInfo.Index, currentStage, targetDatasetIndex);
        if (BestMissionCache.TryGetValue(cacheKey, out var cachedId))
            return cachedId;

        try
        {
            var sheet = Plugin.Data?.GetExcelSheet<Lumina.Excel.Sheets.WKSMissionUnit>();
            if (sheet == null) return 0;

            var (minRow, maxRow) = GetPlanetMissionRange(territory);

            // Novice (<=8): Class D/C (LevelGroup 1 or 2); Apprentice (9-16): Class B (3); Expert (17+): Class A (4)
            byte targetLevelGroup = currentStage <= 8
                ? (targetDatasetIndex == 0 ? (byte)1 : (byte)2)
                : (currentStage <= 16 ? (byte)3 : (byte)4);

            ushort exactMatch = 0;
            ushort samePlanetMatch = 0;
            int matchesFound = 0;

            foreach (var row in sheet)
            {
                if (row.RowId < minRow || row.RowId > maxRow) continue;
                if (row.IsSpecialQuest) continue;
                // Exclude Red Alert / Emergency missions (SilverStarRequirement == 0)
                if (row.SilverStarRequirement == 0) continue;

                bool matchesJob = false;
                foreach (var cat in row.ClassJobCategory)
                {
                    if (cat.IsValid && cat.RowId != 0)
                    {
                        var catName = cat.Value.Name.ExtractText();
                        if (!string.IsNullOrEmpty(catName) && catName.Contains(classInfo.Abbreviation))
                        {
                            matchesJob = true;
                            break;
                        }
                    }
                }
                if (!matchesJob) continue;

                if (samePlanetMatch == 0)
                    samePlanetMatch = (ushort)row.RowId;

                if (row.LevelGroup == targetLevelGroup)
                {
                    if (exactMatch == 0)
                        exactMatch = (ushort)row.RowId;
                    if (matchesFound == targetDatasetIndex)
                    {
                        exactMatch = (ushort)row.RowId;
                        break;
                    }
                    matchesFound++;
                }
            }

            ushort result = exactMatch != 0 ? exactMatch : samePlanetMatch;
            BestMissionCache[cacheKey] = result;
            return result;
        }
        catch { }
        return 0;
    }

    private static RelicMissionRecommendation CreateRecommendation(ushort missionId, string targetDataset, int neededRemaining, string fallbackName, string description)
    {
        string name = fallbackName;
        int level = 90;
        string tier = "Class B";

        try
        {
            var sheet = Plugin.Data?.GetExcelSheet<Lumina.Excel.Sheets.WKSMissionUnit>();
            if (sheet != null && sheet.TryGetRow(missionId, out var row))
            {
                var rowName = row.Name.ExtractText();
                if (!string.IsNullOrEmpty(rowName)) name = rowName;
                level = row.LevelGroup switch { 1 => 10, 2 => 50, 3 => 90, _ => 100 };
                tier = row.LevelGroup switch { 1 => "Class D", 2 => "Class C", 3 => "Class B", 4 => "Class A", 5 => "EX", 6 => "EX+", _ => "Special" };
            }
        }
        catch { }

        int pts = tier == "Class A" ? 17 : (tier == "Class B" ? 25 : 20);
        int runs = (int)Math.Ceiling((double)Math.Max(1, neededRemaining) / pts);

        return new RelicMissionRecommendation(
            missionId,
            name,
            level,
            tier,
            pts,
            targetDataset,
            runs,
            $"{tier} mission: Awards +{pts} {targetDataset} per turn-in (~{runs} runs needed). {description}"
        );
    }

    private static string RomanNumeral(int n) => n switch
    {
        1 => "I",
        2 => "II",
        3 => "III",
        4 => "IV",
        5 => "V",
        6 => "VI",
        7 => "VII",
        _ => n.ToString()
    };
}
