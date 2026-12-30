using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Rendering;

namespace RailwaySimulator;

// Chůze z pohledu první osoby: WSAD, myš, Shift = sprint.
public class FirstPersonCamera : OrbitCamera
{
    private const float EyeHeight = 1.7f;
    private const float WalkSpeed = 4f, SprintSpeed = 8f;
    private const float Sensitivity = 0.0025f;

    private Vector3 _position = new(0, EyeHeight, 10);
    private float _yaw, _pitch;

    // Bod v okně, kam hra po každém snímku vrací kurzor.
    public Point MouseCenter { get; set; }
    // false = v tomto snímku myš nečíst (kurzor ještě není uprostřed)
    public bool MouseCaptured { get; set; }

    private Vector3 Flat => new(MathF.Sin(_yaw), 0, -MathF.Cos(_yaw));
    private Vector3 Look => Flat * MathF.Cos(_pitch) + Vector3.Up * MathF.Sin(_pitch);

    public override Vector3 Position => _position;
    // bod před hráčem, kolem kterého se počítají stíny a částice
    public override Vector3 Target => _position + Flat * 15f;
    public override Matrix View => Matrix.CreateLookAt(_position, _position + Look, Vector3.Up);

    public override Matrix Projection(float aspectRatio) =>
        Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(68), aspectRatio, 0.1f, 2000f);

    public void Place(Vector3 feet, Vector3 direction)
    {
        _position = new Vector3(feet.X, TestScene.Terrain.HeightAt(feet.X, feet.Z) + EyeHeight, feet.Z);
        _yaw = MathF.Atan2(direction.X, -direction.Z);
        _pitch = 0;
    }

    public override void Update(GameTime time, KeyboardState keys, MouseState mouse,
                                bool allowKeyboard, bool allowMouse)
    {
        if (allowMouse && MouseCaptured)
        {
            _yaw += (mouse.X - MouseCenter.X) * Sensitivity;
            _pitch = MathHelper.Clamp(_pitch - (mouse.Y - MouseCenter.Y) * Sensitivity, -1.45f, 1.45f);
        }
        if (!allowKeyboard) return;

        var right = Vector3.Cross(Flat, Vector3.Up);
        var move = Vector3.Zero;
        if (keys.IsKeyDown(Keys.W)) move += Flat;
        if (keys.IsKeyDown(Keys.S)) move -= Flat;
        if (keys.IsKeyDown(Keys.D)) move += right;
        if (keys.IsKeyDown(Keys.A)) move -= right;
        if (move.LengthSquared() < 0.01f) return;

        bool sprint = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
        var step = Vector3.Normalize(move) * (sprint ? SprintSpeed : WalkSpeed)
                   * (float)time.ElapsedGameTime.TotalSeconds;

        // osy zvlášť, aby se dalo klouzat podél zdi
        TryMove(new Vector3(step.X, 0, 0));
        TryMove(new Vector3(0, 0, step.Z));
    }

    private void TryMove(Vector3 step)
    {
        var next = _position + step;
        // zkušební budova je pevná
        if (next.X > -10.9f && next.X < -5.1f && next.Z > -5.4f && next.Z < 5.4f) return;
        next.X = MathHelper.Clamp(next.X, -99, 99);
        next.Z = MathHelper.Clamp(next.Z, -99, 99);
        next.Y = TestScene.Terrain.HeightAt(next.X, next.Z) + EyeHeight;
        _position = next;
    }
}
