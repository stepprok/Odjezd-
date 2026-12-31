using System.Runtime.InteropServices;
using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace OdjezdEditor;

public class ImGuiRenderer
{
    [StructLayout(LayoutKind.Sequential)]
    private struct UiVertex
    {
        public Vector2 Position;
        public Vector2 Uv;
        public Color Color;
    }

    private static readonly VertexDeclaration Declaration = new(20,
        new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0),
        new VertexElement(8, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(16, VertexElementFormat.Color, VertexElementUsage.Color, 0));

    private static readonly (Keys, ImGuiKey)[] KeyMap =
    {
        (Keys.Tab, ImGuiKey.Tab), (Keys.Left, ImGuiKey.LeftArrow), (Keys.Right, ImGuiKey.RightArrow),
        (Keys.Up, ImGuiKey.UpArrow), (Keys.Down, ImGuiKey.DownArrow), (Keys.Home, ImGuiKey.Home),
        (Keys.End, ImGuiKey.End), (Keys.Delete, ImGuiKey.Delete), (Keys.Back, ImGuiKey.Backspace),
        (Keys.Enter, ImGuiKey.Enter), (Keys.Escape, ImGuiKey.Escape), (Keys.A, ImGuiKey.A)
    };

    private readonly Game _game;
    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private readonly Texture2D _font;
    private readonly RasterizerState _rasterizer = new() { CullMode = CullMode.None, ScissorTestEnable = true };
    private GCHandle _ranges;

    public static ImFontPtr TitleFont { get; private set; }
    private int _previousWheel;
    public static ImFontPtr BigFont { get; private set; }
    private readonly Dictionary<IntPtr, Texture2D> _images = new();

    // zpřístupní texturu pro ImGui.Image
    public IntPtr Bind(IntPtr id, Texture2D texture)
    {
        _images[id] = texture;
        return id;
    }

    public ImGuiRenderer(Game game)
    {
        _game = game;
        _device = game.GraphicsDevice;

        ImGui.CreateContext();
        ImGui.StyleColorsDark();
        UiTheme.Apply();
        var io = ImGui.GetIO();
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;

        // písmo se znaky s háčky a čárkami
        const string fontPath = @"C:\Windows\Fonts\segoeui.ttf";
        _ranges = GCHandle.Alloc(new ushort[] { 0x20, 0x17F, 0 }, GCHandleType.Pinned);
        if (File.Exists(fontPath))
            io.Fonts.AddFontFromFileTTF(fontPath, 17f, default(ImFontConfigPtr), _ranges.AddrOfPinnedObject());
        else
            io.Fonts.AddFontDefault();

        const string boldPath = @"C:\Windows\Fonts\seguisb.ttf";
        TitleFont = File.Exists(boldPath)
            ? io.Fonts.AddFontFromFileTTF(boldPath, 20f, default(ImFontConfigPtr), _ranges.AddrOfPinnedObject())
            : io.Fonts.Fonts[0];
        BigFont = File.Exists(boldPath)
            ? io.Fonts.AddFontFromFileTTF(boldPath, 56f, default(ImFontConfigPtr), _ranges.AddrOfPinnedObject())
            : io.Fonts.Fonts[0];

        io.Fonts.GetTexDataAsRGBA32(out IntPtr pixels, out int width, out int height, out int bytes);
        var data = new byte[width * height * bytes];
        Marshal.Copy(pixels, data, 0, data.Length);
        _font = new Texture2D(_device, width, height);
        _font.SetData(data);
        io.Fonts.SetTexID((IntPtr)1);

        _effect = new BasicEffect(_device) { TextureEnabled = true, VertexColorEnabled = true, Texture = _font };

        game.Window.TextInput += (_, e) =>
        {
            if (!char.IsControl(e.Character)) io.AddInputCharacter(e.Character);
        };
    }

    public void BeginFrame(GameTime time)
    {
        var io = ImGui.GetIO();
        var size = _device.PresentationParameters;
        io.DisplaySize = new System.Numerics.Vector2(size.BackBufferWidth, size.BackBufferHeight);
        io.DeltaTime = MathF.Max((float)time.ElapsedGameTime.TotalSeconds, 0.0001f);

        if (_game.IsActive)
        {
            var mouse = Mouse.GetState();
            var keys = Keyboard.GetState();

            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, mouse.LeftButton == ButtonState.Pressed);
            io.AddMouseButtonEvent(1, mouse.RightButton == ButtonState.Pressed);
            io.AddMouseWheelEvent(0, (mouse.ScrollWheelValue - _previousWheel) / 120f);
            _previousWheel = mouse.ScrollWheelValue;

            io.AddKeyEvent(ImGuiKey.ModCtrl, keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl));
            io.AddKeyEvent(ImGuiKey.ModShift, keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift));
            foreach (var (key, imguiKey) in KeyMap)
                io.AddKeyEvent(imguiKey, keys.IsKeyDown(key));
        }

        ImGui.NewFrame();
    }

    public void EndFrame()
    {
        ImGui.Render();
        var draw = ImGui.GetDrawData();
        var size = _device.PresentationParameters;
        var screen = new Rectangle(0, 0, size.BackBufferWidth, size.BackBufferHeight);

        _device.Viewport = new Viewport(screen);
        _device.BlendState = BlendState.NonPremultiplied;
        _device.DepthStencilState = DepthStencilState.None;
        _device.RasterizerState = _rasterizer;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _effect.Projection = Matrix.CreateOrthographicOffCenter(0, screen.Width, screen.Height, 0, -1, 1);

        for (int n = 0; n < draw.CmdListsCount; n++)
        {
            var list = draw.CmdLists[n];
            var raw = new byte[list.VtxBuffer.Size * 20];
            Marshal.Copy(list.VtxBuffer.Data, raw, 0, raw.Length);
            var vertices = MemoryMarshal.Cast<byte, UiVertex>(raw).ToArray();
            var indices = new short[list.IdxBuffer.Size];
            Marshal.Copy(list.IdxBuffer.Data, indices, 0, indices.Length);

            for (int i = 0; i < list.CmdBuffer.Size; i++)
            {
                var cmd = list.CmdBuffer[i];
                var clip = cmd.ClipRect;
                var scissor = Rectangle.Intersect(screen, new Rectangle(
                    (int)clip.X, (int)clip.Y, (int)(clip.Z - clip.X), (int)(clip.W - clip.Y)));
                if (cmd.ElemCount == 0 || scissor.Width <= 0 || scissor.Height <= 0) continue;

                _device.ScissorRectangle = scissor;
                _effect.Texture = _images.TryGetValue(cmd.TextureId, out var image) ? image : _font;
                foreach (var pass in _effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList,
                        vertices, (int)cmd.VtxOffset, vertices.Length - (int)cmd.VtxOffset,
                        indices, (int)cmd.IdxOffset, (int)cmd.ElemCount / 3, Declaration);
                }
            }
        }
    }
}