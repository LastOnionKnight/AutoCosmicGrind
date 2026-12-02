using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using System;
using System.Numerics;

namespace AutoCosmicGrind.Core;

public enum BotState
{
    Disabled,
    Idle,
    Scanning,
    Mounting,
    Navigating,
    Interacting,
    Gathering,
    Crafting,
    TurningIn,
    ReturningToBase,
    DebriefingResearch,
    PostGatherDelay
}

public class GatheringStateMachine
{
    public BotState CurrentState { get; private set; } = BotState.Disabled;
    public string StatusMessage { get; private set; } = "Ready";

    public GatheringNodeTracker Tracker { get; } = new();
    public GatheringAddonHandler AddonHandler { get; } = new();

    private readonly MoveStallTracker stallTracker = new();
    private IGameObject? currentTargetNode;
    private Vector3 currentDestination = Vector3.Zero;
    private bool isNavigatingToFishingSpot = false;
    private DateTime stateEnteredTime = DateTime.UtcNow;
    private Vector3 lastNavPosition = Vector3.Zero;
    private DateTime lastNavProgressTime = DateTime.UtcNow;
    private int interactionAttempts = 0;
    private uint lastTurnedInMission = 0;
    private bool hasReportedCurrentMission = false;
    private DateTime reportMissionTime = DateTime.MinValue;
    private DateTime turningInStepTime = DateTime.UtcNow;
    private DateTime lastMissionInitiateAttemptTime = DateTime.MinValue;
    private bool wasFishing = false;
    private DateTime lastAutoHookTriggerTime = DateTime.MinValue;
    private DateTime lastMoveInitiateTime = DateTime.MinValue;
    private DateTime lastDismountTime = DateTime.MinValue;
    private bool stellarReturnAttempted = false;
    private DateTime stellarReturnTime = DateTime.MinValue;
    private DateTime lastStellarSprintAttemptTime = DateTime.MinValue;
    private DateTime lastDebriefActionTime = DateTime.MinValue;
    private DateTime sessionStartTime = DateTime.UtcNow;
    private int sessionMissionsBaseline = 0;

    public DateTime SessionStartTime => sessionStartTime;
    public int SessionMissionsCompleted => Math.Max(0, Plugin.Config.TotalMissionsCompleted - sessionMissionsBaseline);

    public IGameObject? CurrentTargetNode => currentTargetNode;

