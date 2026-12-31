using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace RailwayShared.Rendering;

// Pořadí: stíny -> odraz -> scéna (HDR) -> AO a volumetrie -> color grade.
public class SceneRenderer
{
    private const int ShadowSize = 2048;
    private const float ShadowNear = 80f, ShadowFar = 480f;   // strany obou úrovní stínů v metrech
    private const float DetailDistance = 160f;
    private const float WaterHeight = -0.1f;

    private readonly GraphicsDevice _device;
    private readonly Effect _scene, _post;
    private readonly Dictionary<Surface, Material> _materials = new();
    private record Chunk(Surface Surface, VertexBuffer Buffer, BoundingBox Box, bool Detail);
    private readonly List<Chunk> _chunks = new();
    private readonly List<Chunk> _overlay = new();   // náhledy a značky editoru
    private MeshBuilder? _last;
    private readonly Texture2D _noise;
    private readonly ObjectLayer _objects;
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
    // měkký stín na koleji pod vozidly
    public VertexPositionColorTexture[]? Contact;
    private Texture2D? _white;

    public SceneRenderer(GraphicsDevice device, ContentManager content)
    {
        _device = device;
        _scene = content.Load<Effect>("Shaders/Scene");
        _post = content.Load<Effect>("Shaders/Post");
        _noise = ProceduralTextures.CreateNoise(device);
        _objects = new ObjectLayer(device);
        foreach (var surface in Enum.GetValues<Surface>())
            _materials[surface] = ProceduralTextures.Create(device, surface == Surface.Water ? Surface.Glow : surface);
        _shadow = new RenderTarget2D(device, ShadowSize * 2, ShadowSize, false, SurfaceFormat.Single, DepthFormat.Depth24);
    }

    public void SetScene(MeshBuilder mesh, MeshBuilder? overlay = null)
    {
        _objects.Update(mesh.Objects);
        // statická mapa se do grafické karty nahrává jen po skutečné změně
        if (!ReferenceEquals(mesh, _last))
        {
            _last = mesh;
            Upload(_chunks, mesh);
        }
        Upload(_overlay, overlay);
    }

    private void Upload(List<Chunk> target, MeshBuilder? mesh)
    {
        foreach (var chunk in target) chunk.Buffer.Dispose();
        target.Clear();
        if (mesh == null) return;
        AddChunks(target, mesh, false);
        if (mesh.HasDetail) AddChunks(target, mesh.Detail, true);
        // stejné materiály po sobě, ať se textury nepřepínají zbytečně
        target.Sort((a, b) => a.Surface.CompareTo(b.Surface));
    }

    // po čtvercích 200 x 200 m podle prvního vrcholu trojúhelníku
    private void AddChunks(List<Chunk> target, MeshBuilder mesh, bool detail)
    {
        foreach (var (surface, vertices) in mesh.Parts)
        {
            var cells = new Dictionary<(int, int), List<SceneVertex>>();
            for (int t = 0; t + 2 < vertices.Count; t += 3)
            {
                var key = ((int)MathF.Floor(vertices[t].Position.X / 200), (int)MathF.Floor(vertices[t].Position.Z / 200));
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = new();
                list.Add(vertices[t]); list.Add(vertices[t + 1]); list.Add(vertices[t + 2]);
            }
            foreach (var list in cells.Values)
            {
                var part = list.ToArray();
                var buffer = new VertexBuffer(_device, SceneVertex.Declaration, part.Length, BufferUsage.WriteOnly);
                buffer.SetData(part);
                var box = BoundingBox.CreateFromPoints(part.Select(v => v.Position));
                target.Add(new Chunk(surface, buffer, box, detail));
            }
        }
    }

    private static float DistanceTo(BoundingBox box, Vector3 point) =>
        Vector3.Distance(Vector3.Clamp(point, box.Min, box.Max), point);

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
        var lightNear = LightMatrix(camera.Target, sun, ShadowNear, 150);
        var lightFar = LightMatrix(camera.Target, sun, ShadowFar, 400);

