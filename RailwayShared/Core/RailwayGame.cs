using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Config;
using RailwayShared.Data;
using RailwayShared.Geometry;
using RailwayShared.Rendering;

namespace RailwayShared.Core;

public abstract class RailwayGame : Game
{
    private readonly string _title;
    private KeyboardState _previousKeys;
    private SceneRenderer _renderer = null!;
    protected SceneRenderer Renderer => _renderer;

    protected GraphicsDeviceManager Graphics { get; }
    protected GraphicsSettings Visuals { get; } = new();
    protected OrbitCamera Camera { get; set; } = new();
    protected AppSettings Settings { get; }
    protected TrackMap Map { get; set; } = new();
    protected string MapPath { get; set; }
    protected KeyboardState CurrentKeys { get; private set; }

    protected virtual Rectangle SceneArea => GraphicsDevice.PresentationParameters.Bounds;
    protected virtual bool CameraKeyboardEnabled => true;
    protected virtual bool CameraMouseEnabled => true;
    protected virtual bool DefaultShortcuts => true;

    protected RailwayGame(string title)
    {
        _title = title;
        Settings = JsonStore.LoadOrDefault<AppSettings>(ProjectPaths.Resolve("config/settings.json"));
        MapPath = ProjectPaths.Resolve(Settings.MapFile);
        Graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = Settings.WindowWidth,
            PreferredBackBufferHeight = Settings.WindowHeight,
            GraphicsProfile = GraphicsProfile.HiDef
        };
        Content.RootDirectory = "Content";
        IsMouseVisible = true;
        Window.AllowUserResizing = true;
    }

    protected override void LoadContent()
    {
        _renderer = new SceneRenderer(GraphicsDevice, Content);
        Window.Title = _title;
        LoadMap();
    }

    protected virtual bool LoadMap()
    {
        try
        {
            Map = JsonStore.LoadOrDefault<TrackMap>(MapPath);
            TrackOps.SplitMultiTracks(Map);
            RebuildScene();
            Window.Title = $"{_title} - {Map.Name}";
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            Window.Title = $"{_title} - chyba načtení mapy";
            return false;
        }
    }

    protected void RebuildScene() => _renderer.SetScene(BuildScene(), BuildOverlay());

    protected virtual MeshBuilder? BuildOverlay() => null;

    protected virtual MeshBuilder BuildScene() => TestScene.Create(Map);

    protected bool WasPressed(Keys key) => CurrentKeys.IsKeyDown(key) && _previousKeys.IsKeyUp(key);

    protected override void Update(GameTime gameTime)
    {
        _previousKeys = CurrentKeys;
        CurrentKeys = Keyboard.GetState();

        if (IsActive)
        {
            if (DefaultShortcuts && WasPressed(Keys.Escape)) Exit();
            if (DefaultShortcuts && WasPressed(Keys.F9)) LoadMap();
            Camera.Update(gameTime, CurrentKeys, Mouse.GetState(), CameraKeyboardEnabled, CameraMouseEnabled);
            HandleInput();
        }

        base.Update(gameTime);
    }

    protected virtual void HandleInput() { }

    protected override void Draw(GameTime gameTime)
    {
        var area = Rectangle.Intersect(SceneArea, GraphicsDevice.PresentationParameters.Bounds);
        if (area.Width > 0 && area.Height > 0)
            _renderer.Draw(gameTime, Camera, area, Visuals);
        else
            GraphicsDevice.Clear(Color.Black);

        base.Draw(gameTime);
    }
}