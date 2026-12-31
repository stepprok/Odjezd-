using ImGuiNET;
using Microsoft.Xna.Framework;
using RailwayShared.Data;
using NVec2 = System.Numerics.Vector2;
using NVec3 = System.Numerics.Vector3;
using NVec4 = System.Numerics.Vector4;

namespace OdjezdEditor;

public partial class EditorGame
{
    private const int ToolbarWidth = 82, HierarchyWidth = 220, InspectorWidth = 300;
    private const int AssetsHeight = 140, StatusHeight = 36;

    private int MenuHeight = 31;
    private bool _showGraphics;

    private bool _showHierarchy = true, _showInspector = true, _showAssets = true;
    private string? _popup;
    private string _fileName = "nova-trat";
    private string _before = "";
    private Action? _pending;

    private int LeftWidth => ToolbarWidth + (_showHierarchy ? HierarchyWidth : 0);
    private int RightWidth => _showInspector ? InspectorWidth : 0;
    private int BottomHeight => StatusHeight + (_showAssets ? AssetsHeight : 0);
    private int ScreenWidth => GraphicsDevice.PresentationParameters.BackBufferWidth;
    private int ScreenHeight => GraphicsDevice.PresentationParameters.BackBufferHeight;

    protected override Rectangle SceneArea => _route != null || _screen != MenuScreen.None
        ? new(0, 0, ScreenWidth, ScreenHeight)
        : new(LeftWidth, MenuHeight, Math.Max(1, ScreenWidth - LeftWidth - RightWidth),
              Math.Max(1, ScreenHeight - MenuHeight - BottomHeight));

    protected override void Draw(GameTime gameTime)
    {
        DrawTrainPreview(gameTime);   // do textury, ještě před scénou
        base.Draw(gameTime);

        _ui.BeginFrame(gameTime);
        if (_loading)
        {
            DrawLoadingScreen();
            _ui.EndFrame();
            return;
        }
        if (_route != null) { DrawDriveHud(); _ui.EndFrame(); return; }
        if (_screen != MenuScreen.None) { DrawGameMenu(); _ui.EndFrame(); return; }
        MenuHeight = (int)ImGui.GetFrameHeight();
        DrawMenu();
        DrawToolbar();
        if (_showHierarchy) DrawHierarchy();
        if (_showInspector) DrawInspector();
        if (_showAssets) DrawAssets();
        DrawStatusBar();
        DrawTrackLabels();
        DrawBuildPanel();
        DrawTileBar();
        DrawStations();
        DrawSignals();
        DrawNature();
        DrawStructures();
        DrawObjects();
        DrawScenarios();
        DrawGraphicsPanel();
        DrawViewportBadge();
        DrawDialogs();
        _ui.EndFrame();
    }

    private static void BeginPanel(string name, float x, float y, float w, float h,
                                   ImGuiWindowFlags extra = ImGuiWindowFlags.None)
    {
        ImGui.SetNextWindowPos(new NVec2(x, y));
        ImGui.SetNextWindowSize(new NVec2(w, h));
        ImGui.Begin(name, ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse |
                          ImGuiWindowFlags.NoSavedSettings | extra);
    }

    private void Guard(Action action)
    {
        if (!_dirty) action();
        else
        {
            _pending = action;
            _popup = "Unsaved changes";
        }
    }

    private void OpenSaveAs()
    {
        if (!_unnamed) _fileName = Path.GetFileNameWithoutExtension(MapPath);
        _popup = "Save as";
    }

