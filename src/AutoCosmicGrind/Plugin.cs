using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Glasswork;
using Glasswork.Dalamud;
using System;
using System.Numerics;
using AutoCosmicGrind.Core;
using AutoCosmicGrind.IPC;
using AutoCosmicGrind.UI;

namespace AutoCosmicGrind;

public sealed class Plugin : IDalamudPlugin
{
    public string Name => "Auto Cosmic Grind";
    private const string CommandName = "/acg";

    [PluginService] public static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] public static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] public static IClientState ClientState { get; private set; } = null!;
    [PluginService] public static IFramework Framework { get; private set; } = null!;
    [PluginService] public static IDataManager Data { get; private set; } = null!;
    [PluginService] public static IObjectTable Objects { get; private set; } = null!;
    [PluginService] public static ITargetManager Targets { get; private set; } = null!;
    [PluginService] public static IChatGui Chat { get; private set; } = null!;
    [PluginService] public static IGameGui GameGui { get; private set; } = null!;
    [PluginService] public static IPluginLog Log { get; private set; } = null!;
    [PluginService] public static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] public static ICondition Condition { get; private set; } = null!;

    public static Configuration Config { get; private set; } = null!;
    public static GlassworkHost GlassworkHost { get; private set; } = null!;
    public static VnavmeshIpc Vnavmesh { get; private set; } = null!;
    public static AutoHookIntegration AutoHook { get; private set; } = null!;
    public static ArtisanIntegration Artisan { get; private set; } = null!;
    public static GatheringStateMachine StateMachine { get; private set; } = null!;
    public static StellarMissionHandler StellarMissions { get; private set; } = null!;
    public static MechaOpsHandler MechaOps { get; private set; } = null!;
    public static MainWindow MainWindow { get; private set; } = null!;
    public static WindowSystem WindowSystem { get; private set; } = new("AutoCosmicGrind");

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Inject(this);

        Config = Configuration.Load();
        Vnavmesh = new VnavmeshIpc();
        AutoHook = new AutoHookIntegration();
        Artisan = new ArtisanIntegration(pluginInterface);
        StellarMissions = new StellarMissionHandler();
        MechaOps = new MechaOpsHandler();

        GlassworkHost = new GlassworkHost(PluginInterface, Log);
        GlassworkHost.Look = Look.Eorzea();
        GlassworkHost.FollowGameTheme = true;

        StateMachine = new GatheringStateMachine();
        MainWindow = new MainWindow();

        WindowSystem.AddWindow(MainWindow);
        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += () => MainWindow.IsOpen = true;
        PluginInterface.UiBuilder.OpenMainUi += () => MainWindow.Toggle();

        Framework.Update += OnFrameworkUpdate;

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Toggle Auto Cosmic Grind HUD: /acg (toggle), /acg start, /acg stop, /acg status"
        });

        Log.Info($"[{Name}] loaded successfully. Running={Config.IsRunning}.");
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        MechaOps.Update();
        StateMachine.Update();
    }

    private void OnCommand(string command, string args)
    {
        var trimmed = args.Trim().ToLowerInvariant();
        switch (trimmed)
        {
            case "start":
            case "run":
            case "on":
                Config.IsRunning = true;
                Config.Save();
                Chat.Print("[Auto Cosmic Grind] Gathering loop started.");
                break;
            case "stop":
            case "pause":
            case "off":
                Config.IsRunning = false;
                Config.Save();
                Vnavmesh.Stop();
                Chat.Print("[Auto Cosmic Grind] Gathering loop stopped.");
                break;
            case "status":
                Chat.Print($"[Auto Cosmic Grind] State: {StateMachine.CurrentState}, Running: {Config.IsRunning}, Nodes: {Config.TotalNodesGathered}, Items: {Config.TotalItemsGathered}");
                break;
            case "menu":
            case "gui":
            case "window":
                MainWindow.IsOpen = true;
                Config.IsCompact = false;
                Config.Save();
                break;
            default:
                if (!MainWindow.IsOpen)
                {
                    MainWindow.IsOpen = true;
                    Config.IsCompact = false;
                    Config.Save();
                }
                else
                {
                    MainWindow.IsOpen = false;
                }
                break;
        }
    }

    public void Dispose()
    {
        CommandManager.RemoveHandler(CommandName);
        Framework.Update -= OnFrameworkUpdate;
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        WindowSystem.RemoveAllWindows();
        Vnavmesh.Stop();
        GlassworkHost.Dispose();
        Log.Info($"[{Name}] disposed.");
    }
}
