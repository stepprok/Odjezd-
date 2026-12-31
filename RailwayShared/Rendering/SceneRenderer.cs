using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace RailwayShared.Rendering;

// Pořadí: stíny -> odraz -> scéna (HDR) -> AO a volumetrie -> color grade.
public class SceneRenderer
{
    private const int ShadowSize = 2048;
    private const float ShadowArea = 130f;
    private const float WaterHeight = -0.1f;

    private readonly GraphicsDevice _device;
    private readonly Effect _scene, _post;
    private readonly Dictionary<Surface, Material> _materials = new();
    private readonly List<(Surface Surface, VertexBuffer Buffer, float X)> _meshes = new();
    private readonly Texture2D _noise;
    private readonly ParticleSystem _particles = new();
    private readonly RenderTarget2D _shadow;
    private RenderTarget2D? _color, _reflection, _effects;
    private float _time;

    private static readonly BlendState ParticleBlend = new()
    {
        ColorSourceBlend = Blend.SourceAlpha,
        ColorDestinationBlend = Blend.InverseSourceAlpha,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One,
        ColorWriteChannels = ColorWriteChannels.Red | ColorWriteChannels.Green | ColorWriteChannels.Blue
    };

    private static readonly VertexPositionTexture[] Quad =
    {
        new(new Vector3(-1, 1, 0), new Vector2(0, 0)),
        new(new Vector3(1, 1, 0), new Vector2(1, 0)),
        new(new Vector3(-1, -1, 0), new Vector2(0, 1)),
        new(new Vector3(1, -1, 0), new Vector2(1, 1))
    };

    // jedoucí vlak: kreslí se každý snímek, mimo statickou scénu
    public (Texture2D Texture, SceneVertex[] Vertices)[]? Vehicle;
    // postavy (barva je ve vrcholech) a svítící části vlaku
    public SceneVertex[]? Actors;
    public (Texture2D Texture, SceneVertex[] Vertices)[]? Glowing;
    public Vector3 HeadPosition, HeadDirection = Vector3.Forward;
    public bool HeadlightOn;
    public bool Culling;
    private float _focusX;
    private Texture2D? _white;

    public SceneRenderer(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _scene = content.Load<Effect>("Shaders/Scene");
        _post = content.Load<Effect>("Shaders/Post");
        _noise = ProceduralTextures.CreateNoise(device);
        foreach (var surface in Enum.GetValues<Surface>())
            _materials[surface] = ProceduralTextures.Create(device, surface);
        _shadow = new RenderTarget2D(device, ShadowSize, ShadowSize, false, SurfaceFormat.Single, DepthFormat.Depth24);
    }

    public void SetScene(MeshBuilder mesh)
    {
        foreach (var (_, buffer, _) in _meshes) buffer.Dispose();
        _meshes.Clear();
        foreach (var (surface, vertices) in mesh.Parts)
        {
            if (vertices.Count == 0) continue;
            // po kusech 300 m, podle středu trojúhelníku
            foreach (var chunk in Enumerable.Range(0, vertices.Count / 3)
                         .GroupBy(t => (int)MathF.Floor(vertices[t * 3].Position.X / 300)))
            {
                var part = chunk.SelectMany(t => new[] { vertices[t * 3], vertices[t * 3 + 1], vertices[t * 3 + 2] }).ToArray();
                var buffer = new VertexBuffer(_device, SceneVertex.Declaration, part.Length, BufferUsage.WriteOnly);
                buffer.SetData(part);
                _meshes.Add((surface, buffer, chunk.Key * 300 + 150));
            }
        }
    }