        foreach (var effect in new[] { _scene, _post })
        {
            Set(effect, "SunDir", sun);
            Set(effect, "SunColor", sunColor);
            Set(effect, "Time", _time);
            Set(effect, "LightViewProj", lightNear);
            Set(effect, "LightViewProjFar", lightFar);
            Set(effect, "ShadowOffset", new Vector2(ShadowNear, ShadowFar) / ShadowSize);
            // posun v metrech dělený hloubkovým rozsahem obou projekcí
            Set(effect, "ShadowBias", new Vector2(0.04f / 299, 0.25f / 799));
            Set(effect, "ShadowTexel", 1f / ShadowSize);
            Set(effect, "ShadowsOn", settings.Shadows ? 1f : 0f);
            Set(effect, "NoiseMap", _noise);
            Set(effect, "HeadPos", HeadPosition);
            Set(effect, "HeadDir", HeadDirection);
            Set(effect, "HeadOn", HeadlightOn ? 1f : 0f);
        }

        DrawShadows(lightNear, lightFar, camera.Position);

        var mirror = Matrix.CreateReflection(new Plane(Vector3.Up, -WaterHeight));
        if (settings.Reflections && settings.Puddles > 0)
        {
            var eye = camera.Position;
            eye.Y = 2 * WaterHeight - eye.Y;
            DrawWorld(_reflection!, mirror * view * projection, eye, settings, true);
        }

        DrawWorld(_color!, viewProj, camera.Position, settings, false);

