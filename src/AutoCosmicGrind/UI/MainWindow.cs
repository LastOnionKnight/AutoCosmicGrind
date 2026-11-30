using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using System;
using System.Collections.Generic;
using System.Linq;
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

        if (cfg.IsCompact)
        {
            Flags |= ImGuiWindowFlags.AlwaysAutoResize;
            SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(600, 44),
                MaximumSize = new Vector2(1200, 44)
            };
            ImGui.SetNextWindowSize(new Vector2(Size?.X ?? 740, 44), ImGuiCond.Always);
        }
        else
        {
            Flags &= ~ImGuiWindowFlags.AlwaysAutoResize;
            SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(720, 480),
                MaximumSize = new Vector2(1000, 650)
            };
            ImGui.SetNextWindowSize(new Vector2(780, 500), ImGuiCond.Appearing);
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

        // Draw outer glass panel (strictly 44px when compact)
        var shellSize = cfg.IsCompact ? new Vector2(winSize.X, 44.0f) : winSize;
        DrawGlassShell(dl, winPos, shellSize, look);

        // 1. Draw Header Ribbon (44px)
        DrawHeaderRibbon(dl, winPos, winSize.X, 44.0f, cfg, sm);

        // 2. If Expanded, Draw Navigation Rail + Page Content + Bottom Action Dock
        if (!cfg.IsCompact)
        {
            float contentTop = winPos.Y + 46.0f;
            float dockHeight = 48.0f;
            float contentHeight = winSize.Y - 46.0f - dockHeight;

            // Nav Rail on Left (52px wide)
            float railWidth = 52.0f;
            DrawNavRail(dl, new Vector2(winPos.X, contentTop), new Vector2(railWidth, contentHeight), cfg);

            // Page Content Area
            float pageX = winPos.X + railWidth + 12.0f;
            float pageWidth = winSize.X - railWidth - 24.0f;
            DrawPageContent(new Vector2(pageX, contentTop + 4.0f), new Vector2(pageWidth, contentHeight - 8.0f), cfg, sm);

            // Bottom Action Dock (matches Auto FATE Grind dock)
            DrawActionDock(dl, new Vector2(winPos.X, winPos.Y + winSize.Y - dockHeight), new Vector2(winSize.X, dockHeight), cfg, sm);
        }
    }

    private void DrawGlassShell(ImDrawListPtr dl, Vector2 pos, Vector2 size, Glasswork.Look look)
    {
        uint bgCol = ImGui.GetColorU32(new Vector4(0.08f, 0.08f, 0.11f, 0.95f));
        uint borderCol = ImGui.GetColorU32(new Vector4(0.32f, 0.32f, 0.38f, 0.40f));
        dl.AddRectFilled(pos, pos + size, bgCol, 8.0f);
        dl.AddRect(pos, pos + size, borderCol, 8.0f, ImDrawFlags.None, 1.0f);
    }

    private void DrawHeaderRibbon(ImDrawListPtr dl, Vector2 pos, float width, float height, Configuration cfg, GatheringStateMachine sm)
    {
        float midY = pos.Y + height * 0.5f;
        float curX = pos.X + 12.0f;

        // App Icon Emblem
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

        Vector2 pillSize = new(ImGui.CalcTextSize(pillLabel).X + 16.0f, 20.0f);
        Vector2 pillMin = new(curX, midY - 10.0f);
        Vector2 pillMax = pillMin + pillSize;

        dl.AddRectFilled(pillMin, pillMax, ImGui.GetColorU32(pillBg), 10.0f);
        dl.AddRect(pillMin, pillMax, ImGui.GetColorU32(pillBorder), 10.0f, ImDrawFlags.None, 1.0f);
        dl.AddText(new Vector2(pillMin.X + 8.0f, midY - 7.0f), ImGui.GetColorU32(pillText), pillLabel);

        curX += pillSize.X + 8.0f;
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
        rightX -= 124.0f;
        Vector2 chipMin = new(rightX, midY - 10.0f);
        Vector2 chipMax = chipMin + new Vector2(116.0f, 20.0f);
        dl.AddRectFilled(chipMin, chipMax, ImGui.GetColorU32(new Vector4(0.14f, 0.14f, 0.18f, 0.75f)), 10.0f);
        dl.AddRect(chipMin, chipMax, ImGui.GetColorU32(new Vector4(0.4f, 0.4f, 0.48f, 0.3f)), 10.0f);
        string countText = $"✦ {cfg.TotalNodesGathered}n / {cfg.TotalItemsGathered}i";
        dl.AddText(new Vector2(chipMin.X + 8.0f, midY - 7.0f), ImGui.GetColorU32(new Vector4(0.85f, 0.75f, 0.45f, 1f)), countText);

        // Stellar Mission Quick Action on Ribbon
        if (Plugin.StellarMissions.IsWKSMissionAddonOpen || Plugin.StellarMissions.ActiveMissionId != 0)
        {
            if (Plugin.StellarMissions.ActiveMissionId != 0)
            {
                rightX -= 180.0f;
                Vector2 missionChipMin = new(rightX, midY - 10.0f);
                Vector2 missionChipMax = missionChipMin + new Vector2(172.0f, 20.0f);
                dl.AddRectFilled(missionChipMin, missionChipMax, ImGui.GetColorU32(new Vector4(0.20f, 0.45f, 0.85f, 0.30f)), 10.0f);
                dl.AddRect(missionChipMin, missionChipMax, ImGui.GetColorU32(new Vector4(0.35f, 0.65f, 1.0f, 0.60f)), 10.0f);
                string mText = $"🎣 {Plugin.StellarMissions.ActiveMissionName} ({Plugin.StellarMissions.ActiveMissionScore})";
                dl.AddText(new Vector2(missionChipMin.X + 6.0f, midY - 7.0f), ImGui.GetColorU32(new Vector4(0.60f, 0.85f, 1.0f, 1.0f)), mText);
            }
            else
            {
                rightX -= 95.0f;
                ImGui.SetCursorScreenPos(new Vector2(rightX, midY - 11.0f));
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.60f, 0.95f, 0.85f));
                if (ImGui.Button("Initiate##ribbonWks", new Vector2(90, 22)))
                {
                    Plugin.StellarMissions.InitiateMission(1663);
                    cfg.IsRunning = true;
                    cfg.Save();
                }
                ImGui.PopStyleColor();
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip("Initiate Emerald Springs Specimen Survey and start Auto Cosmic Grind");
                }
            }
        }
    }

    private void DrawNavRail(ImDrawListPtr dl, Vector2 pos, Vector2 size, Configuration cfg)
    {
        dl.AddLine(new Vector2(pos.X + size.X, pos.Y), new Vector2(pos.X + size.X, pos.Y + size.Y), ImGui.GetColorU32(new Vector4(0.22f, 0.22f, 0.28f, 0.45f)));

        float btnSize = 36.0f;
        float curY = pos.Y + 8.0f;

        string[] tabLabels = { "⛏", "✦", "⚙", "🔌", "📜", "ℹ" };
        string[] tabTooltips = { "Gathering Dashboard", "Stellar Missions & Turn-In", "Settings & GP Optimization", "Assistant Plugins & Ecosystem", "Session Activity Log", "About & Controls" };

        for (int i = 0; i < tabLabels.Length; i++)
        {
            bool isSelected = cfg.SelectedPage == i;
            Vector4 btnCol = isSelected ? new Vector4(0.84f, 0.48f, 0.24f, 0.45f) : new Vector4(0.14f, 0.14f, 0.18f, 0.3f);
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
                DrawMissionsPage(cfg, sm);
                break;
            case 2:
                DrawSettingsPage(cfg, sm);
                break;
            case 3:
                DrawPluginsPage();
                break;
            case 4:
                DrawLogPage();
                break;
            case 5:
                DrawAboutPage();
                break;
        }

        ImGui.EndChild();
    }

    private void DrawGrindPage(Configuration cfg, GatheringStateMachine sm)
    {
        var accent = cfg.AccentColor;
        float availW = ImGui.GetContentRegionAvail().X;

        // Tribal Lifecycle Status Strip (Accept -> Fly -> Gather -> Turn In -> Next)
        DrawTribalLifecycleStrip(sm.CurrentState, availW);
        ImGui.Spacing();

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

        // Stellar Missions Card (Cosmic Exploration)
        Vector2 missionCardSize = new(availW, 64.0f);
        var mCur = ImGui.GetCursorScreenPos();
        dl.AddRectFilled(mCur, mCur + missionCardSize, ImGui.GetColorU32(new Vector4(0.10f, 0.12f, 0.18f, 0.75f)), 6.0f);
        dl.AddRect(mCur, mCur + missionCardSize, ImGui.GetColorU32(new Vector4(0.25f, 0.55f, 0.95f, 0.40f)), 6.0f);

        dl.AddText(mCur + new Vector2(10, 6), ImGui.GetColorU32(new Vector4(0.40f, 0.70f, 1.0f, 1f)), "STELLAR MISSIONS (COSMIC EXPLORATION)");

        string activeMission = Plugin.StellarMissions.ActiveMissionName;
        uint score = Plugin.StellarMissions.ActiveMissionScore;
        dl.AddText(mCur + new Vector2(10, 24), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f)), $"Mission: {activeMission}  |  Score: {score}");
        dl.AddText(mCur + new Vector2(10, 42), ImGui.GetColorU32(new Vector4(0.6f, 0.75f, 0.9f, 1f)), "Auxesia Waters (Emerald Springs): (-685.5, 57.1, 448.2)  |  AutoHook: Ready");

        // Initiate button inside mission card
        if (Plugin.StellarMissions.ActiveMissionId == 0)
        {
            ImGui.SetCursorScreenPos(mCur + new Vector2(availW - 140.0f, 18.0f));
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.55f, 0.90f, 0.85f));
            if (ImGui.Button("Initiate Mission##cardInit", new Vector2(130, 28)))
            {
                Plugin.StellarMissions.InitiateMission(1663);
                cfg.IsRunning = true;
                cfg.Save();
            }
            ImGui.PopStyleColor();
        }
        ImGui.Dummy(missionCardSize);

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

    private void DrawMissionsPage(Configuration cfg, GatheringStateMachine sm)
    {
        bool dirty = false;
        var accent = cfg.AccentColor;
        float availW = ImGui.GetContentRegionAvail().X;

        ImGui.TextColored(accent, "Tribal-Style Autonomous Loop (Dawntrail Cosmic Exploration)");
        ImGui.Separator();
        ImGui.Spacing();

        // 1. Visual Lifecycle Pipeline (Accept -> Fly -> Gather -> Turn In -> Next)
        DrawTribalLifecycleStrip(sm.CurrentState, availW);
        ImGui.Spacing();

        // Active Mission Overview Card
        var cur = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        Vector2 cardSize = new(availW, 88.0f);
        dl.AddRectFilled(cur, cur + cardSize, ImGui.GetColorU32(new Vector4(0.10f, 0.12f, 0.18f, 0.75f)), 6.0f);
        dl.AddRect(cur, cur + cardSize, ImGui.GetColorU32(new Vector4(0.25f, 0.55f, 0.95f, 0.40f)), 6.0f);

        dl.AddText(cur + new Vector2(10, 8), ImGui.GetColorU32(new Vector4(0.40f, 0.70f, 1.0f, 1f)), "ACTIVE MISSION STATUS");

        ushort activeId = Plugin.StellarMissions.ActiveMissionId;
        string mName = Plugin.StellarMissions.ActiveMissionName;
        uint score = Plugin.StellarMissions.ActiveMissionScore;

        if (activeId != 0)
        {
            dl.AddText(cur + new Vector2(10, 28), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f)), $"✦ {mName} (ID: {activeId})");
            dl.AddText(cur + new Vector2(10, 48), ImGui.GetColorU32(new Vector4(0.85f, 0.75f, 0.45f, 1f)), $"Current Score: {score}  |  Loop State: {sm.CurrentState}  |  Completed: {cfg.TotalMissionsCompleted}");
            dl.AddText(cur + new Vector2(10, 68), ImGui.GetColorU32(new Vector4(0.6f, 0.75f, 0.9f, 1f)), $"Status: {sm.StatusMessage}");
        }
        else
        {
            dl.AddText(cur + new Vector2(10, 30), ImGui.GetColorU32(new Vector4(0.7f, 0.7f, 0.75f, 1f)), $"No active Stellar Mission. Total Surveys Completed: {cfg.TotalMissionsCompleted}");
            dl.AddText(cur + new Vector2(10, 52), ImGui.GetColorU32(new Vector4(0.5f, 0.5f, 0.55f, 1f)), "Auto Cosmic Grind automatically paths to the objective upon accepting any mission.");
        }
        ImGui.Dummy(cardSize);

        ImGui.Spacing();
        ImGui.TextColored(accent, "Tribal Daily Automation Parameters");
        ImGui.Separator();

        bool continuous = cfg.ContinuousLoop;
        if (ImGui.Checkbox("Continuous Autonomous Loop (Auto-Accept -> Fly -> Gather -> Turn In -> Next)", ref continuous))
        {
            cfg.ContinuousLoop = continuous;
            dirty = true;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Runs back-to-back missions continuously like an allied society beast tribe daily loop.");

        bool autoAccept = cfg.AutoAcceptMissions;
        if (ImGui.Checkbox("Auto-Accept Missions when Counter is Open", ref autoAccept))
        {
            cfg.AutoAcceptMissions = autoAccept;
            dirty = true;
        }

        bool autoTurnin = cfg.AutoTurnInMission;
        if (ImGui.Checkbox("Auto-Turn In upon Completion (ReportMission)", ref autoTurnin))
        {
            cfg.AutoTurnInMission = autoTurnin;
            dirty = true;
        }

        bool returnBase = cfg.ReturnToBaseAfterTurnIn;
        if (ImGui.Checkbox("Return to Base Mission Counter after Turn-In", ref returnBase))
        {
            cfg.ReturnToBaseAfterTurnIn = returnBase;
            dirty = true;
        }

        int maxMissions = cfg.MaxMissionsToRun;
        if (ImGui.SliderInt("Mission Session Limit (0 = Infinite)", ref maxMissions, 0, 50))
        {
            cfg.MaxMissionsToRun = maxMissions;
            dirty = true;
        }

        ImGui.Spacing();
        ImGui.TextColored(accent, "Mission Tier Priorities");
        ImGui.Separator();

        bool priA = cfg.PriorityClassA;
        if (ImGui.Checkbox("Class A (Lv. 100)##priA", ref priA)) { cfg.PriorityClassA = priA; dirty = true; }
        ImGui.SameLine(160);
        bool priB = cfg.PriorityClassB;
        if (ImGui.Checkbox("Class B (Lv. 90)##priB", ref priB)) { cfg.PriorityClassB = priB; dirty = true; }
        ImGui.SameLine(320);
        bool priC = cfg.PriorityClassC;
        if (ImGui.Checkbox("Class C (Lv. 50)##priC", ref priC)) { cfg.PriorityClassC = priC; dirty = true; }
        ImGui.SameLine(480);
        bool priD = cfg.PriorityClassD;
        if (ImGui.Checkbox("Class D (Lv. 10)##priD", ref priD)) { cfg.PriorityClassD = priD; dirty = true; }

        ImGui.Spacing();
        ImGui.TextColored(accent, "Manual Mission Controls");
        ImGui.Separator();
        ImGui.Spacing();

        if (ImGui.Button("Initiate Emerald Springs (FSH 100)##btnInit1663", new Vector2(240, 28)))
        {
            Plugin.StellarMissions.InitiateMission(1663);
            cfg.IsRunning = true;
            dirty = true;
        }
        ImGui.SameLine();

        if (ImGui.Button("Turn In Current Mission Now##btnReportNow", new Vector2(200, 28)))
        {
            Plugin.StellarMissions.ReportMission();
        }
        ImGui.SameLine();

        if (ImGui.Button("Path to Base Counter##btnNavBase", new Vector2(180, 28)))
        {
            Plugin.Vnavmesh.MoveTo(StellarMissionHandler.AuxesiaBaseSpot, fly: cfg.AutoFly);
        }

        if (dirty) cfg.Save();
    }

    private void DrawTribalLifecycleStrip(BotState state, float width)
    {
        string[] steps = { "1. ACCEPT", "2. FLY TO DEST", "3. GATHER / FISH", "4. TURN IN", "5. NEXT" };
        int activeStep = state switch
        {
            BotState.Scanning or BotState.Idle => 0,
            BotState.Navigating => 1,
            BotState.Interacting or BotState.Gathering => 2,
            BotState.TurningIn or BotState.ReturningToBase => 3,
            BotState.PostGatherDelay => 4,
            _ => -1
        };

        float pillW = (width - 24.0f) / 5.0f;
        float h = 26.0f;
        var startPos = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();

        for (int i = 0; i < steps.Length; i++)
        {
            Vector2 pMin = startPos + new Vector2(i * (pillW + 6.0f), 0);
            Vector2 pMax = pMin + new Vector2(pillW, h);

            bool isActive = i == activeStep;
            uint bgCol = isActive ? ImGui.GetColorU32(new Vector4(0.20f, 0.70f, 0.40f, 0.35f)) : ImGui.GetColorU32(new Vector4(0.12f, 0.12f, 0.16f, 0.50f));
            uint borderCol = isActive ? ImGui.GetColorU32(new Vector4(0.30f, 0.90f, 0.50f, 0.90f)) : ImGui.GetColorU32(new Vector4(0.25f, 0.25f, 0.30f, 0.35f));
            uint textCol = isActive ? ImGui.GetColorU32(new Vector4(0.40f, 1.0f, 0.60f, 1f)) : ImGui.GetColorU32(new Vector4(0.55f, 0.55f, 0.60f, 0.8f));

            dl.AddRectFilled(pMin, pMax, bgCol, 4.0f);
            dl.AddRect(pMin, pMax, borderCol, 4.0f);

            var sz = ImGui.CalcTextSize(steps[i]);
            dl.AddText(pMin + new Vector2((pillW - sz.X) * 0.5f, (h - sz.Y) * 0.5f), textCol, steps[i]);
        }
        ImGui.Dummy(new Vector2(width, h));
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

    private void DrawPluginsPage()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.95f, 0.98f, 1f), "Plugins");

        bool vnavInstalled = IsPluginLoaded("vnavmesh");
        bool hookInstalled = IsPluginLoaded("AutoHook");
        bool textInstalled = IsPluginLoaded("TextAdvance");
        bool pandoraInstalled = IsPluginLoaded("PandorasBox");
        bool buddyInstalled = IsPluginLoaded("GatherBuddy");

        bool allRequired = vnavInstalled;

        if (allRequired)
        {
            ImGui.TextColored(new Vector4(0.25f, 0.85f, 0.45f, 1f), "All required plugins are installed and loaded.");
        }
        else
        {
            ImGui.TextColored(new Vector4(0.95f, 0.65f, 0.25f, 1f), "vnavmesh is required for 3D flight and pathfinding.");
        }

        ImGui.Spacing();

        // 1. vnavmesh [REQUIRED]
        DrawAssistantPluginCard(
            "vnavmesh",
            "REQUIRED",
            new Vector4(0.55f, 0.35f, 0.85f, 1f),
            "3D pathfinding and flight movement to cosmic gathering nodes and fishing spots.",
            "https://puni.sh/api/repository/veyn",
            vnavInstalled);

        // 2. AutoHook [RECOMMENDED (FSH)]
        DrawAssistantPluginCard(
            "AutoHook",
            "RECOMMENDED (FSH)",
            new Vector4(0.35f, 0.55f, 0.85f, 1f),
            "Auto-cast, hook presets, mooching, GP skills, cordials, and auto-gig spearfishing for Fisher.",
            "https://puni.sh/api/repository/veyn",
            hookInstalled);

        // 3. TextAdvance [RECOMMENDED]
        DrawAssistantPluginCard(
            "TextAdvance",
            "RECOMMENDED",
            new Vector4(0.35f, 0.55f, 0.85f, 1f),
            "Talk-skip during Cosmic Exploration NPC interactions, quest dialog, and mission turn-ins.",
            "https://raw.githubusercontent.com/NightmareXIV/MyDalamudPlugins/raw/main/pluginmaster.json",
            textInstalled);

        // 4. PandorasBox [RECOMMENDED]
        DrawAssistantPluginCard(
            "PandorasBox",
            "RECOMMENDED",
            new Vector4(0.35f, 0.55f, 0.85f, 1f),
            "Fast gathering node interaction, auto-mount, auto-sprint, and lifestyle automation.",
            "https://puni.sh/api/repository/veyn",
            pandoraInstalled);

        // 5. GatherBuddy [RECOMMENDED]
        DrawAssistantPluginCard(
            "GatherBuddy",
            "RECOMMENDED",
            new Vector4(0.35f, 0.55f, 0.85f, 1f),
            "Cosmic node discovery, weather forecasts, gathering window alerts, and spearfishing overlays.",
            "https://raw.githubusercontent.com/Ottermandias/SeaOfStars/main/repo.json",
            buddyInstalled);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextDisabled("Install adds the plugin's source repository to Dalamud and queues an install. If one-click install fails\n(URL drift, network), right-click a plugin name to copy its repo URL and add it manually via /xlsettings -> Experimental -> Custom Plugin Repositories.");
    }

    private void DrawAssistantPluginCard(string name, string badge, Vector4 badgeColor, string description, string repoUrl, bool isInstalled)
    {
        float availW = ImGui.GetContentRegionAvail().X;
        Vector2 cardSize = new(availW, 56.0f);
        var cur = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();

        // Card background
        dl.AddRectFilled(cur, cur + cardSize, ImGui.GetColorU32(new Vector4(0.12f, 0.12f, 0.16f, 0.65f)), 6.0f);
        dl.AddRect(cur, cur + cardSize, ImGui.GetColorU32(new Vector4(0.24f, 0.24f, 0.30f, 0.40f)), 6.0f);

        // Left Icon Badge (circle with checkmark or dash)
        Vector2 iconCenter = cur + new Vector2(24.0f, cardSize.Y * 0.5f);
        if (isInstalled)
        {
            dl.AddCircleFilled(iconCenter, 11.0f, ImGui.GetColorU32(new Vector4(0.18f, 0.65f, 0.35f, 0.25f)), 32);
            dl.AddCircle(iconCenter, 11.0f, ImGui.GetColorU32(new Vector4(0.25f, 0.85f, 0.45f, 0.85f)), 32, 1.5f);
            dl.AddText(iconCenter - new Vector2(5f, 7f), ImGui.GetColorU32(new Vector4(0.25f, 0.85f, 0.45f, 1f)), "✓");
        }
        else
        {
            dl.AddCircleFilled(iconCenter, 11.0f, ImGui.GetColorU32(new Vector4(0.35f, 0.35f, 0.40f, 0.20f)), 32);
            dl.AddCircle(iconCenter, 11.0f, ImGui.GetColorU32(new Vector4(0.6f, 0.6f, 0.65f, 0.6f)), 32, 1.5f);
            dl.AddText(iconCenter - new Vector2(3f, 7f), ImGui.GetColorU32(new Vector4(0.6f, 0.6f, 0.65f, 1f)), "!");
        }

        // Plugin Name
        float textX = cur.X + 46.0f;
        dl.AddText(new Vector2(textX, cur.Y + 9.0f), ImGui.GetColorU32(new Vector4(0.92f, 0.92f, 0.96f, 1f)), name);

        // Badge pill
        float nameWidth = ImGui.CalcTextSize(name).X;
        Vector2 badgePos = new(textX + nameWidth + 8.0f, cur.Y + 8.0f);
        Vector2 badgeTextSize = ImGui.CalcTextSize(badge);
        Vector2 badgePillSize = badgeTextSize + new Vector2(10.0f, 4.0f);

        dl.AddRectFilled(badgePos, badgePos + badgePillSize, ImGui.GetColorU32(new Vector4(badgeColor.X, badgeColor.Y, badgeColor.Z, 0.22f)), 4.0f);
        dl.AddRect(badgePos, badgePos + badgePillSize, ImGui.GetColorU32(new Vector4(badgeColor.X, badgeColor.Y, badgeColor.Z, 0.55f)), 4.0f);
        dl.AddText(badgePos + new Vector2(5.0f, 2.0f), ImGui.GetColorU32(badgeColor), badge);

        // Description
        dl.AddText(new Vector2(textX, cur.Y + 30.0f), ImGui.GetColorU32(new Vector4(0.58f, 0.58f, 0.64f, 1f)), description);

        // Right side Status
        if (isInstalled)
        {
            string instLabel = "✓ Installed";
            float instW = ImGui.CalcTextSize(instLabel).X;
            dl.AddText(new Vector2(cur.X + cardSize.X - instW - 14.0f, cur.Y + cardSize.Y * 0.5f - 8.0f), ImGui.GetColorU32(new Vector4(0.25f, 0.85f, 0.45f, 1f)), instLabel);
        }
        else
        {
            ImGui.SetCursorScreenPos(new Vector2(cur.X + cardSize.X - 100.0f, cur.Y + 14.0f));
            if (ImGui.Button($"Copy Repo##{name}", new Vector2(88, 26)))
            {
                ImGui.SetClipboardText(repoUrl);
                Plugin.Chat.Print($"[Auto Cosmic Grind] Copied {name} repository URL to clipboard!");
            }
        }

        ImGui.Dummy(cardSize);
        ImGui.Spacing();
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

    private void DrawAboutPage()
    {
        ImGui.TextColored(Plugin.Config.AccentColor, "Auto Cosmic Grind (/acg)");
        ImGui.TextDisabled("Autonomous Gathering & Lifestyle Loop for Dawntrail Cosmic Exploration");
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.BulletText("Chat Commands: /acg (toggle), /acg start, /acg stop, /acg status");
        ImGui.BulletText("Compatible Disciples of the Land: Miner (MIN), Botanist (BTN), Fisher (FSH)");
        ImGui.BulletText("Pathfinding: Powered by vnavmesh 3D navmesh and flight raycasting");
        ImGui.BulletText("Fishing & Spearfishing: Seamlessly orchestrates with AutoHook");
        ImGui.BulletText("Developed by The Last Onion Knight");
    }

    private void DrawActionDock(ImDrawListPtr dl, Vector2 pos, Vector2 size, Configuration cfg, GatheringStateMachine sm)
    {
        dl.AddLine(pos, pos + new Vector2(size.X, 0), ImGui.GetColorU32(new Vector4(0.22f, 0.22f, 0.28f, 0.45f)));

        float midY = pos.Y + size.Y * 0.5f;

        // Status Indicator Dot (Left)
        Vector4 dotColor = cfg.IsRunning
            ? (sm.CurrentState == BotState.Gathering ? new Vector4(0.2f, 0.9f, 0.4f, 1f) : new Vector4(0.3f, 0.7f, 1f, 1f))
            : new Vector4(0.85f, 0.60f, 0.20f, 1f);

        dl.AddCircleFilled(new Vector2(pos.X + 18.0f, midY), 4.5f, ImGui.GetColorU32(dotColor), 16);

        // Status category & text
        dl.AddText(new Vector2(pos.X + 30.0f, midY - 14.0f), ImGui.GetColorU32(new Vector4(0.55f, 0.55f, 0.60f, 1f)), "COSMIC GATHERING");
        dl.AddText(new Vector2(pos.X + 30.0f, midY + 1.0f), ImGui.GetColorU32(new Vector4(0.88f, 0.88f, 0.92f, 1f)), sm.StatusMessage);

        // Right side Play/Pause and Stop buttons
        float rightX = pos.X + size.X - 16.0f;

        // Stop Button (⏹)
        rightX -= 34.0f;
        ImGui.SetCursorScreenPos(new Vector2(rightX, midY - 14.0f));
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.55f, 0.20f, 0.20f, 0.75f));
        if (ImGui.Button("⏹##DockStop", new Vector2(30, 28)))
        {
            cfg.IsRunning = false;
            cfg.Save();
            Plugin.Vnavmesh.Stop();
            Plugin.Chat.Print("[Auto Cosmic Grind] Stopped.");
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Stop gathering and halt movement");
        ImGui.PopStyleColor();

        // Pause / Play Button (⏸ / ▶)
        rightX -= 36.0f;
        ImGui.SetCursorScreenPos(new Vector2(rightX, midY - 14.0f));
        string btnLabel = cfg.IsRunning ? "⏸##DockPause" : "▶##DockPlay";
        Vector4 btnColor = cfg.IsRunning ? new Vector4(0.85f, 0.55f, 0.15f, 0.75f) : new Vector4(0.18f, 0.65f, 0.35f, 0.85f);
        ImGui.PushStyleColor(ImGuiCol.Button, btnColor);
        if (ImGui.Button(btnLabel, new Vector2(30, 28)))
        {
            cfg.IsRunning = !cfg.IsRunning;
            cfg.Save();
            if (!cfg.IsRunning) Plugin.Vnavmesh.Stop();
            Plugin.Chat.Print(cfg.IsRunning ? "[Auto Cosmic Grind] Running." : "[Auto Cosmic Grind] Paused.");
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(cfg.IsRunning ? "Pause gathering" : "Resume gathering");
        ImGui.PopStyleColor();
    }

    private static bool IsPluginLoaded(string internalName)
    {
        try
        {
            return Plugin.PluginInterface.InstalledPlugins.Any(p => p.InternalName.Equals(internalName, StringComparison.OrdinalIgnoreCase) && p.IsLoaded);
        }
        catch
        {
            return false;
        }
    }
}
