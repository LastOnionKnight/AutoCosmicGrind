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
    TurningIn,
    ReturningToBase,
    PostGatherDelay
}

public class GatheringStateMachine
{
    public BotState CurrentState { get; private set; } = BotState.Disabled;
    public string StatusMessage { get; private set; } = "Ready";

    public GatheringNodeTracker Tracker { get; } = new();
    public GatheringAddonHandler AddonHandler { get; } = new();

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
    private bool stellarReturnAttempted = false;
    private DateTime stellarReturnTime = DateTime.MinValue;
    private DateTime lastStellarSprintAttemptTime = DateTime.MinValue;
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

        // Job check: Miner (16), Botanist (17), or Fisher (18)
        var jobId = player.ClassJob.RowId;
        if (jobId != 16 && jobId != 17 && jobId != 18)
        {
            TransitionTo(BotState.Idle, $"Equip Miner, Botanist, or Fisher (Current Job ID: {jobId})");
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

            case BotState.TurningIn:
                ProcessTurningIn();
                break;

            case BotState.ReturningToBase:
                ProcessReturningToBase(player.Position);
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
                if (dist > 4.0f)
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

                    Plugin.StellarMissions.FacePosition(mission.FacePosition);
                    Plugin.AutoHook.StartAutoHook(mission.Id, mission.Name, mission.RequiredBaitId, mission.AutoHookPreset);
                    TransitionTo(BotState.Gathering, $"Fishing: {mission.Name}");
                    return;
                }
            }
            else // Miner (16) or Botanist (17)
            {
                var targetNode = Tracker.GetNextNode(playerPos, Plugin.Config.NodeSearchRadius, Plugin.Config.TargetItemFilter);
                if (targetNode != null)
                {
                    currentTargetNode = targetNode;
                    StartNavigation(targetNode.Position, isFishing: false, targetNode.Name.TextValue);
                    return;
                }
            }
        }

        // 2. If no mission is active: check if we need to return to Base Counter first
        if (activeId == 0)
        {
            var baseSpot = StellarMissionHandler.AuxesiaBaseSpot;
            float distToBase = Vector3.Distance(playerPos, baseSpot);

            // If far from base and configured to return, navigate back on mount
            if (Plugin.Config.ReturnToBaseAfterTurnIn && distToBase > 12.0f)
            {
                if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing])
                {
                    Plugin.AutoHook.StopFishing();
                }

                StartNavigation(baseSpot, isFishing: false, "Stellar Mission Counter");
                return;
            }

            // At or near Base Counter: ensure dismounted on foot before interacting
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
            {
                Dismount();
                StatusMessage = "Arrived at base. Dismounting on foot...";
                return;
            }

            // Safely on foot: auto-open or initiate recommended Stellar Mission
            if (Plugin.Config.AutoAcceptMissions)
            {
                var now = DateTime.UtcNow;
                if ((now - lastMissionInitiateAttemptTime).TotalSeconds >= 3.0)
                {
                    if (Plugin.StellarMissions.IsWKSMissionAddonOpen)
                    {
                        ushort missionToStart = 1657; // Default to Novice Class C
                        if (Plugin.Config.AutoSelectBestRelicMission)
                        {
                            var prog = CosmicResearchTracker.GetProgress(Plugin.Config.SelectedResearchClass);
                            var rec = CosmicResearchTracker.GetRecommendedMission(prog);
                            if (rec != null)
                                missionToStart = rec.MissionId;
                        }
                        lastMissionInitiateAttemptTime = now;
                        LogManager.Mission($"Requesting initiation of Stellar Mission #{missionToStart}...");
                        Plugin.StellarMissions.InitiateMission(missionToStart);
                        TransitionTo(BotState.Scanning, $"Initiated recommended Stellar Mission #{missionToStart}.");
                        return;
                    }
                    else
                    {
                        lastMissionInitiateAttemptTime = now;
                        Plugin.StellarMissions.OpenMissionMenu();
                    }
                }
            }

            if (player.ClassJob.RowId == 18)
            {
                StatusMessage = "Fisher ready at Base Counter. Accept a Stellar Mission to begin pathing.";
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
        if (!Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
            return;

        Plugin.Vnavmesh.Stop();

        var am = FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance();
        if (am != null)
        {
            am->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction, 9);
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

        currentDestination = destination;
        isNavigatingToFishingSpot = isFishing;
        lastNavPosition = player.Position;
        lastNavProgressTime = DateTime.UtcNow;
        lastMoveInitiateTime = DateTime.UtcNow;

        float dist = Vector3.Distance(player.Position, destination);

        // If far enough, mount up for faster ground travel (flight is disabled in Cosmic Exploration)
        if (dist > 15.0f && !Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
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
        if (Plugin.Vnavmesh.MoveTo(destination, fly: false))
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
            float dist = Vector3.Distance(player.Position, currentDestination);
            Plugin.Log.Info($"[Auto Cosmic Grind] Mount confirmed! Initiating ground navigation to ({currentDestination.X:F1}, {currentDestination.Y:F1}, {currentDestination.Z:F1}) ({dist:F1}m)...");
            LogManager.State($"[Navigating] Pathing to destination ({dist:F1}m)");
            lastMoveInitiateTime = DateTime.UtcNow;
            Plugin.Vnavmesh.MoveTo(currentDestination, fly: false);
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
            Plugin.Vnavmesh.MoveTo(currentDestination, fly: false);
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
                    // Mission is complete! We MUST be heading to the Base Counter to turn it in.
                    // If we were still pathing towards a fishing spot, redirect towards the base counter now.
                    if (isNavigatingToFishingSpot)
                    {
                        Plugin.Log.Info("[Auto Cosmic Grind] Mission complete while pathing to spot. Rerouting to Base Counter...");
                        StartNavigation(StellarMissionHandler.AuxesiaBaseSpot, isFishing: false, "Stellar Mission Counter");
                        return;
                    }

                    // If we are already heading to the base counter (!isNavigatingToFishingSpot), DO NOT STOP!
                    // Let navigation proceed normally. When we arrive at the counter (handled in Section 2 below),
                    // it will safely dismount and transition to BotState.TurningIn.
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
            if (dist <= 4.0f)
            {
                Plugin.Vnavmesh.Stop();
                if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                    Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
                {
                    Dismount();
                    StatusMessage = "Arrived at destination. Dismounting...";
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

            // Stuck detection
            if (Vector3.Distance(playerPos, lastNavPosition) > 1.5f)
            {
                lastNavPosition = playerPos;
                lastNavProgressTime = now;
            }
            else if ((now - lastNavProgressTime).TotalSeconds > 10.0)
            {
                Plugin.Log.Warning("[Auto Cosmic Grind] Navigation progress stalled. Retrying path...");
                Plugin.Vnavmesh.Stop();
                if (dist > 15.0f && !Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
                {
                    TryMount();
                    TransitionTo(BotState.Mounting, "Mounting up to retry path...");
                    return;
                }
                lastMoveInitiateTime = now;
                Plugin.Vnavmesh.MoveTo(currentDestination, fly: false);
                lastNavProgressTime = now;
            }

            if (!Plugin.Vnavmesh.IsMoving && !Plugin.Vnavmesh.IsPathfinding && dist > 4.0f)
            {
                if ((now - lastMoveInitiateTime).TotalSeconds >= 3.0)
                {
                    Plugin.Log.Info($"[Auto Cosmic Grind] Vnavmesh idle for 3s ({dist:F1}m remaining). Re-sending move command...");
                    lastMoveInitiateTime = now;
                    Plugin.Vnavmesh.MoveTo(currentDestination, fly: false);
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

            // Stuck detection & retry
            if (Vector3.Distance(playerPos, lastNavPosition) > 1.5f)
            {
                lastNavPosition = playerPos;
                lastNavProgressTime = now;
            }
            else if ((now - lastNavProgressTime).TotalSeconds > 12.0)
            {
                Plugin.Log.Warning("[Auto Cosmic Grind] Navigation progress stalled. Retrying path...");
                Plugin.Vnavmesh.Stop();
                if (dist > 15.0f && !Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
                {
                    TryMount();
                    TransitionTo(BotState.Mounting, "Mounting up to retry path...");
                    return;
                }
                lastMoveInitiateTime = now;
                Plugin.Vnavmesh.MoveTo(currentDestination, fly: false);
                lastNavProgressTime = now;
            }

            if (!Plugin.Vnavmesh.IsMoving && !Plugin.Vnavmesh.IsPathfinding && dist > 6.5f)
            {
                if ((now - lastMoveInitiateTime).TotalSeconds >= 3.0)
                {
                    Plugin.Log.Info($"[Auto Cosmic Grind] Vnavmesh idle for 3s ({dist:F1}m to base). Re-sending move command...");
                    lastMoveInitiateTime = now;
                    Plugin.Vnavmesh.MoveTo(currentDestination, fly: false);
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
                    TransitionTo(BotState.TurningIn, $"Survey complete! Returning to counter...");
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

            // If active Stellar Mission was ongoing, check if it can be turned in
            var activeId = Plugin.StellarMissions.ActiveMissionId;
            if (activeId != 0 && Plugin.Config.AutoTurnInMission)
            {
                TransitionTo(BotState.TurningIn, "Node harvested. Reporting Stellar Mission...");
                return;
            }

            TransitionTo(BotState.PostGatherDelay, $"Node harvested. Total Nodes: {Plugin.Config.TotalNodesGathered}");
            return;
        }

        AddonHandler.ProcessGatheringCycle();
        StatusMessage = "Extracting cosmic materials...";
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

        // 2. If far from Base Counter, return to base FIRST before reporting!
        var player = Plugin.Objects.LocalPlayer;
        if (player != null && Vector3.Distance(player.Position, StellarMissionHandler.AuxesiaBaseSpot) > 12.0f)
        {
            // If currently casting (e.g. channeling Stellar Return or Teleport), wait
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Casting] ||
                Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas])
            {
                StatusMessage = "Returning to Base Hub via Stellar Return...";
                return;
            }

            float distToBase = Vector3.Distance(player.Position, StellarMissionHandler.AuxesiaBaseSpot);

            // Fast Travel: If far from base (> 25m) and enabled, use Stellar Return (Duty Action 1)!
            if (Plugin.Config.UseStellarReturn && distToBase > 25.0f && !stellarReturnAttempted)
            {
                if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
                    Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
                {
                    Dismount();
                    StatusMessage = "Dismounting to use Stellar Return...";
                    return;
                }

                StatusMessage = "Using Stellar Return (Duty Action 1) to return to base hub...";
                LogManager.Mission("Using Stellar Return (Duty Action 1) to return to base hub...");
                stellarReturnAttempted = true;
                stellarReturnTime = now;
                TryUseStellarReturn();
                return;
            }

            // If Stellar Return was triggered, give it up to 4.0s to complete teleport
            if (stellarReturnAttempted && (now - stellarReturnTime).TotalSeconds < 4.0)
            {
                StatusMessage = "Waiting for Stellar Return teleport...";
                return;
            }

            // Fallback / Final stretch: ground navigation to Base Counter (fly: false)
            StartNavigation(StellarMissionHandler.AuxesiaBaseSpot, isFishing: false, "Stellar Mission Counter");
            return;
        }

        // Arrived within 12m of Base Counter! Reset Stellar Return flag
        stellarReturnAttempted = false;

        // At Base Counter: ensure dismounted on foot before submitting report
        if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted] ||
            Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.RidingPillion])
        {
            Dismount();
            StatusMessage = "Dismounting at Base Counter...";
            return;
        }

        // 3. We are at the Mission Counter! Report the mission.
        var activeId = Plugin.StellarMissions.ActiveMissionId;
        if (activeId != 0)
        {
            if (!hasReportedCurrentMission)
            {
                StatusMessage = $"Submitting Stellar Mission #{activeId}...";
                lastTurnedInMission = activeId;
                Plugin.StellarMissions.ReportMission();
                hasReportedCurrentMission = true;
                reportMissionTime = now;
                return;
            }

            // Wait up to 3 seconds for game server to process turn-in and clear ActiveMissionId
            if (Plugin.StellarMissions.ActiveMissionId != 0 && (now - reportMissionTime).TotalSeconds < 3.0)
            {
                StatusMessage = "Finalizing mission turn-in...";
                return;
            }

            Plugin.Config.TotalMissionsCompleted++;
            Plugin.Config.TotalNodesGathered++;
            Plugin.Config.TotalItemsGathered++;
            Plugin.Config.Save();
            Plugin.Chat.Print($"[Auto Cosmic Grind] Successfully turned in Stellar Mission #{activeId}! (Session Total: {Plugin.Config.TotalMissionsCompleted})");
            LogManager.Mission($"Turned in mission #{activeId} successfully.");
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

        TransitionTo(BotState.PostGatherDelay, "Mission turned in. Preparing next mission...");
    }

    private unsafe void ProcessReturningToBase(Vector3 playerPos)
    {
        float dist = Vector3.Distance(playerPos, currentDestination);
        if (dist <= 6.0f)
        {
            Plugin.Vnavmesh.Stop();
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Mounted])
            {
                Dismount();
                StatusMessage = "Arrived at Base Counter. Dismounting...";
                return;
            }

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
        if (Vector3.Distance(playerPos, lastNavPosition) > 1.5f)
        {
            lastNavPosition = playerPos;
            lastNavProgressTime = now;
        }
        else if ((now - lastNavProgressTime).TotalSeconds > 15.0)
        {
            Plugin.Vnavmesh.Stop();
            TransitionTo(BotState.Idle, "Arrived near mission hub.");
            return;
        }

        StatusMessage = $"Returning to Base Counter: {dist:F1}m remaining";
    }

    private void TransitionTo(BotState newState, string message)
    {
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
