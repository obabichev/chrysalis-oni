using Godot;

namespace OniNextgen.Game;

/// <summary>Fly camera: hold the right mouse button to look, WASD to move, Q/E down/up, Shift faster, wheel changes speed.</summary>
public partial class FreeCamera : Camera3D
{
    private bool _looking;

    public float Speed { get; private set; } = 10f;
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }

    public override void _Ready()
    {
        Near = 0.05f;
        Far = 2000f;
        Fov = 70f;
        Current = true;
    }

    public void Frame(Aabb bounds) =>
        SetPose(bounds.GetCenter() + new Vector3(0, bounds.Size.Y * 0.25f, 0), 0, -0.3f);

    public void SetPose(Vector3 position, float yaw, float pitch)
    {
        Position = position;
        Yaw = yaw;
        Pitch = pitch;
        Rotation = new Vector3(Pitch, Yaw, 0);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && _looking)
        {
            _looking = false;
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Current) return;   // hidden while another mode (Characters) owns the view
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                _looking = button.Pressed;
                Input.MouseMode = _looking ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
                Speed = Mathf.Min(Speed * 1.25f, 500f);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
                Speed = Mathf.Max(Speed / 1.25f, 0.5f);
                break;
            case InputEventMouseMotion motion when _looking:
                SetPose(Position, Yaw - motion.Relative.X * 0.003f,
                    Mathf.Clamp(Pitch - motion.Relative.Y * 0.003f, -1.55f, 1.55f));
                break;
        }
    }

    public override void _Process(double delta)
    {
        if (!Current) return;
        var direction = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) direction -= Basis.Z;
        if (Input.IsKeyPressed(Key.S)) direction += Basis.Z;
        if (Input.IsKeyPressed(Key.A)) direction -= Basis.X;
        if (Input.IsKeyPressed(Key.D)) direction += Basis.X;
        if (Input.IsKeyPressed(Key.E)) direction += Vector3.Up;
        if (Input.IsKeyPressed(Key.Q)) direction -= Vector3.Up;
        if (direction == Vector3.Zero) return;
        float speed = Speed * (Input.IsKeyPressed(Key.Shift) ? 4f : 1f);
        Position += direction.Normalized() * speed * (float)delta;
    }
}