    private void DrawMenu()
    {
        if (!ImGui.BeginMainMenuBar()) return;

        ImGui.PushFont(ImGuiRenderer.TitleFont);
        ImGui.TextColored(UiTheme.Accent, "ODJEZD!");
        ImGui.PopFont();
        ImGui.Dummy(new NVec2(10, 0));

        if (ImGui.BeginMenu("File"))
        {
            if (ImGui.MenuItem("New project", "Ctrl+N")) Guard(NewProject);
            if (ImGui.MenuItem("Open project...", "Ctrl+O")) Guard(() => _popup = "Open project");
            if (ImGui.MenuItem("Save", "Ctrl+S")) Save();
            if (ImGui.MenuItem("Save as...", "Ctrl+Shift+S")) OpenSaveAs();
            ImGui.Separator();
            if (ImGui.MenuItem("Exit")) Guard(Exit);
            ImGui.EndMenu();
        }
        if (ImGui.BeginMenu("Edit"))
        {
            if (ImGui.MenuItem("Undo", "Ctrl+Z", false, _history.CanUndo)) Undo();
            if (ImGui.MenuItem("Redo", "Ctrl+Y", false, _history.CanRedo)) Redo();
            if (ImGui.MenuItem("Delete", "Del", false, _selected >= 0 || HasSegment)) DeleteSelected();
            ImGui.EndMenu();
        }
        if (ImGui.BeginMenu("View"))
        {
            ImGui.MenuItem("Scene hierarchy", "", ref _showHierarchy);
            ImGui.MenuItem("Inspector", "", ref _showInspector);
            ImGui.MenuItem("Project browser", "", ref _showAssets);
            ImGui.MenuItem("Graphics", "", ref _showGraphics);
            ImGui.Separator();
            if (ImGui.MenuItem("Reset camera")) Camera.Reset();
            ImGui.EndMenu();
        }
        if (ImGui.BeginMenu("Create"))
        {
            ImGui.MenuItem("Station", "later", false, false);
            ImGui.MenuItem("Building", "later", false, false);
            ImGui.EndMenu();
        }
        if (ImGui.BeginMenu("Terrain"))
        {
            ImGui.MenuItem("Terrain sculpting", "later", false, false);
            ImGui.EndMenu();
        }
        if (ImGui.BeginMenu("Koleje"))
        {
            if (ImGui.MenuItem("Stavba a doprava", "", _tool == Tool.Build)) _tool = Tool.Build;
            ImGui.Separator();
            if (ImGui.MenuItem("Delete selected point", "", false, _selected >= 0)) DeleteSelected();
            ImGui.EndMenu();
        }
        if (ImGui.BeginMenu("Tools"))
        {
            if (ImGui.MenuItem("Select", "", _tool == Tool.Select)) _tool = Tool.Select;
            ImGui.Separator();
            if (ImGui.MenuItem("Play / test route", "F5")) PlayRoute();
            ImGui.EndMenu();
        }
        if (ImGui.BeginMenu("Settings"))
        {
            var io = ImGui.GetIO();
            float scale = io.FontGlobalScale;
            if (ImGui.SliderFloat("Text size", ref scale, 0.8f, 1.3f)) io.FontGlobalScale = scale;
            ImGui.EndMenu();
        }
        if (ImGui.BeginMenu("Help"))
        {
            ImGui.Text("Right mouse: rotate camera\nWheel: zoom\nWASD: move\nLeft click: select / place point");
            ImGui.EndMenu();
        }

        ImGui.EndMainMenuBar();
    }

    private enum Icon { Select, Place, Track, Delete, Undo, Redo, Play, Graphics }

    private static void PanelTitle(string text)
    {
        ImGui.PushFont(ImGuiRenderer.TitleFont);
        ImGui.Text(text);
        ImGui.PopFont();
        var p = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddRectFilled(p, new NVec2(p.X + 28, p.Y + 3), ImGui.GetColorU32(UiTheme.Accent), 2);
        ImGui.Dummy(new NVec2(0, 10));
    }

