using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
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
    private DateTime lastCopiedLogTime = DateTime.MinValue;
    private string lastExportedLogPath = string.Empty;
    private int logFilterMode = 0; // 0: All, 1: State, 2: Ipc, 3: Mission, 4: Warnings & Errors
    private bool autoScrollLogs = true;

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
                MinimumSize = new Vector2(740, 520),
                MaximumSize = new Vector2(1100, 750)
            };
            ImGui.SetNextWindowSize(new Vector2(800, 560), ImGuiCond.Appearing);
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

        // If collapsed/compact, end here
        if (cfg.IsCompact) return;

        // 2. Draw NavRail (Left: 52px)
        float railWidth = 52.0f;
        float headerHeight = 44.0f;
        float dockHeight = 44.0f;
        float bodyHeight = winSize.Y - headerHeight - dockHeight;

        Vector2 railPos = new(winPos.X, winPos.Y + headerHeight);
        Vector2 railSize = new(railWidth, bodyHeight);
        DrawNavRail(dl, railPos, railSize, cfg);

        // 3. Draw Main Page Content Area
        Vector2 contentPos = new(winPos.X + railWidth + 12.0f, winPos.Y + headerHeight + 8.0f);
        Vector2 contentSize = new(winSize.X - railWidth - 24.0f, bodyHeight - 16.0f);
        DrawPageContent(contentPos, contentSize, cfg, sm);

        // 4. Draw Action Dock (Bottom: 44px)
        Vector2 dockPos = new(winPos.X, winPos.Y + winSize.Y - dockHeight);
        Vector2 dockSize = new(winSize.X, dockHeight);
        DrawActionDock(dl, dockPos, dockSize, cfg, sm);
    }

    private void DrawGlassShell(ImDrawListPtr dl, Vector2 pos, Vector2 size, Glasswork.Look look)
    {
        uint bg = ImGui.GetColorU32(new Vector4(0.08f, 0.08f, 0.11f, 0.94f));
        uint border = ImGui.GetColorU32(new Vector4(0.24f, 0.24f, 0.30f, 0.45f));
        float radius = 8.0f;

        dl.AddRectFilled(pos, pos + size, bg, radius);
        dl.AddRect(pos, pos + size, border, radius, ImDrawFlags.None, 1.0f);
    }

    private void DrawHeaderRibbon(ImDrawListPtr dl, Vector2 pos, float width, float height, Configuration cfg, GatheringStateMachine sm)
    {
        float midY = pos.Y + height * 0.5f;
        float curX = pos.X + 12.0f;

        // App Icon Emblem
        dl.AddText(new Vector2(curX, midY - 9.0f), ImGui.GetColorU32(new Vector4(0.95f, 0.45f, 0.65f, 1f)), "🌸");
        curX += 24.0f;

        // Title: Auto Cosmic Grind
        dl.AddText(new Vector2(curX, midY - 9.0f), ImGui.GetColorU32(new Vector4(1.0f, 1.0f, 1.0f, 1f)), "Auto Cosmic Grind");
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
                case BotState.Crafting:
                    pillLabel = "Crafting";
                    pillBg = new Vector4(0.85f, 0.45f, 0.20f, 0.25f);
                    pillBorder = new Vector4(1.0f, 0.60f, 0.25f, 0.65f);
                    pillText = new Vector4(1.0f, 0.75f, 0.40f, 1.0f);
                    detailText = sm.StatusMessage;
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

        // Bounded detail text calculation so it never overlaps right-hand controls
        float rightReserved = (Plugin.StellarMissions.IsWKSMissionAddonOpen || Plugin.StellarMissions.ActiveMissionId != 0) ? 450.0f : 260.0f;
        float maxDetailWidth = Math.Max(20.0f, pos.X + width - curX - rightReserved);
        dl.PushClipRect(new Vector2(curX, pos.Y), new Vector2(curX + maxDetailWidth, pos.Y + height), true);
        dl.AddText(new Vector2(curX, midY - 8.0f), ImGui.GetColorU32(new Vector4(0.85f, 0.85f, 0.88f, 1.0f)), detailText);
        dl.PopClipRect();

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
        string countText = $"✦ {cfg.TotalNodesGathered}n / {cfg.TotalItemsGathered}i";
        float countTextWidth = ImGui.CalcTextSize(countText).X;
        float countChipWidth = countTextWidth + 18.0f;
        rightX -= (countChipWidth + 6.0f);
        Vector2 chipMin = new(rightX, midY - 10.0f);
        Vector2 chipMax = chipMin + new Vector2(countChipWidth, 20.0f);
        dl.AddRectFilled(chipMin, chipMax, ImGui.GetColorU32(new Vector4(0.14f, 0.14f, 0.18f, 0.75f)), 10.0f);
        dl.AddRect(chipMin, chipMax, ImGui.GetColorU32(new Vector4(0.4f, 0.4f, 0.48f, 0.3f)), 10.0f);
        dl.AddText(new Vector2(chipMin.X + 9.0f, midY - 7.0f), ImGui.GetColorU32(new Vector4(0.85f, 0.75f, 0.45f, 1f)), countText);
        if (ImGui.IsMouseHoveringRect(chipMin, chipMax))
        {
            ImGui.SetTooltip($"Nodes Gathered: {cfg.TotalNodesGathered}\nItems Extracted: {cfg.TotalItemsGathered}");
        }

        // Stellar Mission Quick Action on Ribbon
        if (Plugin.StellarMissions.IsWKSMissionAddonOpen || Plugin.StellarMissions.ActiveMissionId != 0)
        {
            if (Plugin.StellarMissions.ActiveMissionId != 0)
            {
                string missionName = Plugin.StellarMissions.ActiveMissionName;
                string scoreText = Plugin.StellarMissions.ActiveMissionScore > 0 ? $" ({Plugin.StellarMissions.ActiveMissionScore})" : "";
                string mText = $"🎣 {missionName}{scoreText}";
                float mTextWidth = ImGui.CalcTextSize(mText).X;

                // Dynamically allocate width based on available space to prevent overlap
                float availableSpace = Math.Max(80.0f, rightX - curX - 16.0f);
                float missionChipWidth = Math.Min(mTextWidth + 24.0f, availableSpace);

                rightX -= (missionChipWidth + 8.0f);
                Vector2 missionChipMin = new(rightX, midY - 10.0f);
                Vector2 missionChipMax = missionChipMin + new Vector2(missionChipWidth, 20.0f);

                dl.AddRectFilled(missionChipMin, missionChipMax, ImGui.GetColorU32(new Vector4(0.20f, 0.45f, 0.85f, 0.30f)), 10.0f);
                dl.AddRect(missionChipMin, missionChipMax, ImGui.GetColorU32(new Vector4(0.35f, 0.65f, 1.0f, 0.60f)), 10.0f);

                // Clip text with dl.PushClipRect so ImDrawList CANNOT ever bleed onto neighboring chips
                dl.PushClipRect(missionChipMin + new Vector2(4, 0), missionChipMax - new Vector2(4, 0), true);
                dl.AddText(new Vector2(missionChipMin.X + 8.0f, midY - 7.0f), ImGui.GetColorU32(new Vector4(0.60f, 0.85f, 1.0f, 1.0f)), mText);
                dl.PopClipRect();

                if (ImGui.IsMouseHoveringRect(missionChipMin, missionChipMax))
                {
                    ImGui.SetTooltip($"Active Mission: {missionName}\nScore: {Plugin.StellarMissions.ActiveMissionScore}\nID: {Plugin.StellarMissions.ActiveMissionId}");
                }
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

        float btnSize = 38.0f;
        float curY = pos.Y + 8.0f;

        FontAwesomeIcon[] tabIcons = {
            FontAwesomeIcon.Play,        // Grind Loop & Cosmic Research
            FontAwesomeIcon.Tasks,       // Stellar Missions Board
            FontAwesomeIcon.SlidersH,    // Settings & Automation
            FontAwesomeIcon.Plug,        // Assistant Plugins
            FontAwesomeIcon.History,     // Session Log
            FontAwesomeIcon.InfoCircle   // About & Help
        };

        string[] tabTooltips = {
            "Dashboard & Cosmic Research",
            "Stellar Missions & Board",
            "Settings & GP Optimization",
            "Assistant Plugins & Ecosystem",
            "Session Activity Log",
            "About & Documentation"
        };

        for (int i = 0; i < tabIcons.Length; i++)
        {
            bool isSelected = cfg.SelectedPage == i;
            Vector4 btnCol = isSelected ? new Vector4(0.84f, 0.48f, 0.24f, 0.50f) : new Vector4(0.14f, 0.14f, 0.18f, 0.35f);
            ImGui.PushStyleColor(ImGuiCol.Button, btnCol);
            ImGui.SetCursorScreenPos(new Vector2(pos.X + 7.0f, curY));

            bool clicked = false;
            using (ImRaii.PushFont(UiBuilder.IconFont))
            {
                clicked = ImGui.Button($"{tabIcons[i].ToIconString()}##NavTab_{i}", new Vector2(btnSize, btnSize));
            }
            if (clicked)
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
        var player = Plugin.Objects.LocalPlayer;

        // Auto-match selected research class to player's current job if enabled
        if (cfg.AutoMatchCurrentJob && player != null)
        {
            int matchIdx = CosmicResearchTracker.GetClassIndexForJobId(player.ClassJob.RowId);
            if (cfg.SelectedResearchClass != matchIdx)
            {
                cfg.SelectedResearchClass = matchIdx;
                cfg.Save();
            }
        }

        // 1. Tribal Lifecycle Status Strip (Accept -> Fly -> Gather -> Turn In -> Next)
        DrawTribalLifecycleStrip(sm.CurrentState, availW);
        ImGui.Spacing();

        // Mecha-Op Active Alert Banner
        if (Plugin.MechaOps.IsMechaOpActive)
        {
            Vector2 mechaBannerSize = new(availW, 36.0f);
            var mCur = ImGui.GetCursorScreenPos();
            var dl = ImGui.GetWindowDrawList();
            dl.AddRectFilled(mCur, mCur + mechaBannerSize, ImGui.GetColorU32(new Vector4(0.85f, 0.20f, 0.20f, 0.35f)), 4.0f);
            dl.AddRect(mCur, mCur + mechaBannerSize, ImGui.GetColorU32(new Vector4(1.0f, 0.35f, 0.35f, 0.85f)), 4.0f);

            ImGui.SetCursorScreenPos(mCur + new Vector2(10, 8));
            ImGui.TextColored(new Vector4(1.0f, 0.90f, 0.90f, 1f), $"⚔️ MECHA-OP ({Plugin.MechaOps.EventProgress}%) | Contrib: {Plugin.MechaOps.PersonalProgress}");

            ImGui.SameLine(Math.Max(300, availW - 325));

            bool isAuto = cfg.MechaOpBehavior == MechaOpHandling.AutoAccept;
            bool isIgnore = cfg.MechaOpBehavior == MechaOpHandling.Ignore;
            bool isManual = cfg.MechaOpBehavior == MechaOpHandling.Manual;

            if (isAuto) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.2f, 0.7f, 0.3f, 0.9f));
            if (ImGui.Button("Auto-Accept##mbAuto", new Vector2(95, 22)))
            {
                cfg.MechaOpBehavior = MechaOpHandling.AutoAccept;
                cfg.Save();
                LogManager.Mission("Mecha-Ops set to Auto-Accept.");
            }
            if (isAuto) ImGui.PopStyleColor();

            ImGui.SameLine();
            if (isIgnore) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.5f, 0.1f, 0.9f));
            if (ImGui.Button("Ignore & Grind##mbIgnore", new Vector2(110, 22)))
            {
                cfg.MechaOpBehavior = MechaOpHandling.Ignore;
                cfg.Save();
                LogManager.Mission("Mecha-Ops set to Ignore (continuous gathering).");
            }
            if (isIgnore) ImGui.PopStyleColor();

            ImGui.SameLine();
            if (isManual) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.5f, 0.5f, 0.6f, 0.9f));
            if (ImGui.Button("Manual##mbManual", new Vector2(75, 22)))
            {
                cfg.MechaOpBehavior = MechaOpHandling.Manual;
                cfg.Save();
            }
            if (isManual) ImGui.PopStyleColor();

            ImGui.SetCursorScreenPos(mCur + new Vector2(0, mechaBannerSize.Y));
            ImGui.Spacing();
        }

        // 2. Telemetry Tiles
        var cardSize = new Vector2((availW - 16.0f) / 3.0f, 54.0f);
        MetricTile.Draw("Nodes Farmed", cfg.TotalNodesGathered.ToString(), "Session Total", cardSize, accent);
        ImGui.SameLine();
        MetricTile.Draw("Items Extracted", cfg.TotalItemsGathered.ToString(), "Extraction Count", cardSize, accent);
        ImGui.SameLine();

        string meshStatus = Plugin.Vnavmesh.IsAvailable ? "Nav Ready" : "Nav Offline";
        Vector4 meshColor = Plugin.Vnavmesh.IsAvailable ? new Vector4(0.2f, 0.9f, 0.4f, 1f) : new Vector4(0.9f, 0.3f, 0.3f, 1f);
        MetricTile.Draw("3D vnavmesh", meshStatus, Plugin.Vnavmesh.IsMoving ? "In Flight" : "Idle", cardSize, meshColor);

        ImGui.Spacing();

        // 3. COSMIC RESEARCH & RELIC PROGRESSION (Main Panel)
        DrawCosmicResearchCard(cfg, sm, availW);
        ImGui.Spacing();

        // 4. ACTIVE TARGET & STELLAR MISSION TELEMETRY
        DrawActiveMissionAndTargetCard(cfg, sm, availW);
        ImGui.Spacing();

        // 5. Player Status strip
        if (player != null)
        {
            ImGui.TextDisabled("Local Character:");
            ImGui.SameLine();
            string hookStatus = player.ClassJob.RowId == 18 ? (Plugin.AutoHook.IsInstalled ? " · [AutoHook Linked]" : " · [AutoHook Standby]") : "";
            ImGui.TextUnformatted($"{player.Name} | GP: {player.CurrentGp}/{player.MaxGp} | Job: {player.ClassJob.ValueNullable?.Abbreviation ?? player.ClassJob.RowId.ToString()}{hookStatus}");
        }
    }

    private void DrawCosmicResearchCard(Configuration cfg, GatheringStateMachine sm, float availW)
    {
        var dl = ImGui.GetWindowDrawList();
        var cur = ImGui.GetCursorScreenPos();
        var accent = cfg.AccentColor;

        // 1. Class Selector Tabs (11 Classes: CRP, BSM, ARM, GSM, LTW, WVR, ALC, CUL, MIN, BTN, FSH)
        ImGui.TextColored(accent, "COSMIC RESEARCH & RELIC TOOL LEVELING");
        ImGui.SameLine();
        bool autoSync = cfg.AutoMatchCurrentJob;
        if (ImGui.Checkbox("Auto-sync job##syncJob", ref autoSync))
        {
            cfg.AutoMatchCurrentJob = autoSync;
            cfg.Save();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Automatically switches the active Cosmic Research view to match your current player job.");

        float btnW = (availW - 10 * 4.0f) / 11.0f;
        for (int i = 0; i < CosmicResearchTracker.Classes.Length; i++)
        {
            var cInfo = CosmicResearchTracker.Classes[i];
            bool isSel = cfg.SelectedResearchClass == i;
            Vector4 bCol = isSel ? new Vector4(accent.X, accent.Y, accent.Z, 0.65f) : new Vector4(0.14f, 0.14f, 0.18f, 0.5f);

            ImGui.PushStyleColor(ImGuiCol.Button, bCol);
            if (ImGui.Button($"{cInfo.Abbreviation}##clsBtn_{i}", new Vector2(btnW, 24.0f)))
            {
                cfg.SelectedResearchClass = i;
                cfg.Save();
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip($"{cInfo.Name} (Job ID: {cInfo.JobId})");
            }
            ImGui.PopStyleColor();

            if (i < CosmicResearchTracker.Classes.Length - 1)
                ImGui.SameLine(0, 4.0f);
        }

        ImGui.Spacing();

        // 2. Tool Analysis Status Header & Dataset Bars
        var progress = CosmicResearchTracker.GetProgress(cfg.SelectedResearchClass);
        var availableDatasets = progress.Datasets.Where(d => d.IsAvailable).ToList();
        if (availableDatasets.Count == 0)
        {
            availableDatasets = progress.Datasets.Take(4).ToList();
        }

        float cardH = 54.0f + (availableDatasets.Count * 22.0f) + 40.0f;
        Vector2 resCardSize = new(availW, cardH);
        var rCur = ImGui.GetCursorScreenPos();

        dl.AddRectFilled(rCur, rCur + resCardSize, ImGui.GetColorU32(new Vector4(0.10f, 0.11f, 0.16f, 0.85f)), 6.0f);
        dl.AddRect(rCur, rCur + resCardSize, ImGui.GetColorU32(new Vector4(accent.X, accent.Y, accent.Z, 0.45f)), 6.0f);

        // Header inside card
        string stageHeader = $"{progress.ClassInfo.Name}'s Tool Analysis: {progress.StageName}";
        dl.AddText(rCur + new Vector2(10, 8), ImGui.GetColorU32(new Vector4(0.95f, 0.95f, 0.98f, 1f)), stageHeader);

        string bonusText = $"+{progress.RateBonusPercent}% {progress.StageRank} Rate";
        float bTextW = ImGui.CalcTextSize(bonusText).X;
        dl.AddText(rCur + new Vector2(availW - bTextW - 12.0f, 8), ImGui.GetColorU32(new Vector4(0.85f, 0.45f, 0.95f, 1f)), bonusText);

        var localPlayer = Plugin.Objects.LocalPlayer;
        if (localPlayer != null && localPlayer.ClassJob.RowId != progress.ClassInfo.JobId)
        {
            ImGui.SetCursorScreenPos(rCur + new Vector2(availW - bTextW - 140.0f, 6));
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.45f, 0.85f, 0.75f));
            if (ImGui.Button($"🔁 Equip {progress.ClassInfo.Abbreviation}##switchJobBtn", new Vector2(120, 20)))
            {
                JobSwitcher.SwitchToJob((byte)progress.ClassInfo.JobId);
            }
            ImGui.PopStyleColor();
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip($"Equip player gearset for {progress.ClassInfo.Name} (Job ID: {progress.ClassInfo.JobId})");
            }
        }

        // Analytical Task Subtitle
        string taskSub = progress.IsCompleted
            ? "Data analysis for Auxesia has been completed. Marvelous work!"
            : $"Current Analytical Task: N-{progress.CurrentStage} {progress.ClassInfo.Name} Data  |  Datasets Completed: {progress.CompletedDatasetsCount} / {progress.TotalAvailableDatasetsCount}";
        dl.AddText(rCur + new Vector2(10, 26), ImGui.GetColorU32(new Vector4(0.60f, 0.70f, 0.85f, 1f)), taskSub);

        // Datasets Progress Bars
        ImGui.SetCursorScreenPos(rCur + new Vector2(10, 46));
        float barW = availW - 20.0f;

        foreach (var d in availableDatasets)
        {
            string barLabel;
            Vector4 barColor;

            if (d.IsCompleted)
            {
                barLabel = $"{d.Name}: {d.Current:N0} / {d.Required:N0} [Max: {d.Max:N0}] (COMPLETE)";
                barColor = new Vector4(0.20f, 0.82f, 0.40f, 0.85f);
            }
            else
            {
                barLabel = $"{d.Name}: {d.Current:N0} / {d.Required:N0} [Max: {d.Max:N0}] (Needs {d.RemainingNeeded:N0} analysis)";
                barColor = new Vector4(0.95f, 0.65f, 0.18f, 0.85f);
            }

            ImGui.PushStyleColor(ImGuiCol.PlotHistogram, barColor);
            ImGui.ProgressBar(d.Percent, new Vector2(barW, 16.0f), barLabel);
            ImGui.PopStyleColor();
        }

        // 3. Debriefing or Recommended Stellar Mission Banner inside card
        if (progress.IsCompleted)
        {
            ImGui.Spacing();
            ImGui.SetCursorScreenPos(rCur + new Vector2(10, cardH - 32.0f));

            ImGui.TextColored(new Vector4(1.0f, 0.85f, 0.30f, 1f), "🏆 ALL DATASETS CAPPED! Ready to report to headquarters for debriefing.");
            ImGui.SameLine(Math.Max(300.0f, availW - 240.0f));

            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.85f, 0.50f, 0.15f, 0.95f));
            if (ImGui.Button("✨ Turn In Research (Debrief)##debriefBtn", new Vector2(230, 24)))
            {
                sm.TriggerDebriefing();
                cfg.IsRunning = true;
                cfg.Save();
            }
            ImGui.PopStyleColor();
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip("Automatically interacts with Researchingway at headquarters, advances dialogue, and turns in research to advance your relic tool.");
            }
        }
        else
        {
            var rec = CosmicResearchTracker.GetRecommendedMission(progress);
            if (rec != null)
            {
                ImGui.Spacing();
                ImGui.SetCursorScreenPos(rCur + new Vector2(10, cardH - 32.0f));

                string recLabel = $"✦ Recommended: {rec.MissionName} ({rec.Tier})";
                ImGui.TextColored(new Vector4(0.40f, 0.80f, 1.0f, 1f), recLabel);
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(rec.Description);
                }

                ImGui.SameLine(Math.Max(10.0f, availW - 170.0f));

                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.60f, 0.95f, 0.85f));
                if (ImGui.Button("Initiate Best Mission##recBtn", new Vector2(158, 24)))
                {
                    var player = Plugin.Objects.LocalPlayer;
                    if (player != null && player.ClassJob.RowId != progress.ClassInfo.JobId)
                    {
                        JobSwitcher.SwitchToJob((byte)progress.ClassInfo.JobId);
                    }
                    Plugin.StellarMissions.InitiateMission(rec.MissionId);
                    cfg.IsRunning = true;
                    cfg.Save();
                }
                ImGui.PopStyleColor();
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip($"Initiate {rec.MissionName} and start the autonomous loop (auto-equips {progress.ClassInfo.Abbreviation} if needed).\n{rec.Description}");
                }
            }
        }

        ImGui.SetCursorScreenPos(rCur + new Vector2(0, cardH));
        ImGui.Dummy(new Vector2(availW, 4.0f));
    }

    private void DrawActiveMissionAndTargetCard(Configuration cfg, GatheringStateMachine sm, float availW)
    {
        var dl = ImGui.GetWindowDrawList();
        var cur = ImGui.GetCursorScreenPos();
        var player = Plugin.Objects.LocalPlayer;
        Vector2 cardSize = new(availW, 82.0f);

        dl.AddRectFilled(cur, cur + cardSize, ImGui.GetColorU32(new Vector4(0.10f, 0.12f, 0.18f, 0.75f)), 6.0f);
        dl.AddRect(cur, cur + cardSize, ImGui.GetColorU32(new Vector4(0.25f, 0.55f, 0.95f, 0.40f)), 6.0f);

        ushort activeId = Plugin.StellarMissions.ActiveMissionId;
        string activeName = Plugin.StellarMissions.ActiveMissionName;
        uint score = Plugin.StellarMissions.ActiveMissionScore;

        dl.AddText(cur + new Vector2(10, 6), ImGui.GetColorU32(new Vector4(0.40f, 0.70f, 1.0f, 1f)), "ACTIVE MISSION & TARGET TELEMETRY");

        if (activeId != 0)
        {
            var info = StellarMissionHandler.GetMissionInfo(activeId);
            dl.AddText(cur + new Vector2(10, 24), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f)), $"Mission: {activeName} (ID: {activeId})  |  Current Score: {score}");
            string targetDesc = player != null && player.ClassJob.RowId == 18
                ? $"{info.Name} Waters: ({info.FishingSpot.X:F1}, {info.FishingSpot.Y:F1}, {info.FishingSpot.Z:F1})  |  AutoHook: Active"
                : (player != null && (player.ClassJob.RowId == 16 || player.ClassJob.RowId == 17)
                    ? $"{info.Name} Cluster: ({info.FishingSpot.X:F1}, {info.FishingSpot.Y:F1}, {info.FishingSpot.Z:F1})  |  vnavmesh: Active"
                    : $"{info.Name} Synthesis  |  Artisan IPC: Active");
            dl.AddText(cur + new Vector2(10, 42), ImGui.GetColorU32(new Vector4(0.6f, 0.75f, 0.9f, 1f)), targetDesc);
            dl.AddText(cur + new Vector2(10, 60), ImGui.GetColorU32(new Vector4(0.2f, 0.9f, 0.5f, 1f)), $"State: {sm.CurrentState}  |  {sm.StatusMessage}");
        }
        else
        {
            dl.AddText(cur + new Vector2(10, 26), ImGui.GetColorU32(new Vector4(0.7f, 0.7f, 0.75f, 1f)), "No active mission accepted. Auto Cosmic Grind will auto-accept upon opening the counter.");
            if (sm.CurrentTargetNode != null)
            {
                float dist = player != null ? Vector3.Distance(player.Position, sm.CurrentTargetNode.Position) : 0f;
                dl.AddText(cur + new Vector2(10, 46), ImGui.GetColorU32(cfg.AccentColor), $"Gathering Node: {sm.CurrentTargetNode.Name.TextValue} ({dist:F1}m)");
            }
            else
            {
                dl.AddText(cur + new Vector2(10, 46), ImGui.GetColorU32(new Vector4(0.5f, 0.5f, 0.55f, 1f)), "Stand by at Auxesia Base or click 'Initiate Best Mission' to begin.");
            }
        }

        // Quick action buttons on right side
        float rX = cur.X + cardSize.X - 110.0f;
        ImGui.SetCursorScreenPos(new Vector2(rX, cur.Y + 8.0f));
        if (ImGui.Button("Turn In Now##actReport", new Vector2(100, 22)))
        {
            Plugin.StellarMissions.ReportMission();
        }
        ImGui.SetCursorScreenPos(new Vector2(rX, cur.Y + 34.0f));
        if (ImGui.Button("Path to Base##actBase", new Vector2(100, 22)))
        {
            Plugin.Vnavmesh.MoveTo(StellarMissionHandler.AuxesiaBaseSpot, fly: false);
        }
        if (player != null && player.ClassJob.RowId == 18)
        {
            ImGui.SetCursorScreenPos(new Vector2(rX, cur.Y + 60.0f));
            if (ImGui.Button("🎣 AutoHook##actAH", new Vector2(100, 22)))
            {
                Plugin.AutoHook.OpenAutoHookUI();
            }
        }
        else if (player != null && player.ClassJob.RowId >= 8 && player.ClassJob.RowId <= 15)
        {
            ImGui.SetCursorScreenPos(new Vector2(rX, cur.Y + 60.0f));
            if (ImGui.Button("🔨 Artisan##actArt", new Vector2(100, 22)))
            {
                Plugin.CommandManager.ProcessCommand("/artisan");
            }
        }

        ImGui.SetCursorScreenPos(cur + new Vector2(0, cardSize.Y));
        ImGui.Dummy(new Vector2(availW, 2.0f));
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

        // Parameters
        bool continuous = cfg.ContinuousLoop;
        if (ImGui.Checkbox("Continuous Autonomous Loop (Auto-Accept -> Fly -> Gather -> Turn In -> Next)", ref continuous))
        {
            cfg.ContinuousLoop = continuous;
            dirty = true;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Runs back-to-back missions continuously like an allied society beast tribe daily loop.");

        bool autoRelic = cfg.AutoSelectBestRelicMission;
        if (ImGui.Checkbox("Prioritize & Auto-Select Best Relic Mission for Selected Class", ref autoRelic))
        {
            cfg.AutoSelectBestRelicMission = autoRelic;
            dirty = true;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Evaluates dataset rewards and picks the exact mission needed to level up your cosmic tool.");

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

        bool requireGold = cfg.RequireGoldRating;
        if (ImGui.Checkbox("Require Gold Star Rating before Reporting (Default: Silver)", ref requireGold))
        {
            cfg.RequireGoldRating = requireGold;
            dirty = true;
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("If enabled, will continue fishing until Gold Star requirement is reached.\nIf disabled, will report as soon as Silver Star requirement is met.");
        }

        bool returnBase = cfg.ReturnToBaseAfterTurnIn;
        if (ImGui.Checkbox("Return to Base Counter after Reporting (Default: stay in field)", ref returnBase))
        {
            cfg.ReturnToBaseAfterTurnIn = returnBase;
            dirty = true;
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("By default, missions are reported remotely from the field. You only return to base when Cosmic Research is capped.");
        }

        ImGui.Spacing();
        ImGui.TextColored(accent, "Stellar Mission Execution Duration & Session Limits");
        ImGui.Separator();

        // 1. Time Limit Control
        bool enableTime = cfg.EnableTimeLimit;
        if (ImGui.Checkbox("Limit Execution by Duration (Session Timer)", ref enableTime))
        {
            cfg.EnableTimeLimit = enableTime;
            dirty = true;
        }

        if (cfg.EnableTimeLimit)
        {
            int durationMins = cfg.ExecutionDurationMinutes;
            int hours = durationMins / 60;
            int mins = durationMins % 60;
            string durFmt = hours > 0 ? $"{hours}h {mins}m" : $"{mins}m";

            if (ImGui.SliderInt("Session Duration", ref durationMins, 5, 480, durFmt))
            {
                cfg.ExecutionDurationMinutes = durationMins;
                dirty = true;
            }

            ImGui.TextDisabled("Quick Presets:");
            ImGui.SameLine();
            if (ImGui.Button("15m##d15")) { cfg.ExecutionDurationMinutes = 15; dirty = true; }
            ImGui.SameLine();
            if (ImGui.Button("30m##d30")) { cfg.ExecutionDurationMinutes = 30; dirty = true; }
            ImGui.SameLine();
            if (ImGui.Button("45m##d45")) { cfg.ExecutionDurationMinutes = 45; dirty = true; }
            ImGui.SameLine();
            if (ImGui.Button("1h##d60")) { cfg.ExecutionDurationMinutes = 60; dirty = true; }
            ImGui.SameLine();
            if (ImGui.Button("2h##d120")) { cfg.ExecutionDurationMinutes = 120; dirty = true; }
            ImGui.SameLine();
            if (ImGui.Button("4h##d240")) { cfg.ExecutionDurationMinutes = 240; dirty = true; }

            bool finishFirst = cfg.FinishCurrentMissionBeforeStop;
            if (ImGui.Checkbox("Finish active mission before stopping when time limit expires", ref finishFirst))
            {
                cfg.FinishCurrentMissionBeforeStop = finishFirst;
                dirty = true;
            }
        }

        // 2. Mission Count Quota Control
        int maxMissions = cfg.MaxMissionsToRun;
        string quotaFmt = maxMissions == 0 ? "Unlimited" : "%d missions";
        if (ImGui.SliderInt("Mission Quota Limit", ref maxMissions, 0, 100, quotaFmt))
        {
            cfg.MaxMissionsToRun = maxMissions;
            dirty = true;
        }
        ImGui.TextDisabled("Quick Presets:");
        ImGui.SameLine();
        if (ImGui.Button("3##q3")) { cfg.MaxMissionsToRun = 3; dirty = true; }
        ImGui.SameLine();
        if (ImGui.Button("5##q5")) { cfg.MaxMissionsToRun = 5; dirty = true; }
        ImGui.SameLine();
        if (ImGui.Button("10##q10")) { cfg.MaxMissionsToRun = 10; dirty = true; }
        ImGui.SameLine();
        if (ImGui.Button("25##q25")) { cfg.MaxMissionsToRun = 25; dirty = true; }
        ImGui.SameLine();
        if (ImGui.Button("50##q50")) { cfg.MaxMissionsToRun = 50; dirty = true; }
        ImGui.SameLine();
        if (ImGui.Button("Unlimited##q0")) { cfg.MaxMissionsToRun = 0; dirty = true; }

        if (cfg.IsRunning)
        {
            var elapsed = DateTime.UtcNow - Plugin.StateMachine.SessionStartTime;
            string runInfo = $"Session Running: {elapsed:hh\\:mm\\:ss}";
            if (cfg.EnableTimeLimit && cfg.ExecutionDurationMinutes > 0)
            {
                var remaining = TimeSpan.FromMinutes(cfg.ExecutionDurationMinutes) - elapsed;
                if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
                runInfo += $" (Time Remaining: {remaining:hh\\:mm\\:ss})";
            }
            if (cfg.MaxMissionsToRun > 0)
            {
                runInfo += $" | Missions: {Plugin.StateMachine.SessionMissionsCompleted}/{cfg.MaxMissionsToRun}";
            }
            ImGui.TextColored(new Vector4(0.35f, 0.85f, 0.50f, 1f), runInfo);
        }

        ImGui.Spacing();
        ImGui.TextColored(accent, "Planetary Mecha-Ops & Emergency Events");
        ImGui.Separator();

        int mechaMode = (int)cfg.MechaOpBehavior;
        if (ImGui.RadioButton("Auto-Accept & Prioritize (Teleport & Defend)##moAuto", ref mechaMode, (int)MechaOpHandling.AutoAccept))
        {
            cfg.MechaOpBehavior = (MechaOpHandling)mechaMode;
            dirty = true;
        }
        ImGui.SameLine(320);
        if (ImGui.RadioButton("Ignore / Auto-Decline##moIgnore", ref mechaMode, (int)MechaOpHandling.Ignore))
        {
            cfg.MechaOpBehavior = (MechaOpHandling)mechaMode;
            dirty = true;
        }
        ImGui.SameLine(520);
        if (ImGui.RadioButton("Manual / Prompt##moManual", ref mechaMode, (int)MechaOpHandling.Manual))
        {
            cfg.MechaOpBehavior = (MechaOpHandling)mechaMode;
            dirty = true;
        }

        bool pauseGrind = cfg.PauseGrindDuringMechaOp;
        if (ImGui.Checkbox("Pause standard gathering while Mecha-Op is active", ref pauseGrind))
        {
            cfg.PauseGrindDuringMechaOp = pauseGrind;
            dirty = true;
        }

        ImGui.Spacing();
        ImGui.TextColored(accent, "Stellar Mission Catalog & Rewards (All 11 Classes)");
        ImGui.Separator();
        ImGui.Spacing();

        // Job Selector Combo for all 11 classes
        string[] classNames = CosmicResearchTracker.Classes.Select(c => $"{c.Abbreviation} - {c.Name}").ToArray();
        int selectedClass = Math.Clamp(cfg.SelectedResearchClass, 0, 10);
        if (ImGui.Combo("Select Job##catClassCombo", ref selectedClass, classNames, classNames.Length))
        {
            cfg.SelectedResearchClass = selectedClass;
            dirty = true;
        }
        ImGui.SameLine();
        var curClass = CosmicResearchTracker.Classes[selectedClass];
        var p = Plugin.Objects.LocalPlayer;
        if (p != null && p.ClassJob.RowId != curClass.JobId)
        {
            if (ImGui.Button($"🔁 Equip {curClass.Abbreviation}##equipCatJob", new Vector2(90, 24)))
            {
                JobSwitcher.SwitchToJob((byte)curClass.JobId);
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip($"Equip player gearset for {curClass.Name}");
        }

        // Mission Table
        if (ImGui.BeginTable("##StellarMissionsCatalog", 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg))
        {
            ImGui.TableSetupColumn("Tier", ImGuiTableColumnFlags.WidthFixed, 55.0f);
            ImGui.TableSetupColumn("Mission Name", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Level", ImGuiTableColumnFlags.WidthFixed, 55.0f);
            ImGui.TableSetupColumn("Dataset Rewards", ImGuiTableColumnFlags.WidthFixed, 180.0f);
            ImGui.TableSetupColumn("Action", ImGuiTableColumnFlags.WidthFixed, 80.0f);
            ImGui.TableHeadersRow();

            if (curClass.JobId == 18) // Fisher
            {
                DrawMissionTableRow(1663, "Class A", "Emerald Springs Specimen Survey", 100, "+13 I, +11 II, +17 III, +17 IV", cfg, curClass.JobId);
                DrawMissionTableRow(1664, "Class A", "Aquatic Mechanism Operational Survey", 100, "+10 I, +14 II, +15 III, +19 IV", cfg, curClass.JobId);
                DrawMissionTableRow(1665, "Class A", "Valuable Northern-central Specimens", 100, "+12 II, +18 III, +18 IV", cfg, curClass.JobId);
                DrawMissionTableRow(1666, "Class A", "EX: Northern-central Specimen Survey", 100, "+15 I, +20 III, +20 IV", cfg, curClass.JobId);
                DrawMissionTableRow(1660, "Class B", "Botanifish Research", 90, "+8 I, +10 II, +12 III", cfg, curClass.JobId);
                DrawMissionTableRow(1661, "Class B", "Valuable Ruin Specimens", 90, "+8 I, +12 II, +10 III", cfg, curClass.JobId);
                DrawMissionTableRow(1671, "Class C", "Large Aquatic Specimen Distribution Survey", 50, "+10 I, +10 II, +10 III", cfg, curClass.JobId);
                DrawMissionTableRow(1650, "Class D", "Aquaculture Impact Survey", 10, "+8 I, +6 II", cfg, curClass.JobId);
                DrawMissionTableRow(1651, "Class D", "Timberpond Specimen Survey", 10, "+6 I, +8 II", cfg, curClass.JobId);
            }
            else if (curClass.JobId == 16) // Miner
            {
                DrawMissionTableRow(387, "Class A", "Rare Ore Operational Survey", 100, "+15 I, +20 III, +20 IV", cfg, curClass.JobId);
                DrawMissionTableRow(382, "Class A", "Alloy Processing Materials", 100, "+12 II, +18 III, +18 IV", cfg, curClass.JobId);
                DrawMissionTableRow(378, "Class B", "Outer Sector Survey", 90, "+8 I, +12 II, +10 III", cfg, curClass.JobId);
                DrawMissionTableRow(374, "Class B", "Spire Cluster Excavation", 90, "+8 I, +10 II, +12 III", cfg, curClass.JobId);
                DrawMissionTableRow(371, "Class C", "Deep Shaft Excavation", 50, "+10 I, +10 II, +10 III", cfg, curClass.JobId);
                DrawMissionTableRow(361, "Class D", "Hub Vicinity Survey", 10, "+8 I, +6 II", cfg, curClass.JobId);
            }
            else if (curClass.JobId == 17) // Botanist
            {
                DrawMissionTableRow(432, "Class A", "Tanning Agents", 100, "+15 I, +20 III, +20 IV", cfg, curClass.JobId);
                DrawMissionTableRow(427, "Class A", "Flora Sample Collection", 100, "+12 II, +18 III, +18 IV", cfg, curClass.JobId);
                DrawMissionTableRow(423, "Class B", "Outer Sector Harvesting", 90, "+8 I, +12 II, +10 III", cfg, curClass.JobId);
                DrawMissionTableRow(419, "Class B", "Sylvan Cluster Harvesting", 90, "+8 I, +10 II, +12 III", cfg, curClass.JobId);
                DrawMissionTableRow(416, "Class C", "Deep Canopy Collection", 50, "+10 I, +10 II, +10 III", cfg, curClass.JobId);
                DrawMissionTableRow(406, "Class D", "Hub Vicinity Survey", 10, "+8 I, +6 II", cfg, curClass.JobId);
            }
            else // 8 Crafters (CRP, BSM, ARM, GSM, LTW, WVR, ALC, CUL)
            {
                ushort baseId = (ushort)((curClass.Index * 45) + 1);
                DrawMissionTableRow((ushort)(baseId + 26), "Class A", $"High-grade {curClass.Name} Production", 100, "+15 I, +20 III, +20 IV", cfg, curClass.JobId);
                DrawMissionTableRow((ushort)(baseId + 21), "Class A", $"Advanced {curClass.Name} Fieldwork", 100, "+12 II, +18 III, +18 IV", cfg, curClass.JobId);
                DrawMissionTableRow((ushort)(baseId + 13), "Class B", $"{curClass.Name} Technical Testing", 90, "+8 I, +12 II, +10 III", cfg, curClass.JobId);
                DrawMissionTableRow((ushort)(baseId + 6), "Class C", $"{curClass.Name} Custom Parts", 50, "+10 I, +10 II, +10 III", cfg, curClass.JobId);
                DrawMissionTableRow((ushort)(baseId + 0), "Class D", $"{curClass.Name} Fieldwork Provision", 10, "+8 I, +6 II", cfg, curClass.JobId);
            }

            ImGui.EndTable();
        }

        if (dirty) cfg.Save();
    }

    private void DrawMissionTableRow(ushort missionId, string tier, string name, int level, string rewards, Configuration cfg, uint targetJobId = 0)
    {
        ImGui.TableNextRow();
        ImGui.TableSetColumnIndex(0);
        ImGui.TextUnformatted(tier);

        ImGui.TableSetColumnIndex(1);
        ImGui.TextUnformatted(name);

        ImGui.TableSetColumnIndex(2);
        ImGui.TextUnformatted($"Lv. {level}");

        ImGui.TableSetColumnIndex(3);
        ImGui.TextColored(new Vector4(0.85f, 0.75f, 0.40f, 1f), rewards);

        ImGui.TableSetColumnIndex(4);
        if (ImGui.Button($"Initiate##btn_{missionId}", new Vector2(74, 20)))
        {
            var pl = Plugin.Objects.LocalPlayer;
            if (pl != null && targetJobId != 0 && pl.ClassJob.RowId != targetJobId)
            {
                JobSwitcher.SwitchToJob((byte)targetJobId);
            }
            Plugin.StellarMissions.InitiateMission(missionId);
            cfg.IsRunning = true;
            cfg.Save();
        }
    }

    private void DrawTribalLifecycleStrip(BotState state, float width)
    {
        string[] steps = { "1. ACCEPT", "2. FLY TO DEST", "3. GATHER / FISH", "4. TURN IN", "5. NEXT" };
        int activeStep = state switch
        {
            BotState.Scanning or BotState.Idle => 0,
            BotState.Mounting or BotState.Navigating => 1,
            BotState.Interacting or BotState.Gathering => 2,
            BotState.TurningIn or BotState.ReturningToBase or BotState.DebriefingResearch => 3,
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
        if (ImGui.Checkbox("Force 3D Flight (Disabled by default in Cosmic Exploration)", ref autoFly))
        {
            cfg.AutoFly = autoFly;
            dirty = true;
        }

        bool useStellarReturn = cfg.UseStellarReturn;
        if (ImGui.Checkbox("Use Stellar Return (Duty Action 1) for Fast Base Turn-in", ref useStellarReturn))
        {
            cfg.UseStellarReturn = useStellarReturn;
            dirty = true;
        }

        bool useStellarSprint = cfg.UseStellarSprint;
        if (ImGui.Checkbox("Use Stellar Sprint (Duty Action 2) When on Foot", ref useStellarSprint))
        {
            cfg.UseStellarSprint = useStellarSprint;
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
            ImGui.TextColored(new Vector4(0.2f, 0.9f, 0.4f, 1f), "✓ AutoHook detected — AutoCast, Hooking, and Preset control active.");

            if (ImGui.Button("🎣 Open AutoHook UI##openAhUi"))
            {
                Plugin.AutoHook.OpenAutoHookUI();
            }

            ImGui.SameLine();
            bool openOnStart = cfg.OpenAutoHookUiOnStart;
            if (ImGui.Checkbox("Open AutoHook UI upon arriving at fishing spot", ref openOnStart))
            {
                cfg.OpenAutoHookUiOnStart = openOnStart;
                dirty = true;
            }

            string preset = cfg.AutoHookCustomPreset;
            if (ImGui.InputText("AutoHook Preset Name", ref preset, 64))
            {
                cfg.AutoHookCustomPreset = preset;
                dirty = true;
            }
            ImGui.TextDisabled("AutoHook will activate this preset (or the specific mission preset) and commence fishing.");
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
            cfg.TotalMissionsCompleted = 0;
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
        ImGui.TextColored(new Vector4(0.9f, 0.7f, 0.3f, 1f), "System Diagnostics & Automation Log");
        ImGui.TextDisabled("Real-time telemetry of internal state transitions, AutoHook IPC, vnavmesh pathing, and Stellar Mission queries.");
        ImGui.Spacing();

        // Control Toolbar
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.55f, 0.85f, 0.85f));
        if (ImGui.Button("📋 Copy Full Log to Clipboard", new Vector2(210, 26)))
        {
            ImGui.SetClipboardText(LogManager.GetFormattedLog());
            lastCopiedLogTime = DateTime.UtcNow;
        }
        ImGui.PopStyleColor();

        ImGui.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.65f, 0.35f, 0.85f));
        if (ImGui.Button("💾 Save Log to File", new Vector2(160, 26)))
        {
            lastExportedLogPath = LogManager.ExportToFile();
        }
        ImGui.PopStyleColor();

        ImGui.SameLine();
        if (ImGui.Button("🗑️ Clear Log", new Vector2(110, 26)))
        {
            LogManager.Clear();
        }

        ImGui.SameLine();
        ImGui.Checkbox("Auto-scroll", ref autoScrollLogs);

        // Feedback messages
        if ((DateTime.UtcNow - lastCopiedLogTime).TotalSeconds < 4.0)
        {
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.3f, 1.0f, 0.4f, 1.0f), "✓ Copied to clipboard! Ready to paste.");
        }
        else if (!string.IsNullOrEmpty(lastExportedLogPath))
        {
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.4f, 0.9f, 1.0f, 1.0f), $"✓ Saved: {lastExportedLogPath}");
        }

        ImGui.Spacing();

        // Filter chips
        ImGui.TextDisabled("Filter by:");
        ImGui.SameLine();
        string[] filterNames = { "All", "State Machine", "IPC & AutoHook", "Stellar Missions", "Errors & Warnings" };
        for (int i = 0; i < filterNames.Length; i++)
        {
            bool isSelected = logFilterMode == i;
            Vector4 col = isSelected ? new Vector4(0.85f, 0.45f, 0.20f, 0.6f) : new Vector4(0.18f, 0.18f, 0.22f, 0.5f);
            ImGui.PushStyleColor(ImGuiCol.Button, col);
            if (ImGui.Button($"{filterNames[i]}##LogFilter_{i}", new Vector2(0, 22)))
            {
                logFilterMode = i;
            }
            ImGui.PopStyleColor();
            ImGui.SameLine();
        }
        ImGui.NewLine();
        ImGui.Separator();
        ImGui.Spacing();

        // Main log entries viewer
        var entries = LogManager.GetEntries();
        ImGui.BeginChild("##DiagnosticLogEventList", new Vector2(0, 0), true);

        int shownCount = 0;
        foreach (var entry in entries)
        {
            bool matches = logFilterMode switch
            {
                1 => entry.Level == LogLevel.State,
                2 => entry.Level == LogLevel.Ipc,
                3 => entry.Level == LogLevel.Mission,
                4 => entry.Level == LogLevel.Warning || entry.Level == LogLevel.Error,
                _ => true
            };
            if (!matches) continue;

            shownCount++;

            // Timestamp in muted gray
            ImGui.TextColored(new Vector4(0.50f, 0.50f, 0.55f, 1.0f), $"[{entry.Timestamp:HH:mm:ss.fff}]");
            ImGui.SameLine();

            // Level badge color
            Vector4 badgeColor = entry.Level switch
            {
                LogLevel.State => new Vector4(0.30f, 0.90f, 0.50f, 1.0f),
                LogLevel.Ipc => new Vector4(0.35f, 0.75f, 1.0f, 1.0f),
                LogLevel.Mission => new Vector4(0.95f, 0.75f, 0.30f, 1.0f),
                LogLevel.Warning => new Vector4(1.0f, 0.80f, 0.20f, 1.0f),
                LogLevel.Error => new Vector4(1.0f, 0.35f, 0.35f, 1.0f),
                _ => new Vector4(0.75f, 0.75f, 0.80f, 1.0f)
            };

            ImGui.TextColored(badgeColor, $"[{entry.Level,-7}]");
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.65f, 0.65f, 0.70f, 1.0f), $"[{entry.Source}]");
            ImGui.SameLine();
            ImGui.TextUnformatted(entry.Message);
        }

        if (shownCount == 0)
        {
            ImGui.TextDisabled("No log entries match the current filter.");
        }

        if (autoScrollLogs && ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - 20)
        {
            ImGui.SetScrollHereY(1.0f);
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
