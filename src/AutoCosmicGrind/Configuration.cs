using Dalamud.Configuration;
using System;
using System.Numerics;

namespace AutoCosmicGrind;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // Master automation switch
    public bool IsRunning { get; set; } = false;

    // Tribal-Style Autonomous Loop
    public bool ContinuousLoop { get; set; } = true;
    public bool AutoAcceptMissions { get; set; } = true;
    public bool AutoTurnInMission { get; set; } = true;
    public bool ReturnToBaseAfterTurnIn { get; set; } = false; // Stay in field; only return to base if cosmic research is capped
    public bool RequireGoldRating { get; set; } = false; // If true, wait for Gold Star before reporting; if false, report as soon as Silver Star is achieved
    public int MaxMissionsToRun { get; set; } = 0; // 0 = unlimited
    public bool EnableTimeLimit { get; set; } = false; // Duration limit switch
    public int ExecutionDurationMinutes { get; set; } = 60; // How long to run in minutes
    public bool FinishCurrentMissionBeforeStop { get; set; } = true; // Complete current mission before terminating
    public int TargetScorePerMission { get; set; } = 1;

    // Mission Tier Priorities
    public bool PriorityClassA { get; set; } = true; // Lv 100
    public bool PriorityClassB { get; set; } = true; // Lv 90
    public bool PriorityClassC { get; set; } = false; // Lv 50
    public bool PriorityClassD { get; set; } = false; // Lv 10

    // Gathering & Pathfinding Parameters
    public string TargetItemFilter { get; set; } = string.Empty;
    public int MinGpForYield { get; set; } = 400;
    public bool UseYieldSkills { get; set; } = true;
    public bool UseBoonSkills { get; set; } = true;
    public bool AutoFly { get; set; } = false; // Flight is not available in Cosmic Exploration / Stellar Missions
    public bool UseStellarReturn { get; set; } = true; // Use Duty Action 1 to fast-travel back to base hub
    public bool UseStellarSprint { get; set; } = true; // Use Duty Action 2 for continuous sprint on foot
    public float NodeSearchRadius { get; set; } = 150f;
    public bool AutoCordials { get; set; } = false;
    public bool AutoRepair { get; set; } = true;
    public bool AutoExtractMateria { get; set; } = true;
    public bool StopOnInventoryFull { get; set; } = true;

    // AutoHook / Fisher Integration
    public bool EnableAutoHookIntegration { get; set; } = true;
    public bool AutoFishMode { get; set; } = true;
    public string AutoHookCustomPreset { get; set; } = "Cosmic Exploration";
    public bool OpenAutoHookUiOnStart { get; set; } = true;

    // Cosmic Research & Relic Tool Progression
    public int SelectedResearchClass { get; set; } = 10; // Default: 10 (Fisher)
    public bool AutoMatchCurrentJob { get; set; } = true;
    public bool FocusRelicLeveling { get; set; } = true;
    public bool AutoSelectBestRelicMission { get; set; } = true;

    // Planetary Mecha-Ops Handling
    public Core.MechaOpHandling MechaOpBehavior { get; set; } = Core.MechaOpHandling.AutoAccept;
    public bool PauseGrindDuringMechaOp { get; set; } = false;

    // Telemetry / Session Stats
    public int TotalNodesGathered { get; set; } = 0;
    public int TotalItemsGathered { get; set; } = 0;
    public int TotalMissionsCompleted { get; set; } = 0;

    // UI
    public bool IsCompact { get; set; } = false; // Default to full expanded dashboard
    public int SelectedPage { get; set; } = 0;
    public Vector4 AccentColor { get; set; } = new(0.84f, 0.48f, 0.24f, 1.0f); // Onion Knight Ember
    public float UiScale { get; set; } = 1.0f;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);

    public static Configuration Load()
    {
        return Plugin.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
    }
}
