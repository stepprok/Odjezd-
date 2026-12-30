using ImGuiNET;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace OdjezdEditor;

// Tmavé „skleněné“ téma s jantarovým akcentem jako na návěstidle.
public static class UiTheme
{
    public static readonly NVec4 Accent = new(1.00f, 0.71f, 0.23f, 1f);
    public static readonly NVec4 Green = new(0.33f, 0.86f, 0.56f, 1f);
    public static readonly NVec4 Blue = new(0.36f, 0.66f, 1.00f, 1f);
    public static readonly NVec4 Muted = new(0.55f, 0.59f, 0.68f, 1f);
    public static readonly NVec4 Panel = new(0.066f, 0.075f, 0.102f, 1f);
    public static readonly NVec4 Card = new(0.118f, 0.133f, 0.176f, 1f);

    public static NVec4 Alpha(NVec4 color, float a) => new(color.X, color.Y, color.Z, a);

    public static void Apply()
    {
        var style = ImGui.GetStyle();
        style.WindowRounding = 0;
        style.ChildRounding = 8;
        style.FrameRounding = 7;
        style.PopupRounding = 10;
        style.GrabRounding = 7;
        style.ScrollbarRounding = 8;
        style.WindowBorderSize = 1;
        style.FrameBorderSize = 0;
        style.WindowPadding = new NVec2(12, 10);
        style.FramePadding = new NVec2(10, 7);
        style.ItemSpacing = new NVec2(8, 7);
        style.ScrollbarSize = 11;
        style.GrabMinSize = 12;

        var c = style.Colors;
        void Set(ImGuiCol id, NVec4 value) => c[(int)id] = value;

        Set(ImGuiCol.Text, new NVec4(0.91f, 0.93f, 0.97f, 1f));
        Set(ImGuiCol.TextDisabled, Muted);
        Set(ImGuiCol.WindowBg, Panel);
        Set(ImGuiCol.PopupBg, new NVec4(0.085f, 0.096f, 0.130f, 0.98f));
        Set(ImGuiCol.MenuBarBg, new NVec4(0.045f, 0.052f, 0.072f, 1f));
        Set(ImGuiCol.Border, new NVec4(1f, 1f, 1f, 0.07f));
        Set(ImGuiCol.FrameBg, Card);
        Set(ImGuiCol.FrameBgHovered, new NVec4(0.165f, 0.186f, 0.245f, 1f));
        Set(ImGuiCol.FrameBgActive, new NVec4(0.205f, 0.230f, 0.300f, 1f));
        Set(ImGuiCol.TitleBg, Panel);
        Set(ImGuiCol.TitleBgActive, new NVec4(0.095f, 0.108f, 0.145f, 1f));
        Set(ImGuiCol.Button, Card);
        Set(ImGuiCol.ButtonHovered, Alpha(Accent, 0.30f));
        Set(ImGuiCol.ButtonActive, Alpha(Accent, 0.55f));
        Set(ImGuiCol.Header, Alpha(Accent, 0.20f));
        Set(ImGuiCol.HeaderHovered, Alpha(Accent, 0.30f));
        Set(ImGuiCol.HeaderActive, Alpha(Accent, 0.45f));
        Set(ImGuiCol.CheckMark, Accent);
        Set(ImGuiCol.SliderGrab, Alpha(Accent, 0.85f));
        Set(ImGuiCol.SliderGrabActive, Accent);
        Set(ImGuiCol.Separator, new NVec4(1f, 1f, 1f, 0.08f));
        Set(ImGuiCol.ScrollbarBg, new NVec4(0, 0, 0, 0));
        Set(ImGuiCol.ScrollbarGrab, new NVec4(1f, 1f, 1f, 0.12f));
    }
}
