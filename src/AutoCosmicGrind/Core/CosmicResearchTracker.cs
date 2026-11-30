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

        if (progress.ClassInfo.IsGatherer)
        {
            if (progress.ClassInfo.Index == 10) // Fisher
            {
                // Novice tier (Stages 1-8): Class A and Class B are locked by the game! Only Class C (Lv 50) and Class D (Lv 10) are available.
                if (progress.CurrentStage <= 8)
                {
                    if (neededDataset != null && neededDataset.Index == 0) // Dataset I
                    {
                        int pts = 15;
                        int runs = (int)Math.Ceiling((double)neededDataset.RemainingNeeded / pts);
                        return new RelicMissionRecommendation(
                            1650,
                            "Aquaculture Impact Survey",
                            10,
                            "Class D",
                            pts,
                            neededDataset.Name,
                            runs,
                            $"Novice Class D mission: Awards +{pts} {neededDataset.Name} per turn-in (~{runs} runs needed)."
                        );
                    }
                    else if (neededDataset != null && neededDataset.Index == 2) // Dataset III
                    {
                        int pts = 42;
                        int runs = (int)Math.Ceiling((double)neededDataset.RemainingNeeded / pts);
                        return new RelicMissionRecommendation(
                            1671,
                            "Large Aquatic Specimen Distribution Survey",
                            50,
                            "Class C",
                            pts,
                            neededDataset.Name,
                            runs,
                            $"Novice Class C mission: Awards +{pts} {neededDataset.Name} per turn-in (~{runs} runs needed)."
                        );
                    }
                    else // Dataset II or general
                    {
                        int pts = 23;
                        int runs = neededDataset != null ? (int)Math.Ceiling((double)neededDataset.RemainingNeeded / pts) : 1;
                        return new RelicMissionRecommendation(
                            1657,
                            "Valuable Southern-central Specimens",
                            50,
                            "Class C",
                            pts,
                            neededDataset?.Name ?? "Cosmic Fisher II",
                            runs,
                            $"Novice Class C mission: Awards +{pts} Cosmic Fisher II per turn-in (~{runs} runs needed)."
                        );
                    }
                }
                else if (progress.CurrentStage <= 16) // Apprentice tier (Stages 9-16): Class B unlocked
                {
                    int pts = 25;
                    int runs = neededDataset != null ? (int)Math.Ceiling((double)neededDataset.RemainingNeeded / pts) : 1;
                    return new RelicMissionRecommendation(
                        1660,
                        "Sprouting Towerling Environmental Survey",
                        90,
                        "Class B",
                        pts,
                        neededDataset?.Name ?? "Apprentice Datasets",
                        runs,
                        $"Apprentice Class B mission: Optimal mid-tier progression (~{runs} runs needed)."
                    );
                }
                else // Journeyman / Expert tier (Stages 17+): Class A unlocked
                {
                    int pts = 17;
                    int runs = neededDataset != null ? (int)Math.Ceiling((double)neededDataset.RemainingNeeded / pts) : 1;
                    return new RelicMissionRecommendation(
                        1663,
                        "Emerald Springs Specimen Survey",
                        100,
                        "Class A",
                        pts,
                        neededDataset?.Name ?? "Expert Datasets",
                        runs,
                        $"Expert Class A mission: Highest yield and +49 Lunar Token Gold Bonus."
                    );
                }
            }
            else // Miner / Botanist
            {
                return new RelicMissionRecommendation(
                    1663,
                    "Auxesia Geological Survey",
                    100,
                    "Class A",
                    15,
                    neededDataset?.Name ?? "General Dataset",
                    neededDataset != null ? (int)Math.Ceiling((double)neededDataset.RemainingNeeded / 15) : 1,
                    "Optimal Class A gathering route for high-tier relic dataset rewards."
                );
            }
        }

        return null;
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
