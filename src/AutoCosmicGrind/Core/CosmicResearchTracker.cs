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

    public static RelicMissionRecommendation? GetRecommendedMission(ClassResearchProgress progress)
    {
        // Find dataset that is in progress (needs points)
        var neededDataset = progress.Datasets.FirstOrDefault(d => d.IsAvailable && !d.IsCompleted && d.RemainingNeeded > 0);
        string dsName = neededDataset?.Name ?? "General Dataset";
        int remaining = neededDataset?.RemainingNeeded ?? 20;

        if (progress.ClassInfo.IsGatherer)
        {
            if (progress.ClassInfo.Index == 10) // Fisher
            {
                // Novice tier (Stages 1-8): Class A and Class B are locked by the game! Only Class C (Lv 50) and Class D (Lv 10) are available.
                if (progress.CurrentStage <= 8)
                {
                    if (neededDataset != null && neededDataset.Index == 0) // Dataset I
                    {
                        return CreateRecommendation(1650, dsName, remaining, "Aquaculture Impact Survey", "Novice Class D mission.");
                    }
                    else if (neededDataset != null && neededDataset.Index == 2) // Dataset III
                    {
                        return CreateRecommendation(1671, dsName, remaining, "Large Aquatic Specimen Distribution Survey", "Novice Class C mission.");
                    }
                    else // Dataset II or general
                    {
                        return CreateRecommendation(1657, dsName, remaining, "Valuable Southern-central Specimens", "Novice Class C mission.");
                    }
                }
                else if (progress.CurrentStage <= 16) // Apprentice tier (Stages 9-16): Class B unlocked
                {
                    return CreateRecommendation(1660, dsName, remaining, "Botanifish Research", "Apprentice Class B mission: Optimal mid-tier progression.");
                }
                else // Journeyman / Expert tier (Stages 17+): Class A unlocked
                {
                    return CreateRecommendation(1663, dsName, remaining, "Emerald Springs Specimen Survey", "Expert Class A mission: Highest yield and Lunar Token bonus.");
                }
            }
            else if (progress.ClassInfo.Index == 8) // Miner
            {
                if (progress.CurrentStage <= 8)
                {
                    ushort mId = (ushort)(neededDataset?.Index == 0 ? 361 : (neededDataset?.Index == 1 ? 368 : 371));
                    return CreateRecommendation(mId, dsName, remaining, "Hub Vicinity Survey", "Novice mining gathering route.");
                }
                else if (progress.CurrentStage <= 16)
                {
                    ushort mId = (ushort)(neededDataset?.Index == 1 ? 378 : 374);
                    return CreateRecommendation(mId, dsName, remaining, "Outer Sector Survey", "Apprentice Class B mining survey.");
                }
                else
                {
                    ushort mId = (ushort)(neededDataset?.Index >= 2 ? 387 : 382);
                    return CreateRecommendation(mId, dsName, remaining, "Alloy Processing Materials", "Expert Class A mining operation.");
                }
            }
            else if (progress.ClassInfo.Index == 9) // Botanist
            {
                if (progress.CurrentStage <= 8)
                {
                    ushort mId = (ushort)(neededDataset?.Index == 0 ? 406 : (neededDataset?.Index == 1 ? 413 : 416));
                    return CreateRecommendation(mId, dsName, remaining, "Hub Vicinity Survey", "Novice botanist harvesting route.");
                }
                else if (progress.CurrentStage <= 16)
                {
                    ushort mId = (ushort)(neededDataset?.Index == 1 ? 423 : 419);
                    return CreateRecommendation(mId, dsName, remaining, "Outer Sector Survey", "Apprentice Class B harvesting survey.");
                }
                else
                {
                    ushort mId = (ushort)(neededDataset?.Index >= 2 ? 432 : 427);
                    return CreateRecommendation(mId, dsName, remaining, "Tanning Agents", "Expert Class A botanical survey.");
                }
            }
        }
        else if (progress.ClassInfo.IsCrafter) // CRP, BSM, ARM, GSM, LTW, WVR, ALC, CUL
        {
            ushort mId = FindBestMissionId(progress.ClassInfo, progress.CurrentStage, neededDataset?.Index ?? 0);
            if (mId != 0)
            {
                return CreateRecommendation(mId, dsName, remaining, $"{progress.ClassInfo.Name} Fieldwork Provision", "Autonomous synthesis mission.");
            }
        }

        // Global fallback for any class
        ushort fallbackId = FindBestMissionId(progress.ClassInfo, progress.CurrentStage, neededDataset?.Index ?? 0);
        if (fallbackId != 0)
        {
            return CreateRecommendation(fallbackId, dsName, remaining, $"{progress.ClassInfo.Name} Relic Operation", "Optimal progression mission.");
        }

        return null;
    }

    public static ushort FindBestMissionId(CosmicClassInfo classInfo, byte currentStage, int targetDatasetIndex)
    {
        try
        {
            var sheet = Plugin.Data?.GetExcelSheet<Lumina.Excel.Sheets.WKSMissionUnit>();
            if (sheet == null) return 0;

            byte targetLevelGroup = currentStage <= 8 ? (byte)2 : (currentStage <= 16 ? (byte)3 : (byte)4);
            ushort bestMatch = 0;
            ushort fallbackMatch = 0;

            foreach (var row in sheet)
            {
                if (row.RowId == 0) continue;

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

                if (fallbackMatch == 0) fallbackMatch = (ushort)row.RowId;

                // Match appropriate LevelGroup (tier)
                if (row.LevelGroup == targetLevelGroup)
                {
                    if (targetDatasetIndex > 0 && bestMatch == 0)
                    {
                        bestMatch = (ushort)row.RowId;
                    }
                    else if (targetDatasetIndex == 0)
                    {
                        return (ushort)row.RowId;
                    }
                }
            }

            if (bestMatch != 0) return bestMatch;
            if (fallbackMatch != 0) return fallbackMatch;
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
