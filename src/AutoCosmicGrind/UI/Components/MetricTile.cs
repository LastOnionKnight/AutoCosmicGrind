using System.Numerics;
using Dalamud.Bindings.ImGui;
using Glasswork;

namespace AutoCosmicGrind.UI.Components;

public static class MetricTile
{
    public static void Draw(string label, string value, string subtitle, Vector2 size, Vector4 accentColor)
    {
        var drawList = ImGui.GetWindowDrawList();
        var cursor = ImGui.GetCursorScreenPos();

        // Background card
        var min = cursor;
        var max = cursor + size;
        uint bgCol = ImGui.GetColorU32(new Vector4(0.12f, 0.12f, 0.15f, 0.65f));
        uint borderCol = ImGui.GetColorU32(new Vector4(accentColor.X, accentColor.Y, accentColor.Z, 0.35f));

        drawList.AddRectFilled(min, max, bgCol, 6.0f);
        drawList.AddRect(min, max, borderCol, 6.0f, ImDrawFlags.None, 1.0f);

        // Text rendering
        float pad = 8.0f;
        drawList.AddText(min + new Vector2(pad, pad), ImGui.GetColorU32(new Vector4(0.7f, 0.7f, 0.75f, 1.0f)), label);

        // Value (bold/accent)
        drawList.AddText(min + new Vector2(pad, pad + 18.0f), ImGui.GetColorU32(accentColor), value);

        // Subtitle
        if (!string.IsNullOrEmpty(subtitle))
        {
            drawList.AddText(min + new Vector2(pad, max.Y - cursor.Y - 18.0f), ImGui.GetColorU32(new Vector4(0.5f, 0.5f, 0.55f, 1.0f)), subtitle);
        }

        // Advance ImGui cursor
        ImGui.Dummy(size);
    }
}
