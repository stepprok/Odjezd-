using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Data;
using RailwayShared.Geometry;
using RailwayShared.Rendering;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace OdjezdEditor;

// Herní menu: hlavní nabídka, výběr mapy, scénáře a vlaku, nastavení.
public partial class EditorGame
{
    private enum MenuScreen { None, Main, Maps, Scenarios, Settings }

    private class GameOptions
    {
        public float Volume { get; set; } = 0.8f;
        public bool Fullscreen { get; set; }
        public bool Shadows { get; set; } = true;
        public bool Occlusion { get; set; } = true;
        public bool Reflections { get; set; } = true;
        public bool Particles { get; set; } = true;
    }

    // další vlaky a nátěry se přidávají sem
    private record TrainChoice(string Name, string Livery, (string, string)[] Specs);
    private static readonly TrainChoice[] TrainChoices =
    {
        new("848", "Arriva", new[]
        {
            ("Typ", "Stadler GTW 2/6"), ("Pohon", "dieselelektrický"), ("Výkon", "550 kW"),
            ("Max. rychlost", "120 km/h"), ("Délka", "38,47 m"), ("Hmotnost", "58,7 t"),
            ("Míst k sezení", "110")
        }),
        new("754 Brejlovec", "ČD", new[]
        {
            ("Typ", "ČKD řada 754"), ("Pohon", "dieselelektrický"), ("Výkon", "1 460 kW"),
            ("Max. rychlost", "100 km/h"), ("Délka", "cca 16,5 m"), ("Hmotnost", "cca 74 t"),
            ("Vagóny", "Ampz, B, Bmz")
        })
    };

    private MenuScreen _screen;
    private bool _fromMenu;
    private GameOptions _options = new();
    private OrbitCamera _freeCamera = null!;
    private readonly TrainCamera _menuCamera = new();
    private float _menuTime;
    private List<(string Path, string Name, int Scenarios)> _maps = new();
    private int _pickedScenario = -1, _pickedTrain = -1;
    private Route? _previewRoute;
    private RenderTarget2D? _previewTarget;
    private BasicEffect? _previewEffect;
    private (Texture2D Texture, VertexPositionNormalTexture[] Vertices)[]? _previewModel;
    private float _previewLength;

    private static string OptionsPath => ProjectPaths.Resolve("config/game.json");

    private void StartMenu()
    {
        _freeCamera = Camera;
        try { _options = JsonStore.LoadOrDefault<GameOptions>(OptionsPath); }
        catch (Exception ex) { _status = ex.Message; }
        ApplyOptions();
        _fromMenu = true;
        _screen = MenuScreen.Main;
        Renderer.Culling = true;
        Camera = _menuCamera;
        Window.Title = "Odjezd!";
        RebuildScene();
        UpdateMenu(0);
    }

    private void ApplyOptions()
    {
        SoundEffect.MasterVolume = Math.Clamp(_options.Volume, 0, 1);
        Visuals.Shadows = _options.Shadows;
        Visuals.AmbientOcclusion = _options.Occlusion;
        Visuals.Reflections = _options.Reflections;
        Visuals.Particles = _options.Particles;
        if (Graphics.IsFullScreen == _options.Fullscreen) return;
        Graphics.HardwareModeSwitch = false;
        Graphics.IsFullScreen = _options.Fullscreen;
        Graphics.ApplyChanges();
    }

    // kamera na pozadí menu pomalu krouží nad tratí
    private void UpdateMenu(float dt)
    {
        _menuTime += dt;
        var center = Map.Segments.Count > 0 ? TrackPath.ToVector(Map.Segments[0].End) : Vector3.Zero;
        float a = _menuTime * 0.06f;
        _menuCamera.Look = center;
        _menuCamera.Eye = center + new Vector3(MathF.Cos(a) * 60, 22, MathF.Sin(a) * 60);
        if (dt > 0 && WasPressed(Keys.Escape))
            _screen = _screen == MenuScreen.Scenarios ? MenuScreen.Maps : MenuScreen.Main;
    }

    private void ShowMaps()
    {
        _maps = new();
        foreach (var path in Directory.GetFiles(ProjectPaths.Resolve("data"), "*.json"))
        {
            try
            {
                var map = JsonStore.LoadOrDefault<TrackMap>(path);
                _maps.Add((path, map.Name, map.Scenarios.Count));
            }
            catch (Exception) { }   // vadný soubor se nenabízí
        }
        _screen = MenuScreen.Maps;
    }