        if (settings.AmbientOcclusion && Contact is { Length: > 0 })
        {
            _scene.CurrentTechnique = _scene.Techniques["Contact"];
            Set(_scene, "ViewProj", viewProj);
            _device.BlendState = ParticleBlend;
            _device.DepthStencilState = DepthStencilState.DepthRead;
            _device.RasterizerState = RasterizerState.CullNone;
            foreach (var pass in _scene.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleList, Contact, 0, Contact.Length / 3);
            }
        }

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

    private void DrawShadows(Matrix near, Matrix far, Vector3 eye)
    {
        // mapu nesmí zároveň číst žádný sampler
        for (int i = 0; i < 8; i++) _device.Textures[i] = null;
        _device.SetRenderTarget(_shadow);
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Vector4.One, 1f, 0);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullNone;
        _scene.CurrentTechnique = _scene.Techniques["Shadows"];

        // dvě úrovně vedle sebe v jedné textuře
        foreach (var (matrix, offset, isNear) in new[] { (near, 0, true), (far, ShadowSize, false) })
        {
            _device.Viewport = new Viewport(offset, 0, ShadowSize, ShadowSize);
            Set(_scene, "LightViewProj", matrix);
            var frustum = new BoundingFrustum(matrix);
            foreach (var chunk in _chunks.Concat(_overlay))
            {
                if (chunk.Surface is Surface.Ground or Surface.Glow or Surface.Water) continue;
                if (chunk.Detail && (!isNear || DistanceTo(chunk.Box, eye) > DetailDistance)) continue;
                if (frustum.Intersects(chunk.Box)) DrawBuffer(chunk.Buffer);
            }
            DrawObjects(frustum, eye, true);
            DrawVehicle(true);
        }
        Set(_scene, "LightViewProj", near);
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

        var frustum = new BoundingFrustum(viewProj);
        Surface? bound = null;
        foreach (var chunk in _chunks.Concat(_overlay))
        {
            var surface = chunk.Surface;
            // odraz v kalužích je vidět jen zblízka
            if (mirrored && DistanceTo(chunk.Box, eye) > 200) continue;
            if (mirrored && (surface is Surface.Ground or Surface.Water || chunk.Detail) || !frustum.Intersects(chunk.Box)) continue;
            if (chunk.Detail && DistanceTo(chunk.Box, eye) > DetailDistance) continue;
            if (DistanceTo(chunk.Box, eye) > 1300) continue;
            if (bound != surface)
            {
                bound = surface;
                _scene.CurrentTechnique = _scene.Techniques[surface == Surface.Water ? "Water" : "Lit"];
                var material = _materials[surface];
                Set(_scene, "AlbedoMap", material.Albedo);
                Set(_scene, "NormalMap", material.Normal);
                Set(_scene, "OrmMap", material.Orm);
                var (bump, detail) = surface switch
                {
                    Surface.Ground => (0.8f, 0.35f), Surface.Gravel => (1.4f, 0.35f), Surface.Plaster => (0.8f, 0.2f),
                    Surface.Roof => (1.3f, 0.2f), Surface.Wood => (1.2f, 0.2f), Surface.Bark => (1.6f, 0.4f),
                    Surface.Leaves => (1.4f, 0.6f), Surface.Metal => (0.6f, 0f), _ => (0f, 0f)
                };
                Set(_scene, "BumpStrength", bump);
                Set(_scene, "DetailStrength", detail);
                Set(_scene, "Translucency", surface == Surface.Leaves ? 0.28f : 0f);  // dříve 1f dělalo z listí mlhu
                Set(_scene, "Emissive", surface == Surface.Glow ? 1f : 0f);
                Set(_scene, "Puddles", surface == Surface.Ground ? settings.Puddles : 0f);
                Set(_scene, "Variation", surface == Surface.Ground ? 1f : 0f);
                Set(_scene, "MacroStrength", 1f);
                Set(_scene, "AlphaCut", 0f);
            }
            DrawBuffer(chunk.Buffer);
        }
        _scene.CurrentTechnique = _scene.Techniques["Lit"];
        DrawObjects(frustum, eye, false);
        DrawVehicle(false);
    }

    private void DrawObjects(BoundingFrustum frustum, Vector3 eye, bool shadows)
    {
        if (_objects.Batches.Count == 0) return;
        var technique = _scene.CurrentTechnique;
        foreach (var batch in _objects.Batches)
        {
            if (!frustum.Intersects(batch.Box) || Culling && DistanceTo(batch.Box, eye) > 1300) continue;
            var texture = batch.Texture ?? (_white ??= Solid(Color.White));
            if (shadows)
            {
                // výřezy (listí, ploty) vrhají stín podle textury
                _scene.CurrentTechnique = batch.Cutoff > 0 ? _scene.Techniques["ShadowsCutout"] : technique;
                if (batch.Cutoff > 0) Set(_scene, "AlbedoMap", texture);
            }
            else SetPlain(texture, 0f);
            Set(_scene, "AlphaCut", batch.Cutoff);
            DrawBuffer(batch.Buffer);
        }
        _scene.CurrentTechnique = technique;
        Set(_scene, "AlphaCut", 0f);
    }

    // materiál bez procedurálních efektů (vlak, objekty)
    private void SetPlain(Texture2D texture, float glow)
    {
        Set(_scene, "AlbedoMap", texture);
        Set(_scene, "NormalMap", _flatNormal ??= Solid(new Color(128, 128, 255)));
        Set(_scene, "OrmMap", _flatOrm ??= Solid(new Color(255, 90, 0)));
        Set(_scene, "BumpStrength", 0f);
        Set(_scene, "DetailStrength", 0f);
        Set(_scene, "Translucency", 0f);
        Set(_scene, "Emissive", glow);
        Set(_scene, "Puddles", 0f);
        Set(_scene, "Variation", 0f);
        Set(_scene, "MacroStrength", 0f);
        Set(_scene, "AlphaCut", 0f);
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
            if (!shadows) SetPlain(texture, glow);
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

    private static Matrix LightMatrix(Vector3 focus, Vector3 sun, float area, float distance)
    {
        // posun po celých texelech, aby se okraje stínů nechvěly
        var rotation = Matrix.CreateLookAt(sun, Vector3.Zero, Vector3.Up);
        var local = Vector3.Transform(focus, rotation);
        float texel = area / ShadowSize;
        local.X = MathF.Floor(local.X / texel) * texel;
        local.Y = MathF.Floor(local.Y / texel) * texel;
        var center = Vector3.Transform(local, Matrix.Invert(rotation));
        return Matrix.CreateLookAt(center + sun * distance, center, Vector3.Up) *
               Matrix.CreateOrthographic(area, area, 1, distance < 200 ? 300 : 800);
    }

    private void Resize(int width, int height)
    {
        if (_color != null && _color.Width == width && _color.Height == height) return;
        _color?.Dispose();
        _reflection?.Dispose();
        _effects?.Dispose();
        _color = new RenderTarget2D(_device, width, height, false, SurfaceFormat.HdrBlendable,
                                    DepthFormat.Depth24, 2, RenderTargetUsage.DiscardContents);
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
