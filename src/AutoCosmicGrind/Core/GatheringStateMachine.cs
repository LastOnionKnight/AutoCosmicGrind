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

        // Mecha-Op Emergency check
        if (Plugin.Config.PauseGrindDuringMechaOp && Plugin.MechaOps.IsMechaOpActive)
        {
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing])
            {
                Plugin.AutoHook.StopFishing();
            }
            StatusMessage = $"⚔️ Mecha-Op in progress ({Plugin.MechaOps.EventProgress}%) - Gathering paused";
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

            // Fisher Mission
            if (player.ClassJob.RowId == 18)
            {
                var mission = StellarMissionHandler.GetMissionInfo(activeId);
                float dist = Vector3.Distance(playerPos, mission.FishingSpot);
                if (dist > 3.0f)
                {
                    currentDestination = mission.FishingSpot;
                    isNavigatingToFishingSpot = true;
                    lastNavPosition = playerPos;
                    lastNavProgressTime = DateTime.UtcNow;

                    Plugin.Log.Info($"[Auto Cosmic Grind] Moving to fishing spot ({mission.FishingSpot.X:F1}, {mission.FishingSpot.Y:F1}, {mission.FishingSpot.Z:F1}) for {mission.Name} (Distance: {dist:F1}m)");
                    if (Plugin.Vnavmesh.MoveTo(mission.FishingSpot, fly: Plugin.Config.AutoFly))
                    {
                        TransitionTo(BotState.Navigating, $"Pathing to {mission.Name} ({dist:F1}m)");
                        return;
                    }
                }
                else
                {
                    // Check if mission is complete before casting
                    if (Plugin.StellarMissions.IsActiveMissionComplete)
                    {
                        Plugin.AutoHook.StopFishing();
                        TransitionTo(BotState.TurningIn, "Mission complete! Turning in...");
                        return;
                    }

                    // Already at fishing spot
                    Plugin.Vnavmesh.Stop();
                    Plugin.StellarMissions.FacePosition(mission.FacePosition);
                    Plugin.AutoHook.ApplyPreset(mission.AutoHookPreset);
                    Plugin.AutoHook.StartAutoHook();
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
                    isNavigatingToFishingSpot = false;
                    lastNavPosition = playerPos;
                    lastNavProgressTime = DateTime.UtcNow;

                    if (Plugin.Vnavmesh.MoveTo(targetNode.Position, fly: Plugin.Config.AutoFly))
                    {
                        TransitionTo(BotState.Navigating, $"Pathing to cosmic node: {targetNode.Name.TextValue}");
                        return;
                    }
                }
            }
        }

        // 2. If no mission is active: check if WKSMission addon is open to auto-initiate
        if (activeId == 0 && Plugin.Config.AutoAcceptMissions)
        {
            if (Plugin.StellarMissions.IsWKSMissionAddonOpen)
            {
                ushort missionToStart = 1663;
                if (Plugin.Config.AutoSelectBestRelicMission)
                {
                    var prog = CosmicResearchTracker.GetProgress(Plugin.Config.SelectedResearchClass);
                    var rec = CosmicResearchTracker.GetRecommendedMission(prog);
                    if (rec != null)
                        missionToStart = rec.MissionId;
                }
                Plugin.StellarMissions.InitiateMission(missionToStart);
                TransitionTo(BotState.Scanning, $"Initiated recommended Stellar Mission #{missionToStart}.");
                return;
            }
            else
            {
                Plugin.StellarMissions.OpenMissionMenu();
            }
        }

        // 3. Fallback for Fisher if already fishing or standing by
        if (player.ClassJob.RowId == 18)
        {
            if (activeId == 0)
            {
                // No mission is active! Stop rogue fishing immediately.
                if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing])
                {
                    Plugin.AutoHook.StopFishing();
                    StatusMessage = "Stopping fishing: Stand by at Mission Counter.";
                    return;
                }

                // If at distance from base counter, return to base counter!
                if (Plugin.Config.ReturnToBaseAfterTurnIn && Vector3.Distance(playerPos, StellarMissionHandler.AuxesiaBaseSpot) > 10.0f)
                {
                    currentDestination = StellarMissionHandler.AuxesiaBaseSpot;
                    lastNavPosition = playerPos;
                    lastNavProgressTime = DateTime.UtcNow;
                    if (Plugin.Vnavmesh.MoveTo(currentDestination, fly: Plugin.Config.AutoFly))
                    {
                        TransitionTo(BotState.ReturningToBase, "Pathing back to Stellar Mission Counter...");
                        return;
                    }
                }
            }

            StatusMessage = "Fisher ready. Accept a Stellar Mission to begin pathing.";
            return;
        }

        // 4. Fallback for Miner / Botanist standard node loop
        var node = Tracker.GetNextNode(playerPos, Plugin.Config.NodeSearchRadius, Plugin.Config.TargetItemFilter);
        if (node == null)
        {
            StatusMessage = "No reachable cosmic nodes in range. Ready for mission.";
            return;
        }

        currentTargetNode = node;
        isNavigatingToFishingSpot = false;
        lastNavPosition = playerPos;
        lastNavProgressTime = DateTime.UtcNow;

        if (Plugin.Vnavmesh.MoveTo(node.Position, fly: Plugin.Config.AutoFly))
        {
            TransitionTo(BotState.Navigating, $"Moving to {node.Name.TextValue} ({Vector3.Distance(playerPos, node.Position):F1}m)");
        }
        else
        {
            Tracker.BlacklistNode(node.EntityId, 10.0);
            StatusMessage = "Pathfinding failed for node. Retrying...";
        }
    }

    private unsafe void ProcessNavigating(Vector3 playerPos)
    {
        // 1. Stellar Mission Fishing Hole Navigation
        if (isNavigatingToFishingSpot)
        {
            float dist = Vector3.Distance(playerPos, currentDestination);
            if (dist <= 3.2f)
            {
                Plugin.Vnavmesh.Stop();
                var activeId = Plugin.StellarMissions.ActiveMissionId;
                if (activeId != 0)
                {
                    var mission = StellarMissionHandler.GetMissionInfo(activeId);
                    Plugin.StellarMissions.FacePosition(mission.FacePosition);
                    Plugin.AutoHook.ApplyPreset(mission.AutoHookPreset);
                    Plugin.AutoHook.StartAutoHook();
                    TransitionTo(BotState.Gathering, $"Arrived at {mission.Name}. Cast line via AutoHook!");
                }
                else
                {
                    TransitionTo(BotState.Scanning, "Arrived at destination. Rescanning...");
                }
                return;
            }

            // Stuck detection
            var now = DateTime.UtcNow;
            if (Vector3.Distance(playerPos, lastNavPosition) > 1.5f)
            {
                lastNavPosition = playerPos;
                lastNavProgressTime = now;
            }
            else if ((now - lastNavProgressTime).TotalSeconds > 12.0)
            {
                Plugin.Log.Warning("[Auto Cosmic Grind] Navigation progress stalled. Retrying path...");
                Plugin.Vnavmesh.Stop();
                Plugin.Vnavmesh.MoveTo(currentDestination, fly: Plugin.Config.AutoFly);
                lastNavProgressTime = now;
            }

            StatusMessage = $"Pathing to cosmic fishing waters: {dist:F1}m";
            return;
        }

        // 2. Standard Gathering Node Navigation
        if (currentTargetNode == null || !currentTargetNode.IsTargetable)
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
            Plugin.Vnavmesh.MoveTo(currentTargetNode.Position, fly: Plugin.Config.AutoFly);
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
                Plugin.AutoHook.StartAutoHook();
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

            var activeId = Plugin.StellarMissions.ActiveMissionId;
            if (activeId != 0)
            {
                uint score = Plugin.StellarMissions.ActiveMissionScore;
                StatusMessage = $"{Plugin.StellarMissions.ActiveMissionName} (Score: {score})";

                // Mission complete condition: score > 0, rank >= Bronze, or specimen caught!
                if (Plugin.StellarMissions.IsActiveMissionComplete)
                {
                    Plugin.Log.Info($"[Auto Cosmic Grind] Mission complete criteria satisfied! Stopping AutoHook and turning in.");
                    Plugin.AutoHook.StopFishing();
                    TransitionTo(BotState.TurningIn, $"Survey complete! Turning in...");
                    return;
                }

                if (!isFishing && !isSpearfishing && (DateTime.UtcNow - stateEnteredTime).TotalSeconds > 2.5)
                {
                    Plugin.AutoHook.StartAutoHook();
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

        // Disarm AutoHook continuously to guarantee no new casts are made
        Plugin.AutoHook.StopFishing();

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

        // 2. Report the mission once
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

            // Wait 500ms after reporting for game to process
            if ((now - reportMissionTime).TotalMilliseconds < 500)
            {
                StatusMessage = "Finalizing mission turn-in...";
                return;
            }

            Plugin.Config.TotalMissionsCompleted++;
            Plugin.Config.TotalNodesGathered++;
            Plugin.Config.TotalItemsGathered++;
            Plugin.Config.Save();
            Plugin.Chat.Print($"[Auto Cosmic Grind] Successfully turned in Stellar Mission #{activeId}! (Session Total: {Plugin.Config.TotalMissionsCompleted})");
        }

        // Reset report flag
        hasReportedCurrentMission = false;

        // Quota check
        if (Plugin.Config.MaxMissionsToRun > 0 && Plugin.Config.TotalMissionsCompleted >= Plugin.Config.MaxMissionsToRun)
        {
            TransitionTo(BotState.Disabled, $"Target mission quota reached ({Plugin.Config.TotalMissionsCompleted}).");
            Plugin.Config.IsRunning = false;
            Plugin.Config.Save();
            Plugin.Chat.Print("[Auto Cosmic Grind] Target mission quota reached. Stopping automation loop.");
            return;
        }

        if (Plugin.Config.ReturnToBaseAfterTurnIn)
        {
            var player = Plugin.Objects.LocalPlayer;
            if (player != null && Vector3.Distance(player.Position, StellarMissionHandler.AuxesiaBaseSpot) > 10.0f)
            {
                currentDestination = StellarMissionHandler.AuxesiaBaseSpot;
                lastNavPosition = player.Position;
                lastNavProgressTime = DateTime.UtcNow;

                if (Plugin.Vnavmesh.MoveTo(currentDestination, fly: Plugin.Config.AutoFly))
                {
                    TransitionTo(BotState.ReturningToBase, "Mission turned in! Returning to Mission Counter...");
                    return;
                }
            }
        }

        if (Plugin.Config.ContinuousLoop)
        {
            TransitionTo(BotState.PostGatherDelay, "Mission turned in. Preparing next mission...");
        }
        else
        {
            TransitionTo(BotState.PostGatherDelay, "Mission turned in successfully.");
        }
    }

    private void ProcessReturningToBase(Vector3 playerPos)
    {
        float dist = Vector3.Distance(playerPos, currentDestination);
        if (dist <= 6.0f)
        {
            Plugin.Vnavmesh.Stop();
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
        Plugin.Log.Debug($"[Auto Cosmic Grind] State -> {newState}: {message}");
    }
}
