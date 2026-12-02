using System.Numerics;
using Dalamud.Bindings.ImGui;
using Glasswork;
using Glasswork.Backend;

namespace AutoCosmicGrind.UI;

public static class WindowChrome
{
    private const int ColorCount = 10;
    private const int GlassStyleVars = 1;
    private static int pushedGlassVars = 0;

    public static ImGuiWindowFlags Flags(Look look, ImGuiWindowFlags flags) =>
        look.PanelMaterial.IsGlass ? flags | ImGuiWindowFlags.NoBackground : flags;

    public static void Push(Look look)
    {
        ImGui.PushStyleColor(ImGuiCol.WindowBg, look.Background.ToAbgr());
        ImGui.PushStyleColor(ImGuiCol.TitleBg, look.SecondaryBackground.ToAbgr());
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive, look.SecondaryBackground.ToAbgr());
        ImGui.PushStyleColor(ImGuiCol.TitleBgCollapsed, look.SecondaryBackground.ToAbgr());
        ImGui.PushStyleColor(ImGuiCol.Text, look.Label.ToAbgr());
        ImGui.PushStyleColor(ImGuiCol.Border, look.Separator.ToAbgr());
        ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, Color.Transparent.ToAbgr());
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, look.Fill.ToAbgr());
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabHovered, look.SecondaryLabel.ToAbgr());
        ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabActive, look.Label.ToAbgr());
        if (look.PanelMaterial.IsGlass)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, look.RadiusExtraLarge * Frame.Scale);
            pushedGlassVars = GlassStyleVars;
        }
        else
        {
            pushedGlassVars = 0;
        }
    }

    public static void Pop(Look look)
    {
        if (pushedGlassVars > 0)
        {
            ImGui.PopStyleVar(pushedGlassVars);
            pushedGlassVars = 0;
        }

        ImGui.PopStyleColor(ColorCount);
    }

    public static void DrawBody(Look look)
    {
        if (!look.PanelMaterial.IsGlass)
        {
            return;
        }

        var drawList = ImGui.GetWindowDrawList();
        var window = Rect.FromSize(ImGui.GetWindowPos(), ImGui.GetWindowSize());
        var body = new Rect(new Vector2(window.X, window.Y + ImGuiP.GetCurrentWindowRead().TitleBarHeight()), window.Max);
        if (body.IsEmpty)
        {
            return;
        }

        drawList.PushClipRect(body.Min, body.Max, false);
        Paint.Material(drawList, window, Corners.All(look.RadiusExtraLarge * Frame.Scale), look.CornerStyle, in look.PanelMaterial, look, Frame.Glass, Frame.Scale);
        drawList.PopClipRect();
    }
}
