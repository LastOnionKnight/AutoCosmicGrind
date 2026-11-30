using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using System;
using System.Numerics;
using AutoCosmicGrind.Core;
using AutoCosmicGrind.UI.Components;

namespace AutoCosmicGrind.UI;

public class MainWindow : Window
{
    private DateTime sessionStartTime = DateTime.UtcNow;

    public MainWindow() : base("Auto Cosmic Grind - Dawntrail Exploration HUD", ImGuiWindowFlags.AlwaysAutoResize)
    {
        IsOpen = false;
        Size = new Vector2(520, 0);
        Flags = WindowChrome.Flags(Plugin.GlassworkHost.Look, ImGuiWindowFlags.AlwaysAutoResize);
    }

    public override void PreDraw()
    {
        WindowChrome.Push(Plugin.GlassworkHost.Look);
    }

    public override void PostDraw()
    {
        WindowChrome.Pop(Plugin.GlassworkHost.Look);
    }

    public override void Draw()
    {
        WindowChrome.DrawBody(Plugin.GlassworkHost.Look);

        var cfg = Plugin.Config;
        var sm = Plugin.StateMachine;
        var look = Plugin.GlassworkHost.Look;
        var accent = cfg.AccentColor;

        // Header Title & Status Badge
        ImGui.TextColored(accent, "Auto Cosmic Grind");
        ImGui.SameLine();
        ImGui.TextDisabled("v1.0.0");
        ImGui.SameLine();

        Vector4 statusBadgeColor = cfg.IsRunning
            ? (sm.CurrentState == BotState.Gathering ? new Vector4(0.2f, 0.9f, 0.4f, 1f) : new Vector4(0.3f, 0.7f, 1f, 1f))
            : new Vector4(0.8f, 0.4f, 0.2f, 1f);

        ImGui.SetCursorPosX(ImGui.GetWindowWidth() - 140);
        ImGui.TextColored(statusBadgeColor, $"[{sm.CurrentState.ToString().ToUpperInvariant()}]");

        ImGui.Separator();
        ImGui.Spacing();

        // Master Control Button
        if (cfg.IsRunning)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.7f, 0.2f, 0.2f, 0.8f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.9f, 0.3f, 0.3f, 0.9f));
            if (ImGui.Button("STOP AUTOMATION##MasterStop", new Vector2(-1, 38)))
            {
                cfg.IsRunning = false;
                cfg.Save();
                Plugin.Vnavmesh.Stop();
                Plugin.Chat.Print("[Auto Cosmic Grind] Paused.");
            }
            ImGui.PopStyleColor(2);
        }
        else
        {
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.18f, 0.65f, 0.35f, 0.85f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.25f, 0.8f, 0.45f, 0.95f));
            if (ImGui.Button("START COSMIC GRIND##MasterStart", new Vector2(-1, 38)))
            {
                cfg.IsRunning = true;
                cfg.Save();
                Plugin.Chat.Print("[Auto Cosmic Grind] Started cosmic gathering loop.");
            }
            ImGui.PopStyleColor(2);
        }

        ImGui.Spacing();

        // Telemetry Grid
        var cardSize = new Vector2((ImGui.GetContentRegionAvail().X - 16) / 3, 56);

        // Card 1: Nodes Farmed
        MetricTile.Draw("Nodes Harvested", cfg.TotalNodesGathered.ToString(), "Session Total", cardSize, accent);
        ImGui.SameLine();

        // Card 2: Items Farmed
        MetricTile.Draw("Items Gathered", cfg.TotalItemsGathered.ToString(), "Extraction Count", cardSize, accent);
        ImGui.SameLine();

        // Card 3: Mesh Status
        string meshText = Plugin.Vnavmesh.IsAvailable ? "Nav Ready" : "Nav Offline";
        Vector4 meshColor = Plugin.Vnavmesh.IsAvailable ? new Vector4(0.2f, 0.9f, 0.4f, 1f) : new Vector4(0.9f, 0.3f, 0.3f, 1f);
        MetricTile.Draw("3D Pathfinding", meshText, Plugin.Vnavmesh.IsMoving ? "Pathing Active" : "Standing By", cardSize, meshColor);

        ImGui.Spacing();

        // Status Ribbon
        ImGui.TextDisabled("Status:");
        ImGui.SameLine();
        ImGui.TextUnformatted(sm.StatusMessage);

        var player = Plugin.Objects.LocalPlayer;
        if (player != null)
        {
            ImGui.TextDisabled($"GP: {player.CurrentGp}/{player.MaxGp} | Job: {player.ClassJob.ValueNullable?.Abbreviation ?? player.ClassJob.RowId.ToString()}");
        }

        ImGui.Spacing();
        ImGui.Separator();

        // Settings Section
        if (ImGui.CollapsingHeader("Gathering & Navigation Settings", ImGuiTreeNodeFlags.DefaultOpen))
        {
            bool dirty = false;

            // Target Filter
            string filter = cfg.TargetItemFilter;
            if (ImGui.InputText("Item / Node Filter", ref filter, 64))
            {
                cfg.TargetItemFilter = filter;
                dirty = true;
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip("Leave blank to harvest all cosmic gathering nodes.");
            }

            // Radius Slider
            float radius = cfg.NodeSearchRadius;
            if (ImGui.SliderFloat("Node Scan Radius (m)", ref radius, 20f, 400f, "%.0f m"))
            {
                cfg.NodeSearchRadius = radius;
                dirty = true;
            }

            // Auto-Fly
            bool autoFly = cfg.AutoFly;
            if (ImGui.Checkbox("Enable 3D Flight Navigation (vnavmesh)", ref autoFly))
            {
                cfg.AutoFly = autoFly;
                dirty = true;
            }

            // GP optimization
            bool useYield = cfg.UseYieldSkills;
            if (ImGui.Checkbox("Use Yield Skills (King's Yield II / Blessed Harvest II)", ref useYield))
            {
                cfg.UseYieldSkills = useYield;
                dirty = true;
            }

            if (cfg.UseYieldSkills)
            {
                int minGp = cfg.MinGpForYield;
                if (ImGui.SliderInt("Minimum GP for Skills", ref minGp, 100, 800, "%d GP"))
                {
                    cfg.MinGpForYield = minGp;
                    dirty = true;
                }
            }

            // Stop on inventory full
            bool stopInv = cfg.StopOnInventoryFull;
            if (ImGui.Checkbox("Stop when Inventory is Full", ref stopInv))
            {
                cfg.StopOnInventoryFull = stopInv;
                dirty = true;
            }

            ImGui.Spacing();
            if (ImGui.Button("Reset Session Stats"))
            {
                cfg.TotalNodesGathered = 0;
                cfg.TotalItemsGathered = 0;
                dirty = true;
            }
            ImGui.SameLine();
            if (ImGui.Button("Clear Node Blacklist"))
            {
                sm.Tracker.ClearBlacklist();
                Plugin.Chat.Print("[Auto Cosmic Grind] Node blacklist cleared.");
            }

            if (dirty)
            {
                cfg.Save();
            }
        }
    }
}