    // Čtvercové tlačítko s ikonou nakreslenou čarami (nepotřebuje žádné soubory).
    private bool ToolButton(string label, Icon icon, bool active, bool enabled, string tooltip)
    {
        var p = ImGui.GetCursorScreenPos();
        var size = new NVec2(58, 48);
        ImGui.BeginDisabled(!enabled);
        bool clicked = ImGui.InvisibleButton(label, size);
        bool hovered = ImGui.IsItemHovered();
        ImGui.EndDisabled();

        var draw = ImGui.GetWindowDrawList();
        var back = active ? UiTheme.Alpha(UiTheme.Accent, 0.22f) : hovered ? new NVec4(1, 1, 1, 0.08f) : UiTheme.Card;
        draw.AddRectFilled(p, p + size, ImGui.GetColorU32(back), 10);
        if (active) draw.AddRect(p, p + size, ImGui.GetColorU32(UiTheme.Accent), 10, ImDrawFlags.None, 1.5f);

        var tint = !enabled ? UiTheme.Alpha(UiTheme.Muted, 0.45f)
                 : active ? UiTheme.Accent
                 : icon == Icon.Play ? UiTheme.Green : new NVec4(0.90f, 0.92f, 0.96f, 1);
        uint c = ImGui.GetColorU32(tint);
        var m = p + new NVec2(29, 18);
        NVec2 V(float x, float y) => m + new NVec2(x, y);

        switch (icon)
        {
            case Icon.Select:
                draw.AddTriangleFilled(V(-6, -11), V(9, 3), V(-6, 9), c);
                draw.AddLine(V(0, 3), V(5, 11), c, 3);
                break;
            case Icon.Place:
                draw.AddCircle(m, 9, c, 24, 2);
                draw.AddLine(V(-5, 0), V(5, 0), c, 2);
                draw.AddLine(V(0, -5), V(0, 5), c, 2);
                break;
            case Icon.Track:
                draw.AddLine(V(-8, 11), V(-4, -11), c, 2.5f);
                draw.AddLine(V(8, 11), V(4, -11), c, 2.5f);
                for (int i = -1; i <= 1; i++) draw.AddLine(V(-10, i * 7), V(10, i * 7), c, 2);
                break;
            case Icon.Delete:
                draw.AddLine(V(-8, -8), V(8, 8), c, 2.5f);
                draw.AddLine(V(-8, 8), V(8, -8), c, 2.5f);
                break;
            case Icon.Undo:
            case Icon.Redo:
                float d = icon == Icon.Undo ? 1 : -1;
                draw.AddBezierCubic(V(-7 * d, -2), V(-1 * d, -10), V(9 * d, -7), V(8 * d, 8), c, 2.5f);
                draw.AddTriangleFilled(V(-11 * d, 2), V(-9 * d, -9), V(-1 * d, 0), c);
                break;
            case Icon.Play:
                draw.AddTriangleFilled(V(-6, -10), V(10, 0), V(-6, 10), c);
                break;
            case Icon.Graphics:
                draw.AddCircleFilled(m, 5, c, 16);
                for (int i = 0; i < 8; i++)
                {
                    var (sin, cos) = MathF.SinCos(i * MathF.PI / 4);
                    draw.AddLine(V(cos * 8, sin * 8), V(cos * 11, sin * 11), c, 2);
                }
                break;
        }

        var text = ImGui.CalcTextSize(label) * 0.8f;
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 0.8f, p + new NVec2((size.X - text.X) / 2, 32),
                     ImGui.GetColorU32(enabled ? UiTheme.Muted : UiTheme.Alpha(UiTheme.Muted, 0.45f)), label);

