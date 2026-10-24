using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

namespace OniNextgen.Game;

/// <summary>
/// The intro video (R-VIDEO, spec §7.23; cutscenes.md §10): the vanilla data's <c>intro.bik</c> (Bink 1, which Godot
/// cannot play) is converted once with ffmpeg to Ogg Theora in the user folder (<c>user://video/intro.ogv</c>; never
/// next to the data or in the repository) and played full screen at start-up; any key or click skips it. Without the
/// file (AE has none), without ffmpeg or when the conversion fails or times out it is skipped (a log line;
/// <see cref="IntroConversion"/>).
/// </summary>
public static partial class IntroVideo
{
    public const string BinkName = "intro.bik";
    public const string CachePath = "user://video/intro.ogv";

    /// <summary>
    /// Plays the intro over everything (converting it first if needed, with a "preparing" line; a key skips that too and
    /// the conversion finishes in the background for the next start), then runs <paramref name="done"/>; runs it at once
    /// when there is nothing to play.
    /// </summary>
    public static void PlayIfAvailable(Node parent, string gameDataFolder, Action done)
    {
        string bink = Path.Combine(gameDataFolder, BinkName);
        if (!File.Exists(bink))
        {
            done();
            return;
        }
        var layer = new CanvasLayer { Layer = 100, Name = "IntroVideo" };
        parent.AddChild(layer);
        layer.AddChild(new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1 });
        var label = new Label
        {
            Text = "Preparing the intro video…", AnchorLeft = 0.5f, AnchorTop = 0.5f, HorizontalAlignment = HorizontalAlignment.Center,
        };
        label.AddThemeFontOverride("font", UiFonts.Default);
        layer.AddChild(label);
        string output = ProjectSettings.GlobalizePath(CachePath);
        bool finished = false;
        void Finish()
        {
            if (finished) return;
            finished = true;
            layer.QueueFree();
            done();
        }
        layer.AddChild(new Skipper { AnchorRight = 1, AnchorBottom = 1, Skipped = Finish });
        Task.Run(() => File.Exists(output) || Convert(bink, output)).ContinueWith(task =>
        {
            bool ready = task.Status == TaskStatus.RanToCompletion && task.Result;
            Callable.From(() =>
            {
                if (finished) return;
                if (!ready)
                {
                    Finish();
                    return;
                }
                label.QueueFree();
                var player = new VideoStreamPlayer
                {
                    Stream = new VideoStreamTheora { File = output }, Expand = true, MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                // The video keeps its 4:3 picture (512 × 384) in any window.
                var box = new AspectRatioContainer
                {
                    Ratio = 4f / 3, StretchMode = AspectRatioContainer.StretchModeEnum.Fit, MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                box.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                box.AddChild(player);
                layer.AddChild(box);
                layer.MoveChild(box, 1);
                player.Finished += Finish;
                player.Play();
                GD.Print($"intro: playing {output}");
            }).CallDeferred();
        });
    }

    /// <summary>Converts the Bink file with ffmpeg into <paramref name="output"/>; false when it cannot.</summary>
    private static bool Convert(string bink, string output)
    {
        if (!IntroConversion.Run(bink, output, message => GD.Print(message))) return false;
        GD.Print($"intro: converted {bink} to {output}");
        return true;
    }

    /// <summary>Any key, click or pad button skips.</summary>
    private sealed partial class Skipper : Control
    {
        public Action? Skipped { get; set; }

        public override void _Input(InputEvent e)
        {
            if (e is not (InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })) return;
            GetViewport().SetInputAsHandled();
            var skipped = Skipped;
            Skipped = null;
            skipped?.Invoke();
        }
    }
}
