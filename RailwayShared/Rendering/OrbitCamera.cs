using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace RailwayShared.Rendering;

public class OrbitCamera
{
    private Vector3 _target = Vector3.Zero;
    private float _yaw = 0.6f, _pitch = 0.5f, _distance = 30f;
    private MouseState? _previousMouse;

    public virtual Vector3 Target => _target;

    public virtual Vector3 Position => _target + _distance * new Vector3(
        MathF.Cos(_pitch) * MathF.Sin(_yaw),
        MathF.Sin(_pitch),
        MathF.Cos(_pitch) * MathF.Cos(_yaw));

    public virtual Matrix View => Matrix.CreateLookAt(Position, _target, Vector3.Up);

    public virtual Matrix Projection(float aspectRatio) =>
        Matrix.CreatePerspectiveFieldOfView(MathHelper.PiOver4, aspectRatio, 0.4f, 2000f);

        public void Reset()
    {
        _target = Vector3.Zero;
        _yaw = 0.6f;
        _pitch = 0.5f;
        _distance = 30f;
    }

    public void LookAt(Vector3 target) => _target = target;

    public virtual void Update(GameTime time, KeyboardState keys, MouseState mouse,
                       bool allowKeyboard, bool allowMouse)
    {
        var previous = _previousMouse ?? mouse;
        _previousMouse = mouse;

        if (allowMouse)
        {
            if (mouse.RightButton == ButtonState.Pressed)
            {
                _yaw -= (mouse.X - previous.X) * 0.005f;
                _pitch = MathHelper.Clamp(_pitch + (mouse.Y - previous.Y) * 0.005f, 0.05f, 1.5f);
            }

            int wheel = mouse.ScrollWheelValue - previous.ScrollWheelValue;
            _distance = MathHelper.Clamp(_distance - wheel * 0.02f, 3f, 600f);
        }

        if (!allowKeyboard || keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl))
            return;

        var forward = new Vector3(-MathF.Sin(_yaw), 0, -MathF.Cos(_yaw));
        var right = Vector3.Cross(forward, Vector3.Up);
        float step = 15f * (float)time.ElapsedGameTime.TotalSeconds;

        if (keys.IsKeyDown(Keys.W)) _target += forward * step;
        if (keys.IsKeyDown(Keys.S)) _target -= forward * step;
        if (keys.IsKeyDown(Keys.D)) _target += right * step;
        if (keys.IsKeyDown(Keys.A)) _target -= right * step;
    }
}