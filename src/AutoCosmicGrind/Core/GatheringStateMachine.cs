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
    PostGatherDelay
}

public class GatheringStateMachine
{
    public BotState CurrentState { get; private set; } = BotState.Disabled;
    public string StatusMessage { get; private set; } = "Ready";

    public GatheringNodeTracker Tracker { get; } = new();
    public GatheringAddonHandler AddonHandler { get; } = new();

    private IGameObject? currentTargetNode;
    private DateTime stateEnteredTime = DateTime.UtcNow;
    private Vector3 lastNavPosition = Vector3.Zero;
    private DateTime lastNavProgressTime = DateTime.UtcNow;
    private int interactionAttempts = 0;

    public IGameObject? CurrentTargetNode => currentTargetNode;

    public void Update()
    {
        if (!Plugin.Config.IsRunning)
        {
            if (CurrentState != BotState.Disabled)
            {
                TransitionTo(BotState.Disabled, "Stopped by user.");
                Plugin.Vnavmesh.Stop();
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

        switch (CurrentState)
        {
            case BotState.Disabled:
                TransitionTo(BotState.Scanning, "Starting scan for cosmic nodes...");
                break;

            case BotState.Idle:
                TransitionTo(BotState.Scanning, "Scanning for cosmic nodes...");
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

            case BotState.PostGatherDelay:
                if ((DateTime.UtcNow - stateEnteredTime).TotalMilliseconds > 600)
                {
                    TransitionTo(BotState.Scanning, "Scanning for next node...");
                }
                break;
        }
    }

    private void ProcessScanning(Vector3 playerPos)
    {
        var player = Plugin.Objects.LocalPlayer;
        if (player != null && player.ClassJob.RowId == 18) // Fisher (FSH)
        {
            // If already fishing via AutoHook
            if (Plugin.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Fishing])
            {
                TransitionTo(BotState.Gathering, "AutoHook active: Reeling cosmic catches...");
                return;
            }

            // Check if there is a spearfishing or cosmic node nearby
            var fishNode = Tracker.GetNextNode(playerPos, Plugin.Config.NodeSearchRadius, Plugin.Config.TargetItemFilter);
            if (fishNode != null)
            {
                currentTargetNode = fishNode;
                lastNavPosition = playerPos;
                lastNavProgressTime = DateTime.UtcNow;

                if (Plugin.Vnavmesh.MoveTo(fishNode.Position, fly: Plugin.Config.AutoFly))
                {
                    TransitionTo(BotState.Navigating, $"Moving to fishing node: {fishNode.Name.TextValue} ({Vector3.Distance(playerPos, fishNode.Position):F1}m)");
                    return;
                }
            }

            // If standing near cosmic fishing waters and AutoHook integration is active
            if (Plugin.Config.EnableAutoHookIntegration)
            {
                if (Plugin.AutoHook.StartAutoHook())
                {
                    TransitionTo(BotState.Gathering, "AutoHook triggered: Casting line...");
                    return;
                }
            }
        }

        var node = Tracker.GetNextNode(playerPos, Plugin.Config.NodeSearchRadius, Plugin.Config.TargetItemFilter);
        if (node == null)
        {
            StatusMessage = "No reachable cosmic nodes in range. Waiting...";
            return;
        }

        currentTargetNode = node;
        lastNavPosition = playerPos;
        lastNavProgressTime = DateTime.UtcNow;

        if (Plugin.Vnavmesh.MoveTo(node.Position, fly: Plugin.Config.AutoFly))
        {
            TransitionTo(BotState.Navigating, $"Moving to {node.Name.TextValue} ({Vector3.Distance(playerPos, node.Position):F1}m)");
        }
        else
        {
            Tracker.BlacklistNode(node.EntityId, 10.0);
            StatusMessage = "Pathfinding failed for target node. Retrying next node...";
        }
    }

    private unsafe void ProcessNavigating(Vector3 playerPos)
    {
        if (currentTargetNode == null || !currentTargetNode.IsTargetable)
        {
            Plugin.Vnavmesh.Stop();
            TransitionTo(BotState.Scanning, "Target node vanished or untargetable. Rescanning...");
            return;
        }

        float dist = Vector3.Distance(playerPos, currentTargetNode.Position);

        // Arrival condition
        if (dist <= 3.2f)
        {
            Plugin.Vnavmesh.Stop();
            interactionAttempts = 0;
            TransitionTo(BotState.Interacting, $"Arrived at {currentTargetNode.Name.TextValue}. Interacting...");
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
            Plugin.Log.Warning($"[Auto Cosmic Grind] Stuck navigating to {currentTargetNode.Name.TextValue}. Blacklisting node.");
            Tracker.BlacklistNode(currentTargetNode.EntityId, 30.0);
            Plugin.Vnavmesh.Stop();
            TransitionTo(BotState.Scanning, "Stuck detected. Rerouting to next node...");
            return;
        }

        // Keep pathfinding alive if it unexpectedly stopped
        if (!Plugin.Vnavmesh.IsMoving && !Plugin.Vnavmesh.IsPathfinding && dist > 3.5f)
        {
            Plugin.Vnavmesh.MoveTo(currentTargetNode.Position, fly: Plugin.Config.AutoFly);
        }

        StatusMessage = $"Navigating: {dist:F1}m remaining";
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
            // If AutoHook enabled, start fishing sequence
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

            if (isFishing)
            {
                StatusMessage = "AutoHook active: Catching cosmic fish...";
                return;
            }

            if (isSpearfishing)
            {
                StatusMessage = "AutoHook AutoGig active: Spearfishing cosmic waters...";
                return;
            }

            // Fishing / Spearfishing catch complete
            Plugin.Config.TotalItemsGathered++;
            Plugin.Config.TotalNodesGathered++;
            Plugin.Config.Save();

            if (currentTargetNode != null)
            {
                Tracker.BlacklistNode(currentTargetNode.EntityId, 20.0);
            }

            TransitionTo(BotState.PostGatherDelay, $"Catches recorded. Total Nodes: {Plugin.Config.TotalNodesGathered}");
            return;
        }

        if (!AddonHandler.IsAddonOpen())
        {
            // Node gathering completed!
            Plugin.Config.TotalNodesGathered++;
            Plugin.Config.Save();

            if (currentTargetNode != null)
            {
                Tracker.BlacklistNode(currentTargetNode.EntityId, 25.0);
            }

            TransitionTo(BotState.PostGatherDelay, $"Node harvested. Total Nodes: {Plugin.Config.TotalNodesGathered}");
            return;
        }

        AddonHandler.ProcessGatheringCycle();
        StatusMessage = "Extracting cosmic materials...";
    }

    private void TransitionTo(BotState newState, string message)
    {
        CurrentState = newState;
        StatusMessage = message;
        stateEnteredTime = DateTime.UtcNow;
        Plugin.Log.Debug($"[Auto Cosmic Grind] State -> {newState}: {message}");
    }
}
