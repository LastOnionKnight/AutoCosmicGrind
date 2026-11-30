using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Dalamud.Bindings.ImGui;

namespace AutoCosmicGrind.Core;

public enum LogLevel
{
    Info,
    State,
    Ipc,
    Mission,
    Warning,
    Error
}

public record LogEntry(
    DateTime Timestamp,
    LogLevel Level,
    string Source,
    string Message
);

public static class LogManager
{
    private static readonly object LockObj = new();
    private static readonly List<LogEntry> Entries = new(1024);
    private const int MaxEntries = 1000;

    public static IReadOnlyList<LogEntry> GetEntries()
    {
        lock (LockObj)
        {
            return Entries.ToArray();
        }
    }

    public static void Clear()
    {
        lock (LockObj)
        {
            Entries.Clear();
        }
    }

    public static void Log(LogLevel level, string source, string message)
    {
        var entry = new LogEntry(DateTime.Now, level, source, message);
        lock (LockObj)
        {
            Entries.Add(entry);
            if (Entries.Count > MaxEntries)
            {
                Entries.RemoveAt(0);
            }
        }

        // Also relay to Dalamud IPluginLog
        switch (level)
        {
            case LogLevel.Warning:
                Plugin.Log.Warning($"[{source}] {message}");
                break;
            case LogLevel.Error:
                Plugin.Log.Error($"[{source}] {message}");
                break;
            default:
                Plugin.Log.Info($"[{source}] {message}");
                break;
        }
    }

    public static void Info(string source, string message) => Log(LogLevel.Info, source, message);
    public static void State(string message) => Log(LogLevel.State, "State", message);
    public static void Ipc(string source, string message) => Log(LogLevel.Ipc, source, message);
    public static void Mission(string message) => Log(LogLevel.Mission, "Mission", message);
    public static void Warn(string source, string message) => Log(LogLevel.Warning, source, message);
    public static void Error(string source, string message, Exception? ex = null)
    {
        string fullMsg = ex != null ? $"{message}\n{ex}" : message;
        Log(LogLevel.Error, source, fullMsg);
    }

    public static string GetFormattedLog()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== AUTO COSMIC GRIND SYSTEM DIAGNOSTIC LOG ===");
        sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"Plugin Version: {typeof(LogManager).Assembly.GetName().Version}");
        var player = Plugin.Objects.LocalPlayer;
        sb.AppendLine($"Client Job: {player?.ClassJob.Value.Name.ExtractText()} (ID: {player?.ClassJob.RowId})");
        sb.AppendLine($"Running: {Plugin.Config.IsRunning} | Compact: {Plugin.Config.IsCompact}");
        sb.AppendLine($"State: {Plugin.StateMachine.CurrentState} | Status: {Plugin.StateMachine.StatusMessage}");
        sb.AppendLine($"Active Mission: {Plugin.StellarMissions.ActiveMissionName} (ID: {Plugin.StellarMissions.ActiveMissionId})");
        sb.AppendLine($"AutoHook Installed: {Plugin.AutoHook.IsInstalled} | Vnavmesh Ready: {Plugin.Vnavmesh.IsAvailable}");
        sb.AppendLine("================================================");
        sb.AppendLine();

        lock (LockObj)
        {
            foreach (var e in Entries)
            {
                sb.AppendLine($"[{e.Timestamp:HH:mm:ss.fff}] [{e.Level,-7}] [{e.Source}] {e.Message}");
            }
        }

        return sb.ToString();
    }

    public static string ExportToFile()
    {
        try
        {
            string configDir = Plugin.PluginInterface.GetPluginConfigDirectory();
            if (!Directory.Exists(configDir))
            {
                Directory.CreateDirectory(configDir);
            }

            string logPath = Path.Combine(configDir, "AutoCosmicGrind.log");
            File.WriteAllText(logPath, GetFormattedLog());
            Info("LogManager", $"Exported diagnostic log to {logPath}");
            return logPath;
        }
        catch (Exception ex)
        {
            Error("LogManager", "Failed exporting log to file", ex);
            return string.Empty;
        }
    }
}