    public void Draw(GameTime time, OrbitCamera camera, Rectangle area, GraphicsSettings settings)
    {
        float dt = (float)time.ElapsedGameTime.TotalSeconds;
        _time = (float)(time.TotalGameTime.TotalSeconds % 3600);
        Resize(area.Width, area.Height);

        var view = camera.View;
        var projection = camera.Projection((float)area.Width / area.Height);
        var viewProj = view * projection;

        float azimuth = MathHelper.ToRadians(settings.SunAzimuth);
        float elevation = MathHelper.ToRadians(settings.SunElevation);
        var sun = new Vector3(MathF.Cos(elevation) * MathF.Sin(azimuth), MathF.Sin(elevation),
                              MathF.Cos(elevation) * MathF.Cos(azimuth));
        // čím níž je slunce, tím teplejší světlo
        var sunColor = Vector3.Lerp(new Vector3(3.2f, 1.6f, 0.7f), new Vector3(3.0f, 2.85f, 2.6f),
                                    MathHelper.Clamp((settings.SunElevation - 5) / 45f, 0, 1));
        var lightViewProj = LightMatrix(camera.Target, sun);

        foreach (var effect in new[] { _scene, _post })
        {
            Set(effect, "SunDir", sun);
            Set(effect, "SunColor", sunColor);
            Set(effect, "Time", _time);
            Set(effect, "LightViewProj", lightViewProj);
            Set(effect, "ShadowTexel", 1f / ShadowSize);
            Set(effect, "ShadowsOn", settings.Shadows ? 1f : 0f);
            Set(effect, "NoiseMap", _noise);
            Set(effect, "HeadPos", HeadPosition);
            Set(effect, "HeadDir", HeadDirection);
            Set(effect, "HeadOn", HeadlightOn ? 1f : 0f);
        }

        _focusX = camera.Target.X;
        DrawShadows();

        var mirror = Matrix.CreateReflection(new Plane(Vector3.Up, -WaterHeight));
        if (settings.Reflections && settings.Puddles > 0)
        {
            var eye = camera.Position;
            eye.Y = 2 * WaterHeight - eye.Y;
            DrawWorld(_reflection!, mirror * view * projection, eye, settings, true);
        }

        DrawWorld(_color!, viewProj, camera.Position, settings, false);

        if (settings.Particles)
        {
            _particles.Update(dt, camera.Target);
            _scene.CurrentTechnique = _scene.Techniques["Particle"];
            Set(_scene, "ViewProj", viewProj);
            _device.BlendState = ParticleBlend;
            _device.DepthStencilState = DepthStencilState.DepthRead;
            _particles.Draw(_device, _scene, view);
        }

        // postprocess
        Set(_post, "InvView", Matrix.Invert(view));
        Set(_post, "CameraPos", camera.Position);
        Set(_post, "ProjScale", new Vector2(projection.M11, projection.M22));
        Set(_post, "Texel", new Vector2(1f / area.Width, 1f / area.Height));
        Set(_post, "AoStrength", settings.AmbientOcclusion ? 0.85f : 0f);
        Set(_post, "VolumetricStrength", settings.Volumetric ? settings.VolumetricStrength : 0f);
        Set(_post, "Exposure", settings.Exposure);
        Set(_post, "Saturation", settings.Saturation);
        Set(_post, "Contrast", settings.Contrast);
        Set(_post, "GradeOn", settings.ColorGrade ? 1f : 0f);
        Set(_post, "ShadowMap", _shadow);
        Set(_post, "SceneMap", _color!);

        _device.SetRenderTarget(_effects);
        FullScreen(_post, "Effects");

        _device.SetRenderTarget(null);
        _device.Clear(new Color(16, 18, 24));
        _device.Viewport = new Viewport(area);
        Set(_post, "EffectsMap", _effects!);
        FullScreen(_post, "Composite");
    }

    private void DrawShadows()
    {
        // mapu nesmí zároveň číst žádný sampler
        for (int i = 0; i < 8; i++) _device.Textures[i] = null;
        _device.SetRenderTarget(_shadow);
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Vector4.One, 1f, 0);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullNone;
        _scene.CurrentTechnique = _scene.Techniques["Shadows"];

