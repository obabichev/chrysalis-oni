using Godot;

namespace OniNextgen.Game;

/// <summary>Camera circling a target: hold the right mouse button and drag to orbit, wheel to zoom. Yaw 0 looks at the character's front (+Z).</summary>
public partial class OrbitCamera : Camera3D
{
    private bool _dragging;

    public Vector3 Target { get; set; } = new(0, 0.9f, 0);
    public float YawDegrees { get; set; }
    public float PitchDegrees { get; set; } = 10;
    public float Distance { get; set; } = 4;

    public override void _Ready()
    {
        Near = 0.05f;
        Far = 500f;
        Fov = 50f;
    }

    public void SetOrbit(float yawDegrees, float pitchDegrees, float distance)
    {
        YawDegrees = yawDegrees;
        PitchDegrees = Mathf.Clamp(pitchDegrees, -85, 85);
        Distance = Mathf.Clamp(distance, 0.5f, 100f);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Current) return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                _dragging = button.Pressed;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
                Distance = Mathf.Max(Distance / 1.15f, 0.5f);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
                Distance = Mathf.Min(Distance * 1.15f, 100f);
                break;
            case InputEventMouseMotion motion when _dragging:
                SetOrbit(YawDegrees - motion.Relative.X * 0.3f, PitchDegrees + motion.Relative.Y * 0.3f, Distance);
                break;
        }
    }

    public override void _Process(double delta)
    {
        float yaw = Mathf.DegToRad(YawDegrees), pitch = Mathf.DegToRad(PitchDegrees);
        var offset = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch)) * Distance;
        LookAtFromPosition(Target + offset, Target, Vector3.Up);
    }
}
