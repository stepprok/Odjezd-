using ImGuiNET;
using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace OdjezdEditor;

// Loading screen: nejdřív se vykreslí overlay, teprve další snímek běží těžká práce,
// ať okno „nezamrzne“ bez odezvy.
public partial class EditorGame
{
    private bool _loading;
    private bool _loadingDrawn;          // už jsme aspoň 1× vykreslili loading
    private string _loadingTitle = "Načítání…";
    private string _loadingDetail = "";
    private float _loadingProgress;      // 0–1
    private float _loadingAnim;
    private Action? _loadingWork;        // provede se po prvním vykreslení
    private readonly Queue<(string Detail, float Progress, Action Step)> _loadingSteps = new();

    private bool IsLoading => _loading;

    /// <summary>Jednorázová práce (mapa, scéna). Loading se ukáže aspoň 1 frame.</summary>
    private void BeginLoading(string title, Action work, string detail = "Připravuji…")
    {
        _loading = true;
        _loadingDrawn = false;
        _loadingTitle = title;
        _loadingDetail = detail;
        _loadingProgress = 0.05f;
        _loadingAnim = 0;
        _loadingWork = work;
        _loadingSteps.Clear();
    }

    /// <summary>Vícekrokové načítání s postupným progress barem.</summary>
    private void BeginLoadingSteps(string title, IEnumerable<(string Detail, float Progress, Action Step)> steps)
    {
        _loading = true;
        _loadingDrawn = false;
        _loadingTitle = title;
        _loadingDetail = "Připravuji…";
        _loadingProgress = 0.02f;
        _loadingAnim = 0;
        _loadingWork = null;
        _loadingSteps.Clear();
        foreach (var s in steps)
            _loadingSteps.Enqueue(s);
    }

    private void UpdateLoading(float dt)
    {
        if (!_loading) return;
        _loadingAnim += dt;

        // počkej, až se loading aspoň jednou vykreslí
        if (!_loadingDrawn) return;

        try
        {
            if (_loadingSteps.Count > 0)
            {
                var (detail, progress, step) = _loadingSteps.Dequeue();
                _loadingDetail = detail;
                _loadingProgress = progress;
                step();
                if (_loadingSteps.Count == 0)
                    FinishLoading();
                return;
            }

            if (_loadingWork != null)
            {
                _loadingDetail = "Stavím scénu…";
                _loadingProgress = 0.55f;
                var work = _loadingWork;
                _loadingWork = null;
                work();
                _loadingProgress = 1f;
                _loadingDetail = "Hotovo";
                FinishLoading();
            }
            else if (_loadingSteps.Count == 0 && _loadingWork == null)
            {
                FinishLoading();
            }
        }
        catch (Exception ex)
        {
            _status = "Chyba načítání: " + ex.Message;
            _loadingDetail = ex.Message;
            if (_route == null && _fromMenu)
                Camera = _menuCamera;
            FinishLoading();
        }
    }

    private void FinishLoading()
    {
        _loading = false;
        _loadingDrawn = false;
        _loadingWork = null;
        _loadingSteps.Clear();
        _loadingProgress = 1f;
    }

