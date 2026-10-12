using Godot;

namespace OniNextgen.Game;

public partial class LoadingScreen : CenterContainer
{
    private readonly Label _label = new();
    private readonly ProgressBar _bar = new()
    {
        MinValue = 0, MaxValue = 1, Step = 0.001, CustomMinimumSize = new Vector2(480, 24),
    };
    private volatile float _progress;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var box = new VBoxContainer();
        box.AddChild(_label);
        box.AddChild(_bar);
        AddChild(box);
        Hide();
    }

    public void Begin(string text)
    {
        _label.Text = text;
        _progress = 0;
        _bar.Value = 0;
        Show();
    }

    /// <summary>Safe to call from the loading thread.</summary>
    public void Report(float progress) => _progress = progress;

    public void End() => Hide();

    public override void _Process(double delta)
    {
        if (Visible) _bar.Value = _progress;
    }
}