        if (hovered && enabled) ImGui.SetTooltip(tooltip);
        return clicked && enabled;
    }

    private void DrawToolbar()
    {
        BeginPanel("##tools", 0, MenuHeight, ToolbarWidth, ScreenHeight - MenuHeight - BottomHeight,
                   ImGuiWindowFlags.NoTitleBar);
        if (ToolButton("Select", Icon.Select, _tool == Tool.Select, true, "Vybrat bod")) _tool = Tool.Select;
        if (ToolButton("Tily", Icon.Place, _tool == Tool.Tiles, true, "Rozšířit mapu")) _tool = Tool.Tiles;
        if (ToolButton("Koleje", Icon.Track, _tool == Tool.Build, true, "Stavba a doprava")) _tool = Tool.Build;
        if (ToolButton("Stanice", Icon.Track, _tool == Tool.Stations, true, "Stanice")) _tool = Tool.Stations;
        if (ToolButton("Signály", Icon.Graphics, _tool == Tool.Signals, true, "Signály")) _tool = Tool.Signals;
        if (ToolButton("Příroda", Icon.Place, _tool == Tool.Nature, true, "Příroda")) _tool = Tool.Nature;
        if (ToolButton("Stavby", Icon.Place, _tool == Tool.Structures, true, "Stavby")) _tool = Tool.Structures;
        if (ToolButton("Objekty", Icon.Place, _tool == Tool.Objects, true, "Objekty (.sco)")) _tool = Tool.Objects;
        if (ToolButton("Jízda", Icon.Play, _tool == Tool.Scenarios, true, "Jízda")) _tool = Tool.Scenarios;
        ImGui.Separator();
        if (ToolButton("Delete", Icon.Delete, false, _selected >= 0 || HasSegment, "Smazat (Del)")) DeleteSelected();
        if (ToolButton("Undo", Icon.Undo, false, _history.CanUndo, "Zpět (Ctrl+Z)")) Undo();
        if (ToolButton("Redo", Icon.Redo, false, _history.CanRedo, "Znovu (Ctrl+Y)")) Redo();
        ImGui.Separator();
        if (ToolButton("Play", Icon.Play, false, true, "Vyzkoušet trať (F5)")) PlayRoute();
        if (ToolButton("Graphics", Icon.Graphics, _showGraphics, true, "Nastavení grafiky")) _showGraphics = !_showGraphics;
        ImGui.End();
    }

    private void DrawHierarchy()
    {
        BeginPanel("##hierarchy", ToolbarWidth, MenuHeight, HierarchyWidth,
                   ScreenHeight - MenuHeight - BottomHeight, ImGuiWindowFlags.NoTitleBar);
        PanelTitle("Scene");
        if (ImGui.TreeNodeEx($"Track points ({Map.Points.Count})###track",
                             ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.SpanAvailWidth))
        {
            for (int i = 0; i < Map.Points.Count; i++)
                if (ImGui.Selectable($"Point {i + 1}", _selected == i))
                {
                    _selected = i;
                    _segment = -1;
                    RebuildScene();
                }
            ImGui.TreePop();
        }
        ImGui.Bullet();
        ImGui.TextColored(UiTheme.Blue, $"Segments: {Map.Segments.Count}");
        ImGui.Bullet();
        ImGui.TextColored(UiTheme.Green, "Terrain");
        ImGui.Bullet();
        ImGui.TextColored(UiTheme.Accent, "Test building");
        ImGui.End();
    }

    private void DrawInspector()
    {
        BeginPanel("##inspector", ScreenWidth - InspectorWidth, MenuHeight, InspectorWidth,
                   ScreenHeight - MenuHeight - BottomHeight, ImGuiWindowFlags.NoTitleBar);
        PanelTitle("Inspector");

        // stav před úpravou, aby šla vrátit přes Undo
        if (!ImGui.IsAnyItemActive()) _before = Snapshot();

        ImGui.TextDisabled("MAP NAME");
        ImGui.SetNextItemWidth(-1);
        string name = Map.Name;
        if (ImGui.InputText("##name", ref name, 100))
        {
            Map.Name = name;
            Changed();
        }
        if (ImGui.IsItemDeactivatedAfterEdit()) _history.Push(_before);

        ImGui.Dummy(new NVec2(0, 8));
        ImGui.Separator();
        if (_selected >= 0 && _selected < Map.Points.Count)
        {
            var p = Map.Points[_selected];
            var position = new NVec3(p.X, p.Y, p.Z);
            ImGui.TextDisabled($"POINT {_selected + 1} POSITION (X, Y, Z in m)");
            ImGui.SetNextItemWidth(-1);
            if (ImGui.DragFloat3("##position", ref position, 0.1f))
            {
                Map.Points[_selected] = new TrackPoint(position.X, position.Y, position.Z);
                Changed();
            }
            if (ImGui.IsItemDeactivatedAfterEdit()) _history.Push(_before);
        }
        else if (HasSegment)
        {
            var segment = Map.Segments[_segment];
            ImGui.Text($"Vybraný úsek {_segment + 1}");
            DrawStylePicker(segment.Style, segment.Wires, (s, w) => SetKind(segment with { Style = s, Wires = w }));
            if (ImGui.Button("Smazat (Del)")) DeleteSegment();
        }
        else ImGui.TextDisabled("Nothing selected");

        ImGui.End();
    }

    private void DrawAssets()
    {
        BeginPanel("##assets", 0, ScreenHeight - BottomHeight, ScreenWidth, AssetsHeight,
                   ImGuiWindowFlags.NoTitleBar);
        PanelTitle("Projects");
        ImGui.TextDisabled("data/  (double-click to open)");

        float right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        foreach (var file in MapFiles())
        {
            var label = Path.GetFileName(file);
            bool current = Path.GetFullPath(MapPath) == file;
            ImGui.PushStyleColor(ImGuiCol.Button, current ? UiTheme.Alpha(UiTheme.Accent, 0.25f) : UiTheme.Card);
            ImGui.Button(label, new NVec2(170, 44));
            ImGui.PopStyleColor();
            if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                var path = file;
                Guard(() => Open(path));
            }
            if (ImGui.GetItemRectMax().X + 180 < right) ImGui.SameLine();
        }
        ImGui.End();
    }

    private void DrawStatusBar()
    {
        BeginPanel("##status", 0, ScreenHeight - StatusHeight, ScreenWidth, StatusHeight,
                   ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar);
        ImGui.TextColored(_dirty ? UiTheme.Accent : UiTheme.Green, _dirty ? "Unsaved changes" : "Saved");
        ImGui.SameLine(0, 24);
        ImGui.Text(_status);
        ImGui.SameLine(0, 24);
        ImGui.TextDisabled($"Tool: {_tool}    Points: {Map.Points.Count}    Segments: {Map.Segments.Count}    " +
                           $"{ImGui.GetIO().Framerate:0} FPS");
        ImGui.End();
    }

    private void DrawViewportBadge()
    {
        const string hint = "RMB rotate  |  wheel zoom  |  WASD move";
        var size = ImGui.CalcTextSize(hint);
        var area = SceneArea;
        var p = new NVec2(area.Right - size.X - 26, area.Bottom - size.Y - 22);
        if (p.X < area.Left) return;
        var draw = ImGui.GetBackgroundDrawList();
        draw.AddRectFilled(p, p + size + new NVec2(16, 10), ImGui.GetColorU32(new NVec4(0.03f, 0.04f, 0.06f, 0.65f)), 9);
        draw.AddText(p + new NVec2(8, 5), ImGui.GetColorU32(new NVec4(1, 1, 1, 0.82f)), hint);
    }

    private void DrawGraphicsPanel()
    {
        if (!_showGraphics) return;

        var area = SceneArea;
        ImGui.SetNextWindowPos(new NVec2(area.Right - 14, area.Y + 14), ImGuiCond.Always, new NVec2(1, 0));
        ImGui.SetNextWindowSizeConstraints(new NVec2(300, 100), new NVec2(300, MathF.Max(100, area.Height - 70)));
        ImGui.SetNextWindowBgAlpha(0.90f);
        if (ImGui.Begin("Graphics", ref _showGraphics, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove |
                                                       ImGuiWindowFlags.NoSavedSettings))
        {
            var v = Visuals;
            ImGui.Checkbox("Soft shadows", ref v.Shadows);
            ImGui.Checkbox("Ambient occlusion", ref v.AmbientOcclusion);
            ImGui.Checkbox("Volumetric light", ref v.Volumetric);
            ImGui.Checkbox("Planar reflection", ref v.Reflections);
            ImGui.Checkbox("Particles", ref v.Particles);
            ImGui.Checkbox("Color grade", ref v.ColorGrade);
            ImGui.Separator();
            ImGui.PushItemWidth(150);
            ImGui.SliderFloat("Sun direction", ref v.SunAzimuth, 0, 360, "%.0f");
            ImGui.SliderFloat("Sun height", ref v.SunElevation, 5, 80, "%.0f");
            ImGui.SliderFloat("Exposure", ref v.Exposure, 0.3f, 2f);
            ImGui.SliderFloat("Saturation", ref v.Saturation, 0.5f, 1.6f);
            ImGui.SliderFloat("Contrast", ref v.Contrast, 0.8f, 1.4f);
            ImGui.SliderFloat("Light shafts", ref v.VolumetricStrength, 0, 3f);
            ImGui.SliderFloat("Puddles", ref v.Puddles, 0, 1f);
            ImGui.PopItemWidth();
        }
        ImGui.End();
    }

    private static string[] MapFiles()
    {
        var folder = ProjectPaths.Resolve("data");
        return Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*.json").Select(Path.GetFullPath).ToArray()
            : Array.Empty<string>();
    }

    private void DrawDialogs()
    {
        if (_popup != null)
        {
            ImGui.OpenPopup(_popup);
            _popup = null;
        }

        const ImGuiWindowFlags flags = ImGuiWindowFlags.AlwaysAutoResize;

        if (ImGui.BeginPopupModal("Open project", flags))
        {
            foreach (var file in MapFiles())
                if (ImGui.Selectable(Path.GetFileName(file)))
                    Open(file);
            if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        if (ImGui.BeginPopupModal("Save as", flags))
        {
            ImGui.InputText("File name", ref _fileName, 60);
            bool valid = !string.IsNullOrWhiteSpace(_fileName)
                         && _fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
            var path = valid ? Path.GetFullPath(ProjectPaths.Resolve($"data/{_fileName}.json")) : "";
            if (valid && File.Exists(path)) ImGui.Text("This file exists and will be overwritten.");

            if (ImGui.Button("Save") && valid && SaveTo(path)) ImGui.CloseCurrentPopup();
            ImGui.SameLine();
            if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        if (ImGui.BeginPopupModal("Unsaved changes", flags))
        {
            ImGui.Text("Discard unsaved changes?");
            if (ImGui.Button("Discard"))
            {
                ImGui.CloseCurrentPopup();
                _pending?.Invoke();
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
    }
}