        foreach (var (surface, buffer, x) in _meshes)
        {
            if (surface is Surface.Ground or Surface.Glow || Culling && MathF.Abs(x - _focusX) > 450) continue;
            DrawBuffer(buffer);
        }
        DrawVehicle(true);
    }

    private void DrawWorld(RenderTarget2D target, Matrix viewProj, Vector3 eye, GraphicsSettings settings, bool mirrored)
    {
        for (int i = 0; i < 8; i++) _device.Textures[i] = null;
        _device.SetRenderTarget(target);
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, new Vector4(0, 0, 0, 5000), 1f, 0);
        _device.BlendState = BlendState.Opaque;
        _device.RasterizerState = RasterizerState.CullNone;

        Set(_scene, "ViewProj", viewProj);
        Set(_scene, "InvViewProj", Matrix.Invert(viewProj));
        Set(_scene, "CameraPos", eye);

        _device.DepthStencilState = DepthStencilState.None;
        FullScreen(_scene, "Skybox");
        _device.DepthStencilState = DepthStencilState.Default;

        _scene.CurrentTechnique = _scene.Techniques["Lit"];
        Set(_scene, "ShadowMap", _shadow);
        Set(_scene, "ClipOn", mirrored ? 1f : 0f);
        Set(_scene, "ClipHeight", WaterHeight + 0.005f);
        Set(_scene, "ReflectionOn", !mirrored && settings.Reflections ? 1f : 0f);
        // při kreslení odrazu se jeho textura nesmí číst
        Set(_scene, "ReflectionMap", mirrored ? _noise : _reflection!);

        foreach (var (surface, buffer, x) in _meshes)
        {
            if (mirrored && surface == Surface.Ground || Culling && MathF.Abs(x - _focusX) > 1100) continue;
            var material = _materials[surface];
            Set(_scene, "AlbedoMap", material.Albedo);
            Set(_scene, "NormalMap", material.Normal);
            Set(_scene, "OrmMap", material.Orm);
            var (bump, detail) = surface switch
            {
                Surface.Ground => (1.5f, 0.9f), Surface.Gravel => (1.6f, 0.4f), Surface.Plaster => (1.3f, 0.3f),
                Surface.Roof => (1.5f, 0.2f), Surface.Wood => (1.4f, 0.25f), Surface.Bark => (1.7f, 0.4f),
                Surface.Leaves => (1.4f, 0.6f), Surface.Metal => (1f, 0.1f), _ => (0f, 0f)
            };
            Set(_scene, "BumpStrength", bump);
            Set(_scene, "DetailStrength", detail);
            Set(_scene, "Translucency", surface == Surface.Leaves ? 1f : 0f);
            Set(_scene, "Emissive", surface == Surface.Glow ? 1f : 0f);
            Set(_scene, "Puddles", surface == Surface.Ground ? settings.Puddles : 0f);
            DrawBuffer(buffer);
        }
        DrawVehicle(false);
    }

    private Texture2D? _flatNormal, _flatOrm;

    private Texture2D Solid(Color color)
    {
        var texture = new Texture2D(_device, 1, 1);
        texture.SetData(new[] { color });
        return texture;
    }

    private void DrawVehicle(bool shadows)
    {
        var parts = new List<(Texture2D Texture, SceneVertex[] Vertices, float Glow)>();
        if (Vehicle != null) parts.AddRange(Vehicle.Select(p => (p.Texture, p.Vertices, 0f)));
        if (Actors is { Length: > 0 }) parts.Add((_white ??= Solid(Color.White), Actors, 0f));
        if (Glowing != null && !shadows) parts.AddRange(Glowing.Select(p => (p.Texture, p.Vertices, 1f)));

        foreach (var (texture, vertices, glow) in parts)
        {
            if (vertices.Length == 0) continue;
            if (!shadows)
            {
                Set(_scene, "AlbedoMap", texture);
                Set(_scene, "NormalMap", _flatNormal ??= Solid(new Color(128, 128, 255)));
                Set(_scene, "OrmMap", _flatOrm ??= Solid(new Color(255, 90, 0)));
                Set(_scene, "BumpStrength", 0f);
                Set(_scene, "DetailStrength", 0f);
                Set(_scene, "Translucency", 0f);
                Set(_scene, "Emissive", glow);
                Set(_scene, "Puddles", 0f);
            }
            foreach (var pass in _scene.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleList, vertices, 0, vertices.Length / 3);
            }
        }
    }

    private void DrawBuffer(VertexBuffer buffer)
    {
        _device.SetVertexBuffer(buffer);
        foreach (var pass in _scene.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawPrimitives(PrimitiveType.TriangleList, 0, buffer.VertexCount / 3);
        }
        _device.SetVertexBuffer(null);
    }

    private void FullScreen(Effect effect, string technique)
    {
        effect.CurrentTechnique = effect.Techniques[technique];
        _device.BlendState = BlendState.Opaque;
        if (effect == _post) _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.TriangleStrip, Quad, 0, 2);
        }
    }

    private static Matrix LightMatrix(Vector3 focus, Vector3 sun)
    {
        // posun po celých texelech, aby se okraje stínů nechvěly
        var rotation = Matrix.CreateLookAt(sun, Vector3.Zero, Vector3.Up);
        var local = Vector3.Transform(focus, rotation);
        float texel = ShadowArea / ShadowSize;
        local.X = MathF.Floor(local.X / texel) * texel;
        local.Y = MathF.Floor(local.Y / texel) * texel;
        var center = Vector3.Transform(local, Matrix.Invert(rotation));
        return Matrix.CreateLookAt(center + sun * 150, center, Vector3.Up) *
               Matrix.CreateOrthographic(ShadowArea, ShadowArea, 1, 320);
    }

    private void Resize(int width, int height)
    {
        if (_color != null && _color.Width == width && _color.Height == height) return;
        _color?.Dispose();
        _reflection?.Dispose();
        _effects?.Dispose();
        _color = new RenderTarget2D(_device, width, height, false, SurfaceFormat.HdrBlendable,
                                    DepthFormat.Depth24, 4, RenderTargetUsage.DiscardContents);
        _reflection = new RenderTarget2D(_device, Math.Max(1, width / 2), Math.Max(1, height / 2), false,
                                         SurfaceFormat.HdrBlendable, DepthFormat.Depth24);
        _effects = new RenderTarget2D(_device, Math.Max(1, width / 2), Math.Max(1, height / 2), false,
                                      SurfaceFormat.HdrBlendable, DepthFormat.None);
    }

    private static void Set(Effect effect, string name, float value) => effect.Parameters[name]?.SetValue(value);
    private static void Set(Effect effect, string name, Vector2 value) => effect.Parameters[name]?.SetValue(value);
    private static void Set(Effect effect, string name, Vector3 value) => effect.Parameters[name]?.SetValue(value);
    private static void Set(Effect effect, string name, Matrix value) => effect.Parameters[name]?.SetValue(value);
    private static void Set(Effect effect, string name, Texture2D value) => effect.Parameters[name]?.SetValue(value);
}
