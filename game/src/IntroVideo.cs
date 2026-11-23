using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// The intro video (R-VIDEO, spec §7.23; cutscenes.md §10): the vanilla data's <c>intro.bik</c> (Bink 1, which Godot
/// cannot play) is converted once with ffmpeg to Ogg Theora in the user folder (<c>user://video/intro.ogv</c>; never
/// next to the data or in the repository) and played full screen at start-up; any key or click skips it. Without the
/// file (AE has none), without ffmpeg or when the conversion fails or times out it is skipped (a log line;
/// <see cref="IntroConversion"/>). Milestone 6: Movies plays any of the data's videos the same way (<see cref="Play"/>:
/// the intro, the outro), each cached under its own name (<c>user://video/outro.ogv</c>).
/// </summary>
public static partial class IntroVideo
{
    public const string BinkName = "intro.bik";
    public const string CachePath = "user://video/intro.ogv";

    /// <summary>The intro at start-up (<see cref="Play"/> with <see cref="BinkName"/>).</summary>
    public static void PlayIfAvailable(Node parent, string gameDataFolder, Action done) => Play(parent, gameDataFolder, BinkName, done);

    /// <summary>
    /// Plays the data's video <paramref name="binkName"/> over everything (converting it first if needed, with a
    /// "preparing" line; a key skips that too and the conversion finishes in the background for the next time), then runs
    /// <paramref name="done"/>; runs it at once when there is nothing to play.
    /// </summary>
    public static void Play(Node parent, string gameDataFolder, string binkName, Action done)
    {
        string bink = Path.Combine(gameDataFolder, binkName);
        string name = IntroConversion.VideoName(binkName);
        if (!File.Exists(bink))
        {
            done();
            return;
        }
        var layer = new CanvasLayer { Layer = 100, Name = GodotNames.Of("IntroVideo") };
        parent.AddChild(layer);
        layer.AddChild(new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1 });
        var label = new Label
        {
            Text = Strings.Get("video.preparing"), AnchorLeft = 0.5f, AnchorTop = 0.5f, HorizontalAlignment = HorizontalAlignment.Center,
        };
        label.AddThemeFontOverride("font", UiSkin.Regular);
        layer.AddChild(label);
        string output = ProjectSettings.GlobalizePath("user://video/" + IntroConversion.CacheName(binkName));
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
                GD.Print($"{name}: playing {output}");
            }).CallDeferred();
        });
    }

    /// <summary>Converts the Bink file with ffmpeg into <paramref name="output"/>; false when it cannot.</summary>
    private static bool Convert(string bink, string output)
    {
        if (!IntroConversion.Run(bink, output, message => GD.Print(message))) return false;
        GD.Print($"{IntroConversion.VideoName(bink)}: converted {bink} to {output}");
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
