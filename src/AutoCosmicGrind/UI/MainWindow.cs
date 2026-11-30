using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using System;
using System.Collections.Generic;
using System.Numerics;
using AutoCosmicGrind.Core;
using AutoCosmicGrind.UI.Components;

namespace AutoCosmicGrind.UI;

public class MainWindow : Window
{
    private DateTime sessionStartTime = DateTime.UtcNow;
    private readonly List<string> eventLogs = new();
    private string lastStatusLogged = string.Empty;

    public MainWindow() : base("Auto Cosmic Grind##GrindlessShell", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoCollapse)
    {
        IsOpen = false;
        RespectCloseHotkey = false;
    }

    public override void PreDraw()
    {
        var cfg = Plugin.Config;
        var look = Plugin.GlassworkHost.Look;

        // Dynamic size constraints: compact ribbon vs expanded dashboard
        if (cfg.IsCompact)
        {
            SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(680, 42),
                MaximumSize = new Vector2(900, 42)
            };
            Size = new Vector2(740, 42);
        }
        else
        {
            SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(680, 420),
                MaximumSize = new Vector2(900, 520)
            };
            Size = new Vector2(740, 440);
        }

        WindowChrome.Push(look);
    }

    public override void PostDraw()
    {
        WindowChrome.Pop(Plugin.GlassworkHost.Look);
    }

    public override void Draw()
    {
        var cfg = Plugin.Config;
        var sm = Plugin.StateMachine;
        var look = Plugin.GlassworkHost.Look;
        var dl = ImGui.GetWindowDrawList();
        var winPos = ImGui.GetWindowPos();
        var winSize = ImGui.GetWindowSize();

        // Track state logs
        if (sm.StatusMessage != lastStatusLogged && !string.IsNullOrWhiteSpace(sm.StatusMessage))
        {
            lastStatusLogged = sm.StatusMessage;
            eventLogs.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {lastStatusLogged}");
            if (eventLogs.Count > 40) eventLogs.RemoveAt(eventLogs.Count - 1);
        }

        // Draw outer glass panel
        DrawGlassShell(dl, winPos, winSize, look);

        // 1. Draw Header Ribbon (42px)
        DrawHeaderRibbon(dl, winPos, winSize.X, 42.0f, cfg, sm);

        // 2. If Expanded, Draw Navigation Rail + Page Content + Bottom Action Dock
        if (!cfg.IsCompact)
        {
            float contentTop = winPos.Y + 44.0f;
            float dockHeight = 50.0f;
            float contentHeight = winSize.Y - 44.0f - dockHeight;

            // Nav Rail on Left (52px wide)
            float railWidth = 52.0f;
            DrawNavRail(dl, new Vector2(winPos.X, contentTop), new Vector2(railWidth, contentHeight), cfg);

            // Page Content Area
            float pageX = winPos.X + railWidth + 8.0f;
            float pageWidth = winSize.X - railWidth - 16.0f;
            DrawPageContent(new Vector2(pageX, contentTop + 4.0f), new Vector2(pageWidth, contentHeight - 8.0f), cfg, sm);

            // Bottom Action Dock
            DrawActionDock(dl, new Vector2(winPos.X, winPos.Y + winSize.Y - dockHeight), new Vector2(winSize.X, dockHeight), cfg, sm);
        }
    }

    private void DrawGlassShell(ImDrawListPtr dl, Vector2 pos, Vector2 size, Glasswork.Look look)
    {
        // Dark translucent glass background
        uint bgCol = ImGui.GetColorU32(new Vector4(0.09f, 0.09f, 0.12f, 0.94f));
        uint borderCol = ImGui.GetColorU32(new Vector4(0.35f, 0.35f, 0.40f, 0.35f));
        dl.AddRectFilled(pos, pos + size, bgCol, 8.0f);
        dl.AddRect(pos, pos + size, borderCol, 8.0f, ImDrawFlags.None, 1.0f);
    }

    private void DrawHeaderRibbon(ImDrawListPtr dl, Vector2 pos, float width, float height, Configuration cfg, GatheringStateMachine sm)
    {
        float midY = pos.Y + height * 0.5f;
        float curX = pos.X + 12.0f;

        // App Icon / Sprout Emblem
        dl.AddText(new Vector2(curX, midY - 9.0f), ImGui.GetColorU32(new Vector4(0.95f, 0.45f, 0.65f, 1f)), "🌸");
        curX += 24.0f;

        // Title: Auto Cosmic Grind
        dl.AddText(new Vector2(curX, midY - 9.0f), ImGui.GetColorU32(new Vector4(0.92f, 0.92f, 0.95f, 1f)), "Auto Cosmic Grind");
        curX += 135.0f;

        // Status Pill
        string pillLabel;
        Vector4 pillBg;
        Vector4 pillBorder;
        Vector4 pillText;
        string detailText;

        if (!cfg.IsRunning)
        {
            pillLabel = "Paused";
            pillBg = new Vector4(0.85f, 0.60f, 0.15f, 0.22f);
            pillBorder = new Vector4(0.95f, 0.70f, 0.20f, 0.60f);
            pillText = new Vector4(1.0f, 0.82f, 0.35f, 1.0f);
            detailText = "Paused - Ready";
        }
        else
        {
            switch (sm.CurrentState)
            {
                case BotState.Gathering:
                    pillLabel = "Gathering";
                    pillBg = new Vector4(0.18f, 0.75f, 0.38f, 0.25f);
                    pillBorder = new Vector4(0.25f, 0.90f, 0.48f, 0.65f);
                    pillText = new Vector4(0.40f, 1.0f, 0.60f, 1.0f);
                    detailText = "Extracting cosmic items...";
                    break;
                case BotState.Navigating:
                    pillLabel = "Navigating";
                    pillBg = new Vector4(0.18f, 0.55f, 0.95f, 0.25f);
                    pillBorder = new Vector4(0.30f, 0.70f, 1.0f, 0.65f);
                    pillText = new Vector4(0.45f, 0.85f, 1.0f, 1.0f);
                    detailText = sm.StatusMessage;
                    break;
                default:
                    pillLabel = sm.CurrentState.ToString();
                    pillBg = new Vector4(0.55f, 0.35f, 0.85f, 0.25f);
                    pillBorder = new Vector4(0.70f, 0.50f, 1.0f, 0.60f);
                    pillText = new Vector4(0.85f, 0.70f, 1.0f, 1.0f);
                    detailText = sm.StatusMessage;
                    break;
            }
        }

        // Draw rounded Pill
        Vector2 pillSize = new(ImGui.CalcTextSize(pillLabel).X + 16.0f, 20.0f);
        Vector2 pillMin = new(curX, midY - 10.0f);
        Vector2 pillMax = pillMin + pillSize;

        dl.AddRectFilled(pillMin, pillMax, ImGui.GetColorU32(pillBg), 10.0f);
        dl.AddRect(pillMin, pillMax, ImGui.GetColorU32(pillBorder), 10.0f, ImDrawFlags.None, 1.0f);
        dl.AddText(new Vector2(pillMin.X + 8.0f, midY - 7.0f), ImGui.GetColorU32(pillText), pillLabel);

        curX += pillSize.X + 8.0f;

        // Detail text next to pill
        dl.AddText(new Vector2(curX, midY - 8.0f), ImGui.GetColorU32(new Vector4(0.55f, 0.55f, 0.60f, 1.0f)), detailText);

        // Right side buttons
        float rightX = pos.X + width - 12.0f;

        // Close button (X)
        rightX -= 24.0f;
        ImGui.SetCursorScreenPos(new Vector2(rightX, midY - 11.0f));
        if (ImGui.Button("✕##acgClose", new Vector2(22, 22)))
        {
            IsOpen = false;
        }

        // Expand / Collapse button (▼ / ▲)
        rightX -= 28.0f;
        ImGui.SetCursorScreenPos(new Vector2(rightX, midY - 11.0f));
        string toggleGlyph = cfg.IsCompact ? "▼##acgToggle" : "▲##acgToggle";
        if (ImGui.Button(toggleGlyph, new Vector2(24, 22)))
        {
            cfg.IsCompact = !cfg.IsCompact;
            cfg.Save();
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(cfg.IsCompact ? "Expand full dashboard" : "Collapse to ribbon bar");
        }

        // Quick Play/Pause button
        rightX -= 28.0f;
        ImGui.SetCursorScreenPos(new Vector2(rightX, midY - 11.0f));
        string playPauseGlyph = cfg.IsRunning ? "⏸##acgPlayPause" : "▶##acgPlayPause";
        Vector4 playColor = cfg.IsRunning ? new Vector4(0.85f, 0.35f, 0.35f, 0.8f) : new Vector4(0.20f, 0.70f, 0.35f, 0.8f);
        ImGui.PushStyleColor(ImGuiCol.Button, playColor);
        if (ImGui.Button(playPauseGlyph, new Vector2(24, 22)))
        {
            cfg.IsRunning = !cfg.IsRunning;
            cfg.Save();
            if (!cfg.IsRunning) Plugin.Vnavmesh.Stop();
        }
        ImGui.PopStyleColor();

        // Shards / Extraction Counter Chip
        rightX -= 120.0f;
        Vector2 chipMin = new(rightX, midY - 10.0f);
        Vector2 chipMax = chipMin + new Vector2(112.0f, 20.0f);
        dl.AddRectFilled(chipMin, chipMax, ImGui.GetColorU32(new Vector4(0.14f, 0.14f, 0.18f, 0.75f)), 10.0f);
        dl.AddRect(chipMin, chipMax, ImGui.GetColorU32(new Vector4(0.4f, 0.4f, 0.48f, 0.3f)), 10.0f);
        string countText = $"✦ {cfg.TotalNodesGathered}n / {cfg.TotalItemsGathered}i";
        dl.AddText(new Vector2(chipMin.X + 8.0f, midY - 7.0f), ImGui.GetColorU32(new Vector4(0.85f, 0.75f, 0.45f, 1f)), countText);
    }

    private void DrawNavRail(ImDrawListPtr dl, Vector2 pos, Vector2 size, Configuration cfg)
    {
        // Vertical divider line
        dl.AddLine(new Vector2(pos.X + size.X, pos.Y), new Vector2(pos.X + size.X, pos.Y + size.Y), ImGui.GetColorU32(new Vector4(0.25f, 0.25f, 0.30f, 0.4f)));

        float btnSize = 36.0f;
        float curY = pos.Y + 8.0f;

        string[] tabLabels = { "⛏", "⚙", "📜" };
        string[] tabTooltips = { "Gathering Dashboard", "Navigation & GP Settings", "Session Activity Log" };

        for (int i = 0; i < tabLabels.Length; i++)
        {
            bool isSelected = cfg.SelectedPage == i;
            Vector4 btnCol = isSelected ? new Vector4(0.84f, 0.48f, 0.24f, 0.4f) : new Vector4(0.15f, 0.15f, 0.18f, 0.3f);
            ImGui.PushStyleColor(ImGuiCol.Button, btnCol);

            ImGui.SetCursorScreenPos(new Vector2(pos.X + 8.0f, curY));
            if (ImGui.Button($"{tabLabels[i]}##NavTab_{i}", new Vector2(btnSize, btnSize)))
            {
                cfg.SelectedPage = i;
                cfg.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(tabTooltips[i]);
            }

            ImGui.PopStyleColor();
            curY += btnSize + 8.0f;
        }
    }

    private void DrawPageContent(Vector2 pos, Vector2 size, Configuration cfg, GatheringStateMachine sm)
    {
        ImGui.SetCursorScreenPos(pos);
        ImGui.BeginChild("##PageContentArea", size, false);

        switch (cfg.SelectedPage)
        {
            case 0:
                DrawGrindPage(cfg, sm);
                break;
            case 1:
                DrawSettingsPage(cfg, sm);
                break;
            case 2:
                DrawLogPage();
                break;
        }

        ImGui.EndChild();
    }

    private void DrawGrindPage(Configuration cfg, GatheringStateMachine sm)
    {
        var accent = cfg.AccentColor;

        // Metric Tiles Row
        float availW = ImGui.GetContentRegionAvail().X;
        var cardSize = new Vector2((availW - 16.0f) / 3.0f, 58.0f);

        MetricTile.Draw("Nodes Farmed", cfg.TotalNodesGathered.ToString(), "Session Total", cardSize, accent);
        ImGui.SameLine();
        MetricTile.Draw("Items Extracted", cfg.TotalItemsGathered.ToString(), "Extraction Count", cardSize, accent);
        ImGui.SameLine();

        string meshStatus = Plugin.Vnavmesh.IsAvailable ? "Nav Ready" : "Nav Offline";
        Vector4 meshColor = Plugin.Vnavmesh.IsAvailable ? new Vector4(0.2f, 0.9f, 0.4f, 1f) : new Vector4(0.9f, 0.3f, 0.3f, 1f);
        MetricTile.Draw("3D vnavmesh", meshStatus, Plugin.Vnavmesh.IsMoving ? "In Flight" : "Idle", cardSize, meshColor);

        ImGui.Spacing();

        // Active Target Node Card
        var player = Plugin.Objects.LocalPlayer;
        Vector2 targetCardSize = new(availW, 68.0f);
        var cur = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();

        dl.AddRectFilled(cur, cur + targetCardSize, ImGui.GetColorU32(new Vector4(0.12f, 0.12f, 0.16f, 0.70f)), 6.0f);
        dl.AddRect(cur, cur + targetCardSize, ImGui.GetColorU32(new Vector4(accent.X, accent.Y, accent.Z, 0.35f)), 6.0f);

        dl.AddText(cur + new Vector2(10, 8), ImGui.GetColorU32(new Vector4(0.6f, 0.6f, 0.65f, 1f)), "ACTIVE COSMIC NODE TARGET");

        if (sm.CurrentTargetNode != null)
        {
            float dist = player != null ? Vector3.Distance(player.Position, sm.CurrentTargetNode.Position) : 0f;
            dl.AddText(cur + new Vector2(10, 26), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f)), sm.CurrentTargetNode.Name.TextValue);
            dl.AddText(cur + new Vector2(10, 46), ImGui.GetColorU32(accent), $"Distance: {dist:F1}m  |  Pos: ({sm.CurrentTargetNode.Position.X:F0}, {sm.CurrentTargetNode.Position.Y:F0}, {sm.CurrentTargetNode.Position.Z:F0})");
        }
        else
        {
            dl.AddText(cur + new Vector2(10, 32), ImGui.GetColorU32(new Vector4(0.6f, 0.6f, 0.65f, 1f)), "Scanning cosmic field... (Stand by)");
        }
        ImGui.Dummy(targetCardSize);

        ImGui.Spacing();

        // Player Status strip
        if (player != null)
        {
            ImGui.TextDisabled("Local Character:");
            ImGui.SameLine();
            string hookStatus = player.ClassJob.RowId == 18 ? (Plugin.AutoHook.IsInstalled ? " · [AutoHook Linked]" : " · [AutoHook Standby]") : "";
            ImGui.TextUnformatted($"{player.Name} | GP: {player.CurrentGp}/{player.MaxGp} | Job: {player.ClassJob.ValueNullable?.Abbreviation ?? player.ClassJob.RowId.ToString()}{hookStatus}");
        }
    }

    private void DrawSettingsPage(Configuration cfg, GatheringStateMachine sm)
    {
        bool dirty = false;

        ImGui.TextColored(cfg.AccentColor, "Cosmic Route & Filter Configuration");
        ImGui.Separator();
        ImGui.Spacing();

        string filter = cfg.TargetItemFilter;
        if (ImGui.InputText("Target Item / Node Filter", ref filter, 64))
        {
            cfg.TargetItemFilter = filter;
            dirty = true;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Filter node name by substring. Leave blank to harvest all cosmic nodes.");

        float radius = cfg.NodeSearchRadius;
        if (ImGui.SliderFloat("Node Scan Radius", ref radius, 20f, 400f, "%.0f meters"))
        {
            cfg.NodeSearchRadius = radius;
            dirty = true;
        }

        bool autoFly = cfg.AutoFly;
        if (ImGui.Checkbox("3D Flight Navigation (vnavmesh)", ref autoFly))
        {
            cfg.AutoFly = autoFly;
            dirty = true;
        }

        ImGui.Spacing();
        ImGui.TextColored(cfg.AccentColor, "GP & Action Optimization");
        ImGui.Separator();

        bool useYield = cfg.UseYieldSkills;
        if (ImGui.Checkbox("Automate Yield Skills (King's Yield II / Blessed Harvest II)", ref useYield))
        {
            cfg.UseYieldSkills = useYield;
            dirty = true;
        }

        if (cfg.UseYieldSkills)
        {
            int minGp = cfg.MinGpForYield;
            if (ImGui.SliderInt("Minimum GP Threshold", ref minGp, 100, 800, "%d GP"))
            {
                cfg.MinGpForYield = minGp;
                dirty = true;
            }
        }

        bool stopInv = cfg.StopOnInventoryFull;
        if (ImGui.Checkbox("Stop automation when inventory is full", ref stopInv))
        {
            cfg.StopOnInventoryFull = stopInv;
            dirty = true;
        }

        ImGui.Spacing();
        ImGui.TextColored(cfg.AccentColor, "AutoHook & Fisher (FSH) Integration");
        ImGui.Separator();

        bool autoHookEnabled = cfg.EnableAutoHookIntegration;
        if (ImGui.Checkbox("Enable AutoHook Integration", ref autoHookEnabled))
        {
            cfg.EnableAutoHookIntegration = autoHookEnabled;
            dirty = true;
        }

        if (Plugin.AutoHook.IsInstalled)
        {
            ImGui.TextColored(new Vector4(0.2f, 0.9f, 0.4f, 1f), "✓ AutoHook detected — AutoCast, Hooking, and AutoGig active.");
        }
        else
        {
            ImGui.TextDisabled("AutoHook is not currently active.");
        }

        ImGui.Spacing();
        if (ImGui.Button("Clear Node Blacklist"))
        {
            sm.Tracker.ClearBlacklist();
            Plugin.Chat.Print("[Auto Cosmic Grind] Node blacklist cleared.");
        }
        ImGui.SameLine();
        if (ImGui.Button("Reset Session Telemetry"))
        {
            cfg.TotalNodesGathered = 0;
            cfg.TotalItemsGathered = 0;
            dirty = true;
        }

        if (dirty) cfg.Save();
    }

    private void DrawLogPage()
    {
        ImGui.TextDisabled("Recent Automation Events:");
        ImGui.Spacing();

        ImGui.BeginChild("##LogEventList", new Vector2(0, 0), true);
        foreach (var log in eventLogs)
        {
            ImGui.TextUnformatted(log);
        }
        ImGui.EndChild();
    }

    private void DrawActionDock(ImDrawListPtr dl, Vector2 pos, Vector2 size, Configuration cfg, GatheringStateMachine sm)
    {
        // Top divider for dock
        dl.AddLine(pos, pos + new Vector2(size.X, 0), ImGui.GetColorU32(new Vector4(0.25f, 0.25f, 0.30f, 0.5f)));

        float btnWidth = size.X - 24.0f;
        float btnHeight = 36.0f;
        ImGui.SetCursorScreenPos(new Vector2(pos.X + 12.0f, pos.Y + 7.0f));

        if (cfg.IsRunning)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.72f, 0.22f, 0.22f, 0.88f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.88f, 0.30f, 0.30f, 0.95f));
            if (ImGui.Button("⏸  PAUSE COSMIC GATHERING##DockHeroStop", new Vector2(btnWidth, btnHeight)))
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
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.18f, 0.65f, 0.35f, 0.90f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.25f, 0.82f, 0.45f, 1.0f));
            if (ImGui.Button("▶  START COSMIC GRIND##DockHeroStart", new Vector2(btnWidth, btnHeight)))
            {
                cfg.IsRunning = true;
                cfg.Save();
                Plugin.Chat.Print("[Auto Cosmic Grind] Started cosmic gathering loop.");
            }
            ImGui.PopStyleColor(2);
        }
    }
}