    public void Update()
    {
        if (!Plugin.Config.IsRunning)
        {
            if (CurrentState != BotState.Disabled)
            {
                TransitionTo(BotState.Disabled, "Stopped by user.");
                Plugin.Vnavmesh.Stop();
                Plugin.AutoHook.StopFishing();
            }
            return;
        }

        // Initialize session timer if transitioning from Disabled
        if (CurrentState == BotState.Disabled)
        {
            sessionStartTime = DateTime.UtcNow;
            sessionMissionsBaseline = Plugin.Config.TotalMissionsCompleted;
            TransitionTo(BotState.Scanning, "Starting cosmic survey loop...");
            return;
        }

        // Execution Duration / Time Limit Check
        if (Plugin.Config.EnableTimeLimit && Plugin.Config.ExecutionDurationMinutes > 0)
        {
            var elapsedMinutes = (DateTime.UtcNow - sessionStartTime).TotalMinutes;
            if (elapsedMinutes >= Plugin.Config.ExecutionDurationMinutes)
            {
                var activeId = Plugin.StellarMissions.ActiveMissionId;
                bool canStopNow = !Plugin.Config.FinishCurrentMissionBeforeStop || activeId == 0 || CurrentState == BotState.Scanning || CurrentState == BotState.Idle;
                if (canStopNow)
                {
                    Plugin.Config.IsRunning = false;
                    Plugin.Config.Save();
                    Plugin.Vnavmesh.Stop();
                    Plugin.AutoHook.StopFishing();
                    TransitionTo(BotState.Disabled, $"Session time limit reached ({Plugin.Config.ExecutionDurationMinutes} min). Stopped.");
                    Plugin.Chat.Print($"[Auto Cosmic Grind] Target execution duration reached ({Plugin.Config.ExecutionDurationMinutes} min). Automation stopped safely.");
                    return;
                }
            }
        }

        var player = Plugin.Objects.LocalPlayer;
        if (player == null)
        {
            TransitionTo(BotState.Idle, "Waiting for local player...");
            return;
        }

        // Zone transition and state safety checks
        if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas] ||
            Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.OccupiedInCutSceneEvent] ||
            Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.LoggingOut])
        {
            return;
        }

        // Cosmic Exploration zone check: pause safely if outside Cosmic Exploration
        if (!Plugin.StellarMissions.IsInCosmicExploration)
        {
            TransitionTo(BotState.Idle, "Enter a Cosmic Exploration zone to begin.");
            return;
        }

        // Job check: Crafters (8-15: CRP..CUL) or Gatherers (16-18: MIN, BTN, FSH)
        var jobId = player.ClassJob.RowId;
        if (jobId < 8 || jobId > 18)
        {
            TransitionTo(BotState.Idle, $"Equip a Crafter or Gatherer (Current Job ID: {jobId})");
            return;
        }

        // In combat or dead check
        if (player.CurrentHp == 0)
        {
            TransitionTo(BotState.Idle, "Player is incapacitated.");
            return;
        }

        // Mecha-Op Emergency check (only pause if user configured AutoAccept and pause is enabled)
        if (Plugin.Config.MechaOpBehavior == MechaOpHandling.AutoAccept &&
            Plugin.Config.PauseGrindDuringMechaOp && 
            Plugin.MechaOps.IsMechaOpActive)
        {
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing])
            {
                Plugin.AutoHook.StopFishing();
            }
            StatusMessage = $"⚔️ Planetary Mecha-Op in progress ({Plugin.MechaOps.EventProgress}%) - Defending & Gathering paused";
            return;
        }

        switch (CurrentState)
        {
            case BotState.Disabled:
                TransitionTo(BotState.Scanning, "Starting cosmic survey loop...");
                break;

            case BotState.Idle:
                TransitionTo(BotState.Scanning, "Scanning for cosmic objectives...");
                break;

            case BotState.Scanning:
                ProcessScanning(player.Position);
                break;

            case BotState.Mounting:
                ProcessMounting();
                break;

            case BotState.Navigating:
                ProcessNavigating(player.Position);
                break;

            case BotState.Interacting:
                ProcessInteracting();
                break;

            case BotState.Gathering:
                ProcessGathering();
                break;

            case BotState.Crafting:
                ProcessCrafting(player);
                break;

            case BotState.TurningIn:
                ProcessTurningIn();
                break;

            case BotState.ReturningToBase:
                ProcessReturningToBase(player.Position);
                break;

            case BotState.DebriefingResearch:
                ProcessDebriefingResearch(player);
                break;

            case BotState.PostGatherDelay:
                if ((DateTime.UtcNow - stateEnteredTime).TotalMilliseconds > 1200)
                {
                    TransitionTo(BotState.Scanning, "Scanning for next objective...");
                }
                break;
        }
    }

    private void ProcessScanning(Vector3 playerPos)
    {
        var player = Plugin.Objects.LocalPlayer;
        if (player == null) return;

        var activeId = Plugin.StellarMissions.ActiveMissionId;

        // 1. If an active Stellar Mission is accepted: path to objective immediately!
        if (activeId != 0)
        {
            // If mission is already complete, do not fish or path to spot!
            if (Plugin.StellarMissions.IsActiveMissionComplete)
            {
                Plugin.AutoHook.StopFishing();
                TransitionTo(BotState.TurningIn, "Mission objective already complete. Turning in...");
                return;
            }

            // If player is already actively fishing at any waters in the zone, transition straight to Gathering!
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing])
            {
                Plugin.Vnavmesh.Stop();
                TransitionTo(BotState.Gathering, $"Fishing: {Plugin.StellarMissions.ActiveMissionName}");
                return;
            }

            // Fisher Mission
            if (player.ClassJob.RowId == 18)
            {
                var mission = StellarMissionHandler.GetMissionInfo(activeId);
                float dist = Vector3.Distance(playerPos, mission.FishingSpot);
                bool nearPond = dist <= 4.5f;
                if (!nearPond)
                {
                    StartNavigation(mission.FishingSpot, isFishing: true, mission.Name);
                    return;
                }
                else
                {
                    // Already at fishing spot
                    Plugin.Vnavmesh.Stop();
                    if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                        Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
                    {
                        Dismount();
                        StatusMessage = "At fishing spot. Dismounting...";
                        return;
                    }

                    if ((DateTime.UtcNow - lastDismountTime).TotalMilliseconds < 900)
                    {
                        StatusMessage = "Settling at fishing shoreline...";
                        return;
                    }

                    Plugin.StellarMissions.FacePosition(mission.FacePosition);
                    Plugin.AutoHook.StartAutoHook(mission.Id, mission.Name, mission.RequiredBaitId, mission.AutoHookPreset);
                    TransitionTo(BotState.Gathering, $"Fishing: {mission.Name}");
                    return;
                }
            }
            else if (player.ClassJob.RowId == 16 || player.ClassJob.RowId == 17) // Miner (16) or Botanist (17)
            {
                var targetNode = Tracker.GetNextNode(playerPos, Plugin.Config.NodeSearchRadius, Plugin.Config.TargetItemFilter);
                if (targetNode != null)
                {
                    currentTargetNode = targetNode;
                    StartNavigation(targetNode.Position, isFishing: false, targetNode.Name.TextValue);
                    return;
                }
                else
                {
                    // No node visible in immediate render radius: path to the mission's target cluster!
                    var mission = StellarMissionHandler.GetMissionInfo(activeId);
                    if (mission.FishingSpot != Vector3.Zero)
                    {
                        float distToCluster = Vector3.Distance(playerPos, mission.FishingSpot);
                        if (distToCluster > 15.0f)
                        {
                            StartNavigation(mission.FishingSpot, isFishing: false, $"{mission.Name} (Node Cluster)");
                            return;
                        }
                    }
                }
            }
            else // Crafters (CRP 8, BSM 9, ARM 10, GSM 11, LTW 12, WVR 13, ALC 14, CUL 15)
            {
                var mission = StellarMissionHandler.GetMissionInfo(activeId);
                float distToBase = Vector3.Distance(playerPos, mission.FishingSpot);
                if (distToBase > 35.0f)
                {
                    StartNavigation(mission.FishingSpot, isFishing: false, $"{mission.Name} (Base Camp)");
                    return;
                }

                ushort recipeId = StellarMissionHandler.GetRecipeForMission(activeId, (byte)player.ClassJob.RowId);
                if (recipeId != 0)
                {
                    Plugin.Vnavmesh.Stop();
                    if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                        Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
                    {
                        Dismount();
                        StatusMessage = "Dismounting to craft...";
                        return;
                    }

                    LogManager.Mission($"Starting synthesis for Mission #{activeId} (Recipe #{recipeId}) via Artisan...");
                    Plugin.Artisan.CraftItem(recipeId, 1);
                    TransitionTo(BotState.Crafting, $"Synthesizing {Plugin.StellarMissions.ActiveMissionName} via Artisan...");
                    return;
                }
                else
                {
                    StatusMessage = $"Awaiting synthesis for {Plugin.StellarMissions.ActiveMissionName}...";
                }
            }
        }

        // 2. If no mission is active: check if cosmic research is capped or next mission should be accepted
        if (activeId == 0)
        {
            // If a mission was recently initiated (within 4 seconds), wait for it to activate in memory
            if ((DateTime.UtcNow - lastMissionInitiateAttemptTime).TotalSeconds < 4.0)
            {
                StatusMessage = "Stellar Mission initiating... waiting for activation.";
                return;
            }

            // Check if Cosmic Research analytical datasets are capped!
            int classIdx = CosmicResearchTracker.GetClassIndexForJobId(player.ClassJob.RowId);
            var researchProg = CosmicResearchTracker.GetProgress(classIdx);
            if (researchProg.IsCompleted)
            {
                TransitionTo(BotState.DebriefingResearch, "Cosmic Research capped! Proceeding to headquarters for debriefing...");
                return;
            }

            // Stay in the field! Auto-open or initiate recommended Stellar Mission in-place
            if (Plugin.Config.AutoAcceptMissions)
            {
                var now = DateTime.UtcNow;
                if ((now - lastMissionInitiateAttemptTime).TotalSeconds >= 3.0)
                {
                    if (Plugin.StellarMissions.IsWKSMissionAddonOpen)
                    {
                        int targetClassIdx = Plugin.Config.AutoSelectBestRelicMission 
                            ? Plugin.Config.SelectedResearchClass 
                            : CosmicResearchTracker.GetClassIndexForJobId(player.ClassJob.RowId);

                        var prog = CosmicResearchTracker.GetProgress(targetClassIdx);
                        if (player.ClassJob.RowId != prog.ClassInfo.JobId)
                        {
                            JobSwitcher.SwitchToJob((byte)prog.ClassInfo.JobId);
                        }

                        var rec = CosmicResearchTracker.GetRecommendedMission(prog);
                        ushort missionToStart = rec?.MissionId ?? CosmicResearchTracker.FindBestMissionId(prog.ClassInfo, prog.CurrentStage, 0);
                        if (missionToStart == 0) missionToStart = 1657; // Fallback only if no Lumina row matches
                        lastMissionInitiateAttemptTime = now;
                        LogManager.Mission($"Requesting initiation of Stellar Mission #{missionToStart}...");
                        Plugin.StellarMissions.InitiateMission(missionToStart);
                        StatusMessage = $"Initiating Stellar Mission #{missionToStart}...";
                        return;
                    }
                    else
                    {
                        lastMissionInitiateAttemptTime = now;
                        Plugin.StellarMissions.OpenMissionMenu();
                        StatusMessage = "Opening Stellar Mission menu...";
                        return;
                    }
                }
            }

            if (player.ClassJob.RowId == 18)
            {
                StatusMessage = "Fisher ready in field. Accept a Stellar Mission to begin.";
                return;
            }
        }

        // 4. Fallback for Miner / Botanist standard node loop
        var node = Tracker.GetNextNode(playerPos, Plugin.Config.NodeSearchRadius, Plugin.Config.TargetItemFilter);
        if (node == null)
        {
            StatusMessage = "No reachable cosmic nodes in range. Ready for mission.";
            return;
        }

        currentTargetNode = node;
        StartNavigation(node.Position, isFishing: false, node.Name.TextValue);
    }

    public unsafe bool TryMount()
    {
        if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
            Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
            return true;

        if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Casting] ||
            Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat] ||
            Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas] ||
            Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing])
            return false;

        Plugin.Vnavmesh.Stop();

        var am = FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance();
        if (am != null)
        {
            // GeneralAction 9 = Mount Roulette
            am->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction, 9);
        }
        Plugin.CommandManager.ProcessCommand("/gaction \"Mount Roulette\"");
        return true;
    }

    public unsafe void Dismount()
    {
        if (!Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] &&
            !Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
            return;

        Plugin.Vnavmesh.Stop();

        var now = DateTime.UtcNow;
        if ((now - lastDismountTime).TotalMilliseconds < 1200)
            return;

        lastDismountTime = now;

        var am = FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance();
        if (am != null)
        {
            // GeneralAction 23 = Dismount (does not toggle back onto mount)
            am->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction, 23);
        }
        else
        {
            Plugin.CommandManager.ProcessCommand("/dismount");
        }
    }

    public unsafe bool TryUseStellarReturn()
    {
        try
        {
            Plugin.Vnavmesh.Stop();
            var am = FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance();
            if (am != null)
            {
                // GeneralAction 26 = DutyAction1 (Stellar Return in Cosmic Exploration)
                am->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction, 26);
            }
            Plugin.CommandManager.ProcessCommand("/dutyaction 1");
            Plugin.CommandManager.ProcessCommand("/gaction \"Duty Action 1\"");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Failed to execute Stellar Return.");
            return false;
        }
    }

    public unsafe bool TryUseStellarSprint()
    {
        try
        {
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Casting] ||
                Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas])
                return false;

            var am = FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance();
            if (am != null)
            {
                // GeneralAction 27 = DutyAction2 (Stellar Sprint in Cosmic Exploration)
                am->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction, 27);
                am->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction, 4);
            }
            Plugin.CommandManager.ProcessCommand("/dutyaction 2");
            Plugin.CommandManager.ProcessCommand("/gaction \"Duty Action 2\"");
            Plugin.CommandManager.ProcessCommand("/gaction \"Sprint\"");
            return true;
        }
        catch { return false; }
    }

    private unsafe void StartNavigation(Vector3 destination, bool isFishing, string targetName)
    {
        var player = Plugin.Objects.LocalPlayer;
        if (player == null) return;

        // Immediately stop any existing pathfinding/navigation to prevent queue collision
        Plugin.Vnavmesh.Stop();
        stallTracker.Reset();

        currentDestination = destination;
        isNavigatingToFishingSpot = isFishing;
        lastNavPosition = player.Position;
        lastNavProgressTime = DateTime.UtcNow;
        lastMoveInitiateTime = DateTime.UtcNow;

        float dist = Vector3.Distance(player.Position, destination);

        // If destination is near base camp and player is far away, use Stellar Return!
        if (Plugin.Config.UseStellarReturn && AuxesiaAethernet.ShouldUseReturnToBase(player.Position, destination))
        {
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
            {
                Dismount();
            }
            LogManager.State($"[Navigating] Using Stellar Return (Duty Action 1) to fast-travel to base camp ({dist:F1}m away)...");
            TryUseStellarReturn();
            TransitionTo(BotState.ReturningToBase, $"Using Stellar Return to fast-travel to Base ({dist:F1}m)...");
            return;
        }

        // If far enough, mount up for faster ground travel (flight is disabled in Cosmic Exploration)
        if (dist > 25.0f && !Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
        {
            if (TryMount())
            {
                TransitionTo(BotState.Mounting, $"Mounting up to path to {targetName} ({dist:F1}m)...");
                return;
            }
        }

        // Move immediately if already mounted or close by (ALWAYS fly=false for ground navigation)
        Plugin.Log.Info($"[Auto Cosmic Grind] Moving to {targetName} ({destination.X:F1}, {destination.Y:F1}, {destination.Z:F1}), distance: {dist:F1}m (ground)");
        lastMoveInitiateTime = DateTime.UtcNow;
        float tolerance = isFishing ? 1.5f : 3.0f;
        if (Plugin.Vnavmesh.MoveCloseTo(destination, fly: false, tolerance: tolerance))
        {
            TransitionTo(BotState.Navigating, $"Pathing to {targetName} ({dist:F1}m)");
        }
        else
        {
            StatusMessage = $"Pathfinding failed for {targetName}.";
        }
    }

    private unsafe void ProcessMounting()
    {
        var player = Plugin.Objects.LocalPlayer;
        if (player == null) return;

        var now = DateTime.UtcNow;

        // Check if mounted
        if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
            Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
        {
            // If active mission is fisher, ensure destination is current mission's fishing spot!
            if (player.ClassJob.RowId == 18)
            {
                var curId = Plugin.StellarMissions.ActiveMissionId;
                if (curId != 0)
                {
                    var m = StellarMissionHandler.GetMissionInfo(curId);
                    currentDestination = m.FishingSpot;
                    isNavigatingToFishingSpot = true;
                }
            }

            stallTracker.Reset();
            float dist = Vector3.Distance(player.Position, currentDestination);
            Plugin.Log.Info($"[Auto Cosmic Grind] Mount confirmed! Initiating ground navigation to ({currentDestination.X:F1}, {currentDestination.Y:F1}, {currentDestination.Z:F1}) ({dist:F1}m)...");
            LogManager.State($"[Navigating] Pathing to destination ({dist:F1}m)");
            lastMoveInitiateTime = DateTime.UtcNow;
            Plugin.Vnavmesh.Stop();
            float tolerance = isNavigatingToFishingSpot ? 1.5f : 3.0f;
            Plugin.Vnavmesh.MoveCloseTo(currentDestination, fly: false, tolerance: tolerance);
            TransitionTo(BotState.Navigating, $"Pathing to destination ({dist:F1}m)");
            return;
        }

        // If currently casting mount, wait
        if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Casting])
        {
            StatusMessage = "Mounting up...";
            return;
        }

        // Timeout check (3.5 seconds)
        if ((now - stateEnteredTime).TotalSeconds > 3.5)
        {
            Plugin.Log.Warning("[Auto Cosmic Grind] Mounting timed out or unavailable. Moving on foot...");
            float tolerance = isNavigatingToFishingSpot ? 1.5f : 3.0f;
            Plugin.Vnavmesh.MoveCloseTo(currentDestination, fly: false, tolerance: tolerance);
            TransitionTo(BotState.Navigating, "Pathing on foot...");
            return;
        }

        // If not casting and not mounted, try mounting again after brief pause
        if ((now - stateEnteredTime).TotalMilliseconds > 600)
        {
            TryMount();
        }
    }

    private unsafe void ProcessNavigating(Vector3 playerPos)
    {
        var player = Plugin.Objects.LocalPlayer;
        if (player == null) return;

        var now = DateTime.UtcNow;

        // If character is actively fishing, immediately switch to Gathering
        if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing])
        {
            var activeId = Plugin.StellarMissions.ActiveMissionId;
            if (activeId != 0 && !Plugin.StellarMissions.IsActiveMissionComplete)
            {
                Plugin.Vnavmesh.Stop();
                TransitionTo(BotState.Gathering, $"Fishing: {Plugin.StellarMissions.ActiveMissionName}");
                return;
            }
        }

        // DYNAMIC ACTIVE MISSION CHECK:
        // If Fisher has an active mission, verify we are pathing to that mission's spot!
        var curMissionId = Plugin.StellarMissions.ActiveMissionId;
        if (player.ClassJob.RowId == 18)
        {
            if (curMissionId != 0)
            {
                if (Plugin.StellarMissions.IsActiveMissionComplete)
                {
                    // Mission is complete! Report it immediately without running anywhere.
                    if (isNavigatingToFishingSpot)
                    {
                        Plugin.Log.Info("[Auto Cosmic Grind] Mission complete while pathing to spot. Stopping to report mission...");
                        Plugin.Vnavmesh.Stop();
                        TransitionTo(BotState.TurningIn, "Mission objective satisfied. Reporting mission...");
                        return;
                    }
                }
                else
                {
                    var mission = StellarMissionHandler.GetMissionInfo(curMissionId);
                    // If we were pathing elsewhere (e.g. to base or an old spot), reroute immediately!
                    if (!isNavigatingToFishingSpot || Vector3.Distance(currentDestination, mission.FishingSpot) > 5.0f)
                    {
                        Plugin.Log.Info($"[Auto Cosmic Grind] Active mission detected (#{curMissionId}: {mission.Name}). Rerouting to fishing waters ({mission.FishingSpot.X:F1}, {mission.FishingSpot.Y:F1}, {mission.FishingSpot.Z:F1})...");
                        StartNavigation(mission.FishingSpot, isFishing: true, mission.Name);
                        return;
                    }
                }
            }
            else if (isNavigatingToFishingSpot)
            {
                // We were navigating to a fishing spot but mission was turned in or cancelled
                Plugin.Vnavmesh.Stop();
                TransitionTo(BotState.Scanning, "No active mission. Rescanning...");
                return;
            }
        }

        // 1. Stellar Mission Fishing Hole Navigation
        if (isNavigatingToFishingSpot)
        {
            float dist = Vector3.Distance(playerPos, currentDestination);
            bool nearPond = dist <= 4.5f;
            if (nearPond)
            {
                Plugin.Vnavmesh.Stop();
                if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                    Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
                {
                    Dismount();
                    StatusMessage = "Arrived at fishing waters. Dismounting...";
                    return;
                }

                if ((now - lastDismountTime).TotalMilliseconds < 900)
                {
                    StatusMessage = "Settling at fishing shoreline...";
                    return;
                }

                var activeId = Plugin.StellarMissions.ActiveMissionId;
                if (activeId != 0)
                {
                    var mission = StellarMissionHandler.GetMissionInfo(activeId);
                    Plugin.StellarMissions.FacePosition(mission.FacePosition);
                    Plugin.AutoHook.StartAutoHook(mission.Id, mission.Name, mission.RequiredBaitId, mission.AutoHookPreset);
                    TransitionTo(BotState.Gathering, $"Arrived at {mission.Name}. Cast line via AutoHook!");
                }
                else
                {
                    TransitionTo(BotState.Scanning, "Arrived at destination. Rescanning...");
                }
                return;
            }

            // MoveStallTracker: Detect NavWedges and Idle stalls (AHG/ADT pattern)
            var stall = stallTracker.Check(playerPos, Plugin.Vnavmesh);
            if (stall == StallKind.NavWedge)
            {
                Plugin.Log.Warning("[Auto Cosmic Grind] MoveStallTracker detected NavWedge! Attempting jump recovery and repath...");
                Plugin.CommandManager.ProcessCommand("/gaction \"Jump\"");
                Plugin.Vnavmesh.MoveCloseTo(currentDestination, fly: false, tolerance: 1.5f);
            }
            else if (stall == StallKind.Idle && dist > 3.0f)
            {
                if ((now - lastMoveInitiateTime).TotalSeconds >= 2.0)
                {
                    Plugin.Log.Info($"[Auto Cosmic Grind] Path idle ({dist:F1}m remaining). Re-sending pathfind command...");
                    lastMoveInitiateTime = now;
                    Plugin.Vnavmesh.MoveCloseTo(currentDestination, fly: false, tolerance: 1.5f);
                }
            }

            // If pathing on foot, activate Stellar Sprint (Duty Action 2)
            if (!Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] && dist > 15.0f)
            {
                if ((now - lastStellarSprintAttemptTime).TotalSeconds > 10.0)
                {
                    lastStellarSprintAttemptTime = now;
                    TryUseStellarSprint();
                }
            }

            StatusMessage = $"Pathing to cosmic fishing waters: {dist:F1}m";
            return;
        }

        // 2. Base Counter / Coordinate Destination Navigation
        if (currentTargetNode == null)
        {
            // Early node detection for Miner/Botanist: if a node comes into range on the way to a cluster, divert to it!
            if (player.ClassJob.RowId == 16 || player.ClassJob.RowId == 17)
            {
                var earlyNode = Tracker.GetNextNode(playerPos, Plugin.Config.NodeSearchRadius, Plugin.Config.TargetItemFilter);
                if (earlyNode != null)
                {
                    Plugin.Vnavmesh.Stop();
                    currentTargetNode = earlyNode;
                    StartNavigation(earlyNode.Position, isFishing: false, earlyNode.Name.TextValue);
                    return;
                }
            }

            float dist = Vector3.Distance(playerPos, currentDestination);
            if (dist <= 6.5f)
            {
                Plugin.Vnavmesh.Stop();
                if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                    Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
                {
                    Dismount();
                    StatusMessage = "Arrived at destination. Dismounting...";
                    return;
                }

                if (Plugin.StellarMissions.IsActiveMissionComplete)
                {
                    TransitionTo(BotState.TurningIn, "Arrived at Mission Counter. Turning in mission...");
                }
                else
                {
                    TransitionTo(BotState.Scanning, "Arrived at destination. Rescanning...");
                }
                return;
            }

            // MoveStallTracker for base/cluster navigation
            var stall = stallTracker.Check(playerPos, Plugin.Vnavmesh);
            if (stall == StallKind.NavWedge)
            {
                Plugin.Log.Warning("[Auto Cosmic Grind] MoveStallTracker detected NavWedge! Attempting jump recovery...");
                Plugin.CommandManager.ProcessCommand("/gaction \"Jump\"");
                Plugin.Vnavmesh.MoveCloseTo(currentDestination, fly: false, tolerance: 3.0f);
            }
            else if (stall == StallKind.Idle && dist > 4.0f)
            {
                if ((now - lastMoveInitiateTime).TotalSeconds >= 2.0)
                {
                    lastMoveInitiateTime = now;
                    Plugin.Vnavmesh.MoveCloseTo(currentDestination, fly: false, tolerance: 3.0f);
                }
            }

            StatusMessage = $"Pathing to destination: {dist:F1}m remaining";
            return;
        }

        // 3. Standard Gathering Node Navigation (Miner / Botanist)
        if (!currentTargetNode.IsTargetable)
        {
            Plugin.Vnavmesh.Stop();
            TransitionTo(BotState.Scanning, "Target node vanished or untargetable. Rescanning...");
            return;
        }

        float nodeDist = Vector3.Distance(playerPos, currentTargetNode.Position);

        // Arrival condition
        if (nodeDist <= 3.2f)
        {
            Plugin.Vnavmesh.Stop();
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
            {
                Dismount();
                StatusMessage = "Arrived at node. Dismounting...";
                return;
            }

            interactionAttempts = 0;
            TransitionTo(BotState.Interacting, $"Arrived at {currentTargetNode.Name.TextValue}. Interacting...");
            return;
        }

        // Stuck detection
        var nowDate = DateTime.UtcNow;
        if (Vector3.Distance(playerPos, lastNavPosition) > 1.5f)
        {
            lastNavPosition = playerPos;
            lastNavProgressTime = nowDate;
        }
        else if ((nowDate - lastNavProgressTime).TotalSeconds > 12.0)
        {
            Plugin.Log.Warning($"[Auto Cosmic Grind] Stuck navigating to {currentTargetNode.Name.TextValue}. Blacklisting node.");
            Tracker.BlacklistNode(currentTargetNode.EntityId, 30.0);
            Plugin.Vnavmesh.Stop();
            TransitionTo(BotState.Scanning, "Stuck detected. Rerouting to next node...");
            return;
        }

        if (!Plugin.Vnavmesh.IsMoving && !Plugin.Vnavmesh.IsPathfinding && nodeDist > 3.5f)
        {
            if ((nowDate - lastMoveInitiateTime).TotalSeconds >= 3.0)
            {
                lastMoveInitiateTime = nowDate;
                Plugin.Vnavmesh.MoveTo(currentTargetNode.Position, fly: false);
            }
        }

        StatusMessage = $"Navigating: {nodeDist:F1}m remaining";
    }

    private unsafe void ProcessInteracting()
    {
        if (currentTargetNode == null || !currentTargetNode.IsTargetable)
        {
            TransitionTo(BotState.Scanning, "Target node lost before interaction. Rescanning...");
            return;
        }

        var player = Plugin.Objects.LocalPlayer;
        if (player != null && player.ClassJob.RowId == 18) // Fisher
        {
            if (Plugin.Config.EnableAutoHookIntegration)
            {
                var curId = Plugin.StellarMissions.ActiveMissionId;
                if (curId != 0)
                {
                    var m = StellarMissionHandler.GetMissionInfo(curId);
                    Plugin.AutoHook.StartAutoHook(curId, m.Name, m.RequiredBaitId, m.AutoHookPreset);
                }
                else
                {
                    Plugin.AutoHook.StartAutoHook(0);
                }
            }
        }

        // Check if gathering addon opened
        if (AddonHandler.IsAddonOpen())
        {
            AddonHandler.OnNodeOpened();
            TransitionTo(BotState.Gathering, "Gathering window opened. Initiating extraction...");
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - stateEnteredTime).TotalMilliseconds > 1000 && interactionAttempts < 3)
        {
            interactionAttempts++;
            stateEnteredTime = now;

            Plugin.Targets.Target = currentTargetNode;
            var targetSystem = TargetSystem.Instance();
            if (targetSystem != null)
            {
                targetSystem->InteractWithObject((GameObject*)currentTargetNode.Address, false);
            }
        }
        else if ((now - stateEnteredTime).TotalSeconds > 4.5)
        {
            Plugin.Log.Warning("[Auto Cosmic Grind] Interaction timed out without addon opening.");
            Tracker.BlacklistNode(currentTargetNode.EntityId, 20.0);
            TransitionTo(BotState.Scanning, "Interaction failed. Retrying next node...");
        }
    }

    private void ProcessGathering()
    {
        var player = Plugin.Objects.LocalPlayer;
        if (player != null && player.ClassJob.RowId == 18) // Fisher (FSH)
        {
            bool isFishing = Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing];
            bool isSpearfishing = AddonHandler.IsAddonOpen();

            // Detect fish catch transition (was fishing -> no longer fishing after rod tug)
            if (wasFishing && !isFishing && !isSpearfishing)
            {
                Plugin.StellarMissions.MissionCatchesThisRun++;
                Plugin.Config.TotalItemsGathered++;
                Plugin.Config.Save();
                LogManager.Mission($"Fish catch registered! Total for this mission: {Plugin.StellarMissions.MissionCatchesThisRun}/{Plugin.StellarMissions.RequiredCatchesForMission}");
            }
            wasFishing = isFishing;

            var activeId = Plugin.StellarMissions.ActiveMissionId;
            if (activeId != 0)
            {
                uint score = Plugin.StellarMissions.ActiveMissionScore;
                StatusMessage = $"{Plugin.StellarMissions.ActiveMissionName} (Score: {score})";

                // Mission complete condition: specimen caught or target score reached!
                if (Plugin.StellarMissions.IsActiveMissionComplete)
                {
                    Plugin.Log.Info($"[Auto Cosmic Grind] Mission complete criteria satisfied! Stopping AutoHook and turning in.");
                    LogManager.Mission("Mission complete criteria satisfied! Preparing turn-in sequence...");
                    Plugin.AutoHook.StopFishing();
                    TransitionTo(BotState.TurningIn, $"Survey complete! Submitting mission report...");
                    return;
                }

                if (!isFishing && !isSpearfishing && (DateTime.UtcNow - stateEnteredTime).TotalSeconds > 2.0)
                {
                    if ((DateTime.UtcNow - lastAutoHookTriggerTime).TotalSeconds >= 3.0)
                    {
                        lastAutoHookTriggerTime = DateTime.UtcNow;
                        var mission = StellarMissionHandler.GetMissionInfo(activeId);
                        Plugin.AutoHook.StartAutoHook(mission.Id, mission.Name, mission.RequiredBaitId, mission.AutoHookPreset);
                    }
                }
                return;
            }

            if (isFishing)
            {
                // No active mission! Stop rogue fishing immediately.
                Plugin.AutoHook.StopFishing();
                StatusMessage = "Stopping fishing: Stand by for next mission.";
                return;
            }

            if (isSpearfishing)
            {
                StatusMessage = "AutoHook AutoGig active: Spearfishing cosmic waters...";
                return;
            }

            TransitionTo(BotState.PostGatherDelay, "Catches recorded.");
            return;
        }

        // Miner (16) or Botanist (17)
        if (!AddonHandler.IsAddonOpen())
        {
            Plugin.Config.TotalNodesGathered++;
            Plugin.Config.Save();

            if (currentTargetNode != null)
            {
                Tracker.BlacklistNode(currentTargetNode.EntityId, 25.0);
            }

            // If active Stellar Mission was ongoing, only turn in once completion criteria are satisfied!
            var activeId = Plugin.StellarMissions.ActiveMissionId;
            if (activeId != 0 && Plugin.Config.AutoTurnInMission && Plugin.StellarMissions.IsActiveMissionComplete)
            {
                TransitionTo(BotState.TurningIn, "Mission criteria met. Reporting Stellar Mission...");
                return;
            }

            TransitionTo(BotState.PostGatherDelay, $"Node harvested. Total Nodes: {Plugin.Config.TotalNodesGathered}");
            return;
        }

        AddonHandler.ProcessGatheringCycle();
        StatusMessage = "Extracting cosmic materials...";
    }

    private void ProcessCrafting(IPlayerCharacter player)
    {
        // 1. If mission score requirement is met or mission complete, finish crafting and turn in!
        if (Plugin.StellarMissions.IsActiveMissionComplete)
        {
            Plugin.Artisan.StopCrafting();
            TransitionTo(BotState.TurningIn, "Crafting complete! Reporting mission...");
            return;
        }

        // 2. While actively synthesizing, stay in Crafting state
        if (Plugin.Artisan.IsCrafting() || Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Crafting])
        {
            StatusMessage = $"Crafting {Plugin.StellarMissions.ActiveMissionName} (Score: {Plugin.StellarMissions.ActiveMissionScore})...";
            return;
        }

        // 3. Give Artisan a 3.5s startup grace window before assuming synthesis stopped
        if ((DateTime.UtcNow - stateEnteredTime).TotalSeconds < 3.5)
        {
            StatusMessage = $"Waiting for Artisan to begin {Plugin.StellarMissions.ActiveMissionName}...";
            return;
        }

        // 4. Artisan finished current craft: rescan to craft more if mission isn't complete yet
        TransitionTo(BotState.Scanning, "Checking mission progress for next craft...");
    }

    private void ProcessTurningIn()
    {
        var now = DateTime.UtcNow;

        // 1. Wait until character is completely done fishing / stands up
        bool isFishing = Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing];
        if (isFishing)
        {
            StatusMessage = "Stopping fishing: packing up rod...";
            if ((now - turningInStepTime).TotalMilliseconds > 600)
            {
                Plugin.AutoHook.StopFishing();
                turningInStepTime = now;
            }
            return;
        }

        // Report mission directly right where the player stands! No running back to base!
        var activeId = Plugin.StellarMissions.ActiveMissionId;
        if (activeId != 0)
        {
            if (!hasReportedCurrentMission)
            {
                StatusMessage = $"Submitting Stellar Mission #{activeId} via Report...";
                lastTurnedInMission = activeId;
                Plugin.StellarMissions.ReportMission();
                hasReportedCurrentMission = true;
                reportMissionTime = now;
                return;
            }

            // Wait up to 4 seconds for game server to process report and clear ActiveMissionId
            if ((now - reportMissionTime).TotalSeconds < 4.0)
            {
                StatusMessage = "Finalizing mission report...";
                return;
            }

            // Mission did not clear after 4s (e.g. score not yet sufficient) — do not falsely count completion!
            LogManager.Warn("Mission", $"Stellar Mission #{activeId} report did not clear after 4s. Returning to survey...");
            hasReportedCurrentMission = false;
            TransitionTo(BotState.Scanning, "Report pending/incomplete. Rescanning mission...");
            return;
        }

        // Verified turn-in: ActiveMissionId cleared by server!
        if (hasReportedCurrentMission)
        {
            Plugin.Config.TotalMissionsCompleted++;
            Plugin.Config.TotalNodesGathered++;
            Plugin.Config.TotalItemsGathered++;
            Plugin.Config.Save();
            Plugin.Chat.Print($"[Auto Cosmic Grind] Successfully reported Stellar Mission #{lastTurnedInMission}! (Session Total: {Plugin.Config.TotalMissionsCompleted})");
            LogManager.Mission($"Reported mission #{lastTurnedInMission} successfully.");
            Plugin.StellarMissions.MissionCatchesThisRun = 0;
            Plugin.StellarMissions.LastTrackedMissionId = 0;
        }

        // Reset report flag
        hasReportedCurrentMission = false;

        // Quota check (Missions count limit for current session)
        if (Plugin.Config.MaxMissionsToRun > 0 && SessionMissionsCompleted >= Plugin.Config.MaxMissionsToRun)
        {
            TransitionTo(BotState.Disabled, $"Target mission quota reached ({SessionMissionsCompleted}/{Plugin.Config.MaxMissionsToRun}).");
            Plugin.Config.IsRunning = false;
            Plugin.Config.Save();
            Plugin.Chat.Print($"[Auto Cosmic Grind] Target mission quota reached ({SessionMissionsCompleted} missions). Stopping automation loop.");
            return;
        }

        // Time limit check after turning in
        if (Plugin.Config.EnableTimeLimit && Plugin.Config.ExecutionDurationMinutes > 0)
        {
            var elapsedMinutes = (DateTime.UtcNow - sessionStartTime).TotalMinutes;
            if (elapsedMinutes >= Plugin.Config.ExecutionDurationMinutes)
            {
                TransitionTo(BotState.Disabled, $"Session execution duration reached ({Plugin.Config.ExecutionDurationMinutes} min). Stopped.");
                Plugin.Config.IsRunning = false;
                Plugin.Config.Save();
                Plugin.Chat.Print($"[Auto Cosmic Grind] Target execution duration reached ({Plugin.Config.ExecutionDurationMinutes} min). Automation stopped safely.");
                return;
            }
        }

        // Check if Cosmic Research analytical datasets are capped!
        // "Report is where to turn in unless we're reporting that our cosmic research is capped"
        var player = Plugin.Objects.LocalPlayer;
        int classIndex = CosmicResearchTracker.GetClassIndexForJobId(player != null ? player.ClassJob.RowId : 18);
        var researchProgress = CosmicResearchTracker.GetProgress(classIndex);
        if (researchProgress.IsCompleted)
        {
            Plugin.Chat.Print("[Auto Cosmic Grind] Cosmic Research analytical datasets capped! Proceeding to headquarters for debriefing...");
            LogManager.Mission("Cosmic Research analytical datasets capped! Heading to headquarters for debriefing with Researchingway.");
            TransitionTo(BotState.DebriefingResearch, "Cosmic Research capped! Proceeding to headquarters for debriefing...");
            return;
        }

        TransitionTo(BotState.PostGatherDelay, "Mission reported. Preparing next mission...");
    }

    private unsafe void ProcessReturningToBase(Vector3 playerPos)
    {
        float dist = Vector3.Distance(playerPos, currentDestination);

        // If distance is far (> 80m) and Stellar Return has not been used yet:
        if (Plugin.Config.UseStellarReturn && !stellarReturnAttempted && dist > 80.0f)
        {
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
            {
                Dismount();
                StatusMessage = "Dismounting to use Stellar Return...";
                return;
            }

            stellarReturnAttempted = true;
            stellarReturnTime = DateTime.UtcNow;
            LogManager.State("[ReturningToBase] Executing Stellar Return (Duty Action 1) for rapid return to base...");
            TryUseStellarReturn();
            StatusMessage = "Executing Stellar Return (Duty Action 1)...";
            return;
        }

        if (dist <= 6.0f)
        {
            Plugin.Vnavmesh.Stop();
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
            {
                Dismount();
                StatusMessage = "Arrived at Base Counter. Dismounting...";
                return;
            }

            stellarReturnAttempted = false;
            if (Plugin.Config.ContinuousLoop)
            {
                TransitionTo(BotState.Scanning, "Returned to Mission Counter. Grabbing next mission...");
            }
            else
            {
                TransitionTo(BotState.Idle, "Returned to Stellar Mission counter. Ready for next mission.");
            }
            return;
        }

        var now = DateTime.UtcNow;
        var stall = stallTracker.Check(playerPos, Plugin.Vnavmesh);
        if (stall == StallKind.NavWedge)
        {
            Plugin.Log.Warning("[Auto Cosmic Grind] MoveStallTracker detected NavWedge on return! Attempting jump recovery...");
            Plugin.CommandManager.ProcessCommand("/gaction \"Jump\"");
            Plugin.Vnavmesh.MoveCloseTo(currentDestination, fly: false, tolerance: 3.0f);
        }
        else if (stall == StallKind.Idle && dist > 6.0f)
        {
            Plugin.Vnavmesh.MoveCloseTo(currentDestination, fly: false, tolerance: 3.0f);
        }

        StatusMessage = $"Returning to Base Counter: {dist:F1}m remaining";
    }

    private unsafe void ProcessDebriefingResearch(IPlayerCharacter player)
    {
        var now = DateTime.UtcNow;

        // 1. Advance dialogue if Talk, SelectString, or SelectYesno are open
        if (StellarMissionHandler.ProcessDebriefingDialogue())
        {
            StatusMessage = "Debriefing with headquarters: advancing dialogue...";
            lastDebriefActionTime = now;
            return;
        }

        // 2. Check if research is still completed
        int classIdx = CosmicResearchTracker.GetClassIndexForJobId(player.ClassJob.RowId);
        var researchProg = CosmicResearchTracker.GetProgress(classIdx);
        if (!researchProg.IsCompleted)
        {
            Plugin.Chat.Print("[Auto Cosmic Grind] 🎉 Research debriefing complete! Cosmic Relic tool leveled up!");
            LogManager.Mission("Research debriefing complete! Advanced to next research tier.");
            TransitionTo(BotState.PostGatherDelay, "Debriefing complete! Preparing next analytical task...");
            return;
        }

        // 3. Find debriefing NPC (Researchingway)
        var npc = StellarMissionHandler.FindDebriefingNpc();
        var baseSpot = npc != null ? npc.Position : StellarMissionHandler.AuxesiaBaseSpot;
        float dist = Vector3.Distance(player.Position, baseSpot);

        // 4. If far (> 3.5m), navigate to NPC
        if (dist > 3.5f)
        {
            // Fast travel via Stellar Return if far (> 25m)
            if (Plugin.Config.UseStellarReturn && dist > 25.0f && !stellarReturnAttempted)
            {
                if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                    Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
                {
                    Dismount();
                    StatusMessage = "Dismounting to use Stellar Return...";
                    return;
                }

                StatusMessage = "Using Stellar Return (Duty Action 1) to return to headquarters...";
                LogManager.Mission("Using Stellar Return (Duty Action 1) to return to headquarters...");
                stellarReturnAttempted = true;
                stellarReturnTime = now;
                TryUseStellarReturn();
                return;
            }

            if (stellarReturnAttempted && (now - stellarReturnTime).TotalSeconds < 4.0)
            {
                StatusMessage = "Waiting for Stellar Return teleport...";
                return;
            }

            StartNavigation(baseSpot, isFishing: false, npc != null ? npc.Name.TextValue : "Headquarters (Researchingway)");
            return;
        }

        // 5. Arrived within 3.5m of NPC: stop navigation & ensure dismounted on foot
        Plugin.Vnavmesh.Stop();
        stellarReturnAttempted = false;

        if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
            Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
        {
            Dismount();
            StatusMessage = "Dismounting before debriefing...";
            return;
        }

        // 6. Target and interact with NPC
        if (npc != null && (now - lastDebriefActionTime).TotalMilliseconds > 1200)
        {
            lastDebriefActionTime = now;
            Plugin.Targets.Target = npc;
            Plugin.StellarMissions.FacePosition(npc.Position);

            var targetSystem = TargetSystem.Instance();
            if (targetSystem != null)
            {
                StatusMessage = $"Interacting with {npc.Name.TextValue} for research debriefing...";
                LogManager.Mission($"Interacting with {npc.Name.TextValue} to turn in capped research...");
                targetSystem->InteractWithObject((GameObject*)npc.Address, false);
            }
        }
        else
        {
            StatusMessage = "Waiting for debriefing dialogue to open...";
        }
    }

    public void TriggerDebriefing()
    {
        TransitionTo(BotState.DebriefingResearch, "Manually initiated research debriefing with Researchingway...");
    }

    private void TransitionTo(BotState newState, string message)
    {
        if (CurrentState == newState && StatusMessage == message)
            return;

        CurrentState = newState;
        StatusMessage = message;
        stateEnteredTime = DateTime.UtcNow;
        if (newState == BotState.TurningIn)
        {
            hasReportedCurrentMission = false;
            reportMissionTime = DateTime.MinValue;
            turningInStepTime = DateTime.UtcNow;
            Plugin.AutoHook.StopFishing();
        }
        if (newState == BotState.Gathering)
        {
            wasFishing = false;
            lastAutoHookTriggerTime = DateTime.MinValue;
        }
        if (newState == BotState.Navigating)
        {
            lastNavProgressTime = DateTime.UtcNow;
            lastMoveInitiateTime = DateTime.UtcNow;
            var player = Plugin.Objects.LocalPlayer;
            if (player != null)
                lastNavPosition = player.Position;
        }
        Plugin.Log.Debug($"[Auto Cosmic Grind] State -> {newState}: {message}");
        LogManager.State($"[{newState}] {message}");
    }
}