    private void PickMap(string path)
    {
        Open(path);
        if (MapPath != path) return;
        _pickedScenario = _pickedTrain = -1;
        _previewRoute = null;
        _scenarioError = "";
        _screen = MenuScreen.Scenarios;
        Window.Title = "Odjezd!";
    }

    private void Drive()
    {
        _scenario = _pickedScenario;
        Camera = _freeCamera;
        StartDrive();
        if (_route == null) Camera = _menuCamera;
    }

    private static uint Rgba(float r, float g, float b, float a = 1) =>
        ImGui.ColorConvertFloat4ToU32(new NVec4(r, g, b, a));

    private static bool MenuButton(string text, float width = 320, float height = 56)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 10f);
        ImGui.PushStyleColor(ImGuiCol.Button, new NVec4(0.08f, 0.11f, 0.17f, 0.92f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new NVec4(0.0f, 0.55f, 0.72f, 1));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new NVec4(0.0f, 0.42f, 0.56f, 1));
        ImGui.PushFont(ImGuiRenderer.TitleFont);
        bool pressed = ImGui.Button(text, new NVec2(width, height));
        ImGui.PopFont();
        ImGui.PopStyleColor(3);
        ImGui.PopStyleVar();
        return pressed;
    }

    private void DrawGameMenu()
    {
        float w = ScreenWidth, h = ScreenHeight;
        ImGui.SetNextWindowPos(new NVec2(0, 0));
        ImGui.SetNextWindowSize(new NVec2(w, h));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new NVec4(0.02f, 0.04f, 0.08f, _screen == MenuScreen.Main ? 0.25f : 0.82f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.Begin("##menu", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);

        ImGui.SetCursorPos(new NVec2(48, 32));
        ImGui.PushFont(ImGuiRenderer.BigFont);
        ImGui.TextColored(new NVec4(1, 1, 1, 1), "ODJEZD!");
        ImGui.PopFont();
        ImGui.GetWindowDrawList().AddRectFilled(new NVec2(50, 102), new NVec2(250, 107), Rgba(0, 0.67f, 0.8f), 3);

        switch (_screen)
        {
            case MenuScreen.Main: DrawMain(h); break;
            case MenuScreen.Maps: DrawMapList(); break;
            case MenuScreen.Scenarios: DrawScenarioPicker(w, h); break;
            case MenuScreen.Settings: DrawOptions(); break;
        }

        ImGui.End();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
    }

    private void DrawMain(float h)
    {
        float y = MathF.Max(150, h / 2 - 110);
        ImGui.SetCursorPos(new NVec2(48, y));
        if (MenuButton("Hrát")) ShowMaps();
        ImGui.SetCursorPos(new NVec2(48, y + 72));
        if (MenuButton("Nastavení")) _screen = MenuScreen.Settings;
        ImGui.SetCursorPos(new NVec2(48, y + 144));
        if (MenuButton("Konec")) Exit();

        ImGui.SetCursorPos(new NVec2(48, h - 56));
        if (ImGui.SmallButton("Editor tratí"))
        {
            _screen = MenuScreen.None;
            _fromMenu = false;
            Renderer.Culling = false;
            _tool = Tool.Select;
            Camera = _freeCamera;
            Changed();
        }
    }

    private void DrawMapList()
    {
        ImGui.SetCursorPos(new NVec2(48, 140));
        ImGui.Text("Vyber mapu");
        ImGui.SetCursorPosX(48);
        ImGui.BeginChild("maps", new NVec2(460, ScreenHeight - 260));
        foreach (var (path, name, count) in _maps)
            if (MenuButton($"{name}  ({count} scénářů)##{path}", 440)) PickMap(path);
        if (_maps.Count == 0) ImGui.Text("Ve složce data není žádná mapa.");
        ImGui.EndChild();
        ImGui.SetCursorPos(new NVec2(48, ScreenHeight - 96));
        if (MenuButton("Zpět", 160, 48)) _screen = MenuScreen.Main;
    }

    private void DrawScenarioPicker(float w, float h)
    {
        ImGui.SetCursorPos(new NVec2(48, 140));
        ImGui.BeginChild("scenarios", new NVec2(340, h - 260));
        ImGui.Text(Map.Name);
        for (int i = 0; i < Map.Scenarios.Count; i++)
        {
            var scenario = Map.Scenarios[i];
            string mark = i == _pickedScenario ? "> " : "";
            if (!MenuButton($"{mark}{scenario.Name}##{i}", 320, 48)) continue;
            _pickedScenario = i;
            _pickedTrain = -1;
            _previewRoute = Route.Build(Map, scenario, out var error);
            _scenarioError = _previewRoute == null ? error : "";
        }
        if (Map.Scenarios.Count == 0) ImGui.TextWrapped("Mapa nemá scénář. Vytvoř ho v editoru tratí.");
        ImGui.EndChild();
        ImGui.SetCursorPos(new NVec2(48, h - 96));
        if (MenuButton("Zpět", 160, 48)) ShowMaps();

        if (_pickedScenario < 0 || _pickedScenario >= Map.Scenarios.Count) return;

        float x = 420, width = w - x - 32, mapHeight = MathF.Max(220, h * 0.45f);
        DrawRouteMap(new NVec2(x, 24), new NVec2(width, mapHeight));

        ImGui.SetCursorPos(new NVec2(x, mapHeight + 40));
        ImGui.BeginChild("train", new NVec2(width, h - mapHeight - 56));
        if (_scenarioError != "") ImGui.TextWrapped(_scenarioError);
        ImGui.Text("Vlak");
        for (int i = 0; i < TrainChoices.Length; i++)
        {
            var train = TrainChoices[i];
            string mark = i == _pickedTrain ? "> " : "";
            if (MenuButton($"{mark}{train.Name}  >  nátěr {train.Livery}##train{i}", 300, 44))
            {
                _pickedTrain = i;
                _previewModel = null;
            }
        }
        if (_pickedTrain >= 0)
        {
            var origin = ImGui.GetCursorPos();
            float imageWidth = Math.Clamp(width - 340, 200, 520);   // ať se vedle vejdou parametry
            if (_previewTarget != null)
                ImGui.Image(_ui.Bind((IntPtr)2, _previewTarget), new NVec2(imageWidth, imageWidth / 2));
            ImGui.SetCursorPos(new NVec2(origin.X + imageWidth + 20, origin.Y));
            ImGui.BeginGroup();
            foreach (var (label, value) in TrainChoices[_pickedTrain].Specs)
            {
                ImGui.TextColored(UiTheme.Muted, label);
                ImGui.SameLine(130);   // odsazení se počítá od začátku skupiny
                ImGui.Text(value);
            }
            ImGui.Dummy(new NVec2(0, 8));
            DrawConsistEditor();
            ImGui.Dummy(new NVec2(0, 8));
            if (_previewRoute != null && MenuButton("JET", 250, 52)) Drive();
            ImGui.EndGroup();
        }
        ImGui.EndChild();
    }

    // trať šedě, trasa scénáře tyrkysově, zastávky bíle, na černém podkladu
    private void DrawRouteMap(NVec2 pos, NVec2 size)
    {
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(pos, pos + size, Rgba(0, 0, 0), 12);

        var lines = new List<Vector3[]>();
        foreach (var segment in Map.Segments)
            if (TrackPath.FromSegment(segment) is TrackPath path)
                lines.Add(Enumerable.Range(0, 25).Select(i => path.At(path.Length * i / 24f).Position).ToArray());
        if (lines.Count == 0) return;

        var all = lines.SelectMany(l => l).ToList();
        float minX = all.Min(p => p.X), maxX = all.Max(p => p.X), minZ = all.Min(p => p.Z), maxZ = all.Max(p => p.Z);
        // dlouhá trať: svisle se měřítko zvětší, ať je vidět odbočka
        float scaleX = (size.X - 120) / MathF.Max(1, maxX - minX), scaleZ = MathF.Min(scaleX * 8, (size.Y - 80) / MathF.Max(1, maxZ - minZ));
        var middle = pos + size / 2;
        NVec2 To(Vector3 p) => middle + new NVec2((p.X - (minX + maxX) / 2) * scaleX, (p.Z - (minZ + maxZ) / 2) * scaleZ);

        foreach (var line in lines)
            for (int i = 1; i < line.Length; i++)
                draw.AddLine(To(line[i - 1]), To(line[i]), Rgba(0.35f, 0.37f, 0.4f), 2);

        if (_previewRoute == null) return;
        for (float s = 0; s < _previewRoute.Length; s += 20)
            draw.AddLine(To(_previewRoute.At(s)), To(_previewRoute.At(MathF.Min(s + 20, _previewRoute.Length))),
                         Rgba(0, 0.8f, 0.95f), 4);

        var stops = Map.Scenarios[_pickedScenario].Stops;
        for (int i = 0; i < _previewRoute.Stops.Count && i < stops.Count; i++)
        {
            var point = To(_previewRoute.At(_previewRoute.Stops[i] - TrainModel.UnitLength / 2));
            draw.AddCircleFilled(point, 6, Rgba(1, 1, 1));
            draw.AddText(point + new NVec2(-20, i % 2 == 0 ? 10 : -28), Rgba(1, 1, 1),
                         $"{stops[i].Station} {stops[i].Departure}");
        }
        draw.AddText(pos + new NVec2(14, 10), Rgba(0.6f, 0.65f, 0.7f), $"Délka trasy {_previewRoute.Length / 1000:0.0} km");
    }

    private void DrawOptions()
    {
        ImGui.SetCursorPos(new NVec2(48, 140));
        ImGui.BeginGroup();
        float volume = _options.Volume * 100;
        bool full = _options.Fullscreen, shadows = _options.Shadows, occlusion = _options.Occlusion,
             reflections = _options.Reflections, particles = _options.Particles;
        ImGui.SetNextItemWidth(300);
        bool changed = ImGui.SliderFloat("Hlasitost", ref volume, 0, 100, "%.0f %%");
        changed |= ImGui.Checkbox("Celá obrazovka", ref full);
        changed |= ImGui.Checkbox("Stíny", ref shadows);
        changed |= ImGui.Checkbox("Ambient occlusion", ref occlusion);
        changed |= ImGui.Checkbox("Odrazy", ref reflections);
        changed |= ImGui.Checkbox("Částice", ref particles);
        ImGui.EndGroup();
        if (changed)
        {
            _options = new GameOptions
            {
                Volume = volume / 100, Fullscreen = full, Shadows = shadows,
                Occlusion = occlusion, Reflections = reflections, Particles = particles
            };
            ApplyOptions();
        }
        ImGui.SetCursorPos(new NVec2(48, ScreenHeight - 96));
        if (!MenuButton("Zpět", 160, 48)) return;
        try { JsonStore.Save(OptionsPath, _options); }
        catch (Exception ex) { _status = ex.Message; }
        _screen = MenuScreen.Main;
    }

    private void DrawTrainPreview(GameTime time)
    {
        if (_screen != MenuScreen.Scenarios || _pickedTrain < 0) return;
        if (_previewModel == null)
        {
            try
            {
                var consist = MakeConsist();
                _previewModel = consist.Preview();
                _previewLength = consist.Length;
            }
            catch (Exception ex) { _scenarioError = "Model vlaku: " + ex.Message; _pickedTrain = -1; return; }
        }
        _previewTarget ??= new RenderTarget2D(GraphicsDevice, 520, 260, false, SurfaceFormat.Color,
                                              DepthFormat.Depth24, 4, RenderTargetUsage.DiscardContents);
        _previewEffect ??= new BasicEffect(GraphicsDevice) { TextureEnabled = true };
        _previewEffect.EnableDefaultLighting();
        _previewEffect.AmbientLightColor = new Vector3(0.45f);
        _previewEffect.World = Matrix.CreateRotationY((float)time.TotalGameTime.TotalSeconds * 0.6f);
        _previewEffect.View = Matrix.CreateLookAt(new Vector3(0, 12, 40) * MathF.Max(0.7f, _previewLength / 40), new Vector3(0, 1.5f, 0), Vector3.Up);
        _previewEffect.Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(32), 2, 1, 800);

        GraphicsDevice.SetRenderTarget(_previewTarget);
        GraphicsDevice.Clear(new Color(8, 10, 14));
        GraphicsDevice.BlendState = BlendState.Opaque;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;
        GraphicsDevice.RasterizerState = RasterizerState.CullNone;
        GraphicsDevice.SamplerStates[0] = SamplerState.LinearWrap;
        foreach (var (texture, vertices) in _previewModel)
        {
            _previewEffect.Texture = texture;
            foreach (var pass in _previewEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length / 3);
            }
        }
        GraphicsDevice.SetRenderTarget(null);
    }
}