    private void DrawLoadingScreen()
    {
        _loadingDrawn = true;
        float w = ScreenWidth, h = ScreenHeight;

        ImGui.SetNextWindowPos(new NVec2(0, 0));
        ImGui.SetNextWindowSize(new NVec2(w, h));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new NVec4(0.04f, 0.06f, 0.10f, 0.94f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.Begin("##loading",
            ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoInputs);

        // titulek
        ImGui.SetCursorPos(new NVec2(0, h * 0.38f));
        var titleSize = ImGui.CalcTextSize(_loadingTitle);
        // BigFont pokud je
        if (ImGuiRenderer.BigFont != null) ImGui.PushFont(ImGuiRenderer.BigFont);
        ImGui.SetCursorPosX(MathF.Max(0, (w - titleSize.X * (ImGuiRenderer.BigFont != null ? 1.0f : 1f)) / 2));
        // přepočet šířky s fontem
        if (ImGuiRenderer.BigFont != null)
        {
            titleSize = ImGui.CalcTextSize(_loadingTitle);
            ImGui.SetCursorPosX(MathF.Max(0, (w - titleSize.X) / 2));
        }
        ImGui.TextColored(new NVec4(1, 1, 1, 1), _loadingTitle);
        if (ImGuiRenderer.BigFont != null) ImGui.PopFont();

        // detail
        var detailSize = ImGui.CalcTextSize(_loadingDetail);
        ImGui.SetCursorPos(new NVec2(MathF.Max(24, (w - detailSize.X) / 2), h * 0.38f + 52));
        ImGui.TextColored(new NVec4(0.65f, 0.75f, 0.85f, 1), _loadingDetail);

        // progress bar
        float barW = MathF.Min(420, w * 0.5f);
        float barX = (w - barW) / 2;
        float barY = h * 0.38f + 92;
        var dl = ImGui.GetWindowDrawList();
        var p0 = new NVec2(barX, barY);
        var p1 = new NVec2(barX + barW, barY + 14);
        dl.AddRectFilled(p0, p1, ImGui.ColorConvertFloat4ToU32(new NVec4(0.12f, 0.16f, 0.22f, 1)), 6);
        float fill = Math.Clamp(_loadingProgress, 0.02f, 1f);
        // jemná animace „pulse“ na konci fillu
        float pulse = 0.5f + 0.5f * MathF.Sin(_loadingAnim * 6f);
        dl.AddRectFilled(p0, new NVec2(barX + barW * fill, barY + 14),
            ImGui.ColorConvertFloat4ToU32(new NVec4(0.0f, 0.55f + 0.1f * pulse, 0.72f, 1)), 6);

        // procenta
        string pct = $"{(int)(fill * 100)} %";
        var pctSize = ImGui.CalcTextSize(pct);
        ImGui.SetCursorPos(new NVec2((w - pctSize.X) / 2, barY + 22));
        ImGui.TextColored(new NVec4(0.7f, 0.8f, 0.9f, 1), pct);

        // tečky animace
        string dots = new string('.', 1 + ((int)(_loadingAnim * 2.5f) % 3));
        ImGui.SetCursorPos(new NVec2((w - 40) / 2, barY + 48));
        ImGui.TextColored(new NVec4(0.45f, 0.55f, 0.65f, 1), dots);

        ImGui.End();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
    }

    // ---------- konkrétní operace přes loading ----------

    private void OpenWithLoading(string path)
    {
        BeginLoadingSteps($"Načítám mapu", new (string, float, Action)[]
        {
            ("Čtu soubor…", 0.15f, () =>
            {
                var previous = MapPath;
                MapPath = path;
                try
                {
                    Map = JsonStore.LoadOrDefault<TrackMap>(MapPath);
                    TrackOps.SplitMultiTracks(Map);
                    _unnamed = false;
                }
                catch (Exception)
                {
                    MapPath = previous;
                    throw;
                }
            }),
            ("Stavím koleje a krajinu…", 0.55f, () =>
            {
                _mapMesh = null;
                RebuildScene();
            }),
            ("Hotovo", 1.0f, () =>
            {
                ResetState();
                _saved = Snapshot();
                _dirty = false;
                Window.Title = $"Odjezd! Editor - {Map.Name}";
                _status = $"Otevřeno: {Path.GetFileName(path)}";
            }),
        });
    }

    private void PickMapWithLoading(string path)
    {
        BeginLoadingSteps("Načítám mapu", new (string, float, Action)[]
        {
            ("Čtu soubor…", 0.2f, () =>
            {
                MapPath = path;
                Map = JsonStore.LoadOrDefault<TrackMap>(MapPath);
                TrackOps.SplitMultiTracks(Map);
                _unnamed = false;
            }),
            ("Stavím scénu…", 0.7f, () =>
            {
                _mapMesh = null;
                RebuildScene();
                ResetState();
                _saved = Snapshot();
                _dirty = false;
            }),
            ("Připravuji scénáře…", 1.0f, () =>
            {
                _pickedScenario = _pickedTrain = -1;
                _previewRoute = null;
                _scenarioError = "";
                _screen = MenuScreen.Scenarios;
                Window.Title = "Odjezd!";
                _status = $"Mapa: {Map.Name}";
            }),
        });
    }

    private void StartDriveWithLoading()
    {
        BeginLoadingSteps("Připravuji jízdu", new (string, float, Action)[]
        {
            ("Souprava a model…", 0.25f, () =>
            {
                // StartDrive body – bez dvojitého volání
                var scenario = Map.Scenarios[_scenario];
                try
                {
                    _train = Model(VehicleKind.Arriva848);
                    _consist = MakeConsist();
                }
                catch (Exception ex)
                {
                    _status = _scenarioError = "Model vlaku: " + ex.Message;
                    throw;
                }
            }),
            ("Trasa scénáře…", 0.5f, () =>
            {
                var scenario = Map.Scenarios[_scenario];
                var route = Route.Build(Map, scenario, out var error, _consist!.Length);
                if (route == null)
                {
                    _status = _scenarioError = error;
                    throw new InvalidOperationException(error);
                }
                _route = route;
            }),
            ("Svět a scéna…", 0.85f, () =>
            {
                _scenarioError = "";
                _screen = MenuScreen.None;
                _tool = Tool.Select;
                _selected = _segment = -1;
                _mapMesh = null;
                RebuildScene();

                _front = _route!.Stops[0];
                _speed = _over = 0;
                _lever = -0.5f;
                _force = 0;
                _doorsWanted = _lights = _leverLock = false;
                _next = 0;
                _score = 1000;
                _served = true;
                _finished = false;
                _doorOpen = 0;
                _clock = Seconds(Map.Scenarios[_scenario].Stops[0].Departure) - 30;
                _message = "Připrav se na odjezd";
                _signalAspect = SignalAspect.Green;
                _signalDistance = -1;
                _spad = false;
                _editorCamera = Camera;
                Camera = new TrainCamera();
                _view = 0;
                _doorSide = 0;
                _orbitYaw = 1.2f;
                _orbitPitch = 0.25f;
                _orbitDistance = MathF.Max(35, _consist!.Length * 0.7f);
                _driveMouse = Microsoft.Xna.Framework.Input.Mouse.GetState();
                SpawnPassengers();
                StartWorld();
                Renderer.Culling = true;
                StartSounds();
                UpdateDrive(0);
            }),
            ("Hotovo", 1.0f, () => { }),
        });
    }
}
