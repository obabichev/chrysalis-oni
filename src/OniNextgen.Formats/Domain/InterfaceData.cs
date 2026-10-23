using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// What the HUD and the text screens take from level0 (docs/formats/hud.md): the fixed HUD textures by exact name
/// (<see cref="ArtNames"/>; <c>TXMPleft</c> and <c>TXMPLeft</c> are different textures, so names are never matched
/// ignoring case), the UI font family, the text console and pause screen dialogs, the HUD help layout, the UI skin's
/// part specifications and the health settings. Anything missing or undecodable is left out (an issue, or an exception
/// with <see cref="LoadOptions.Strict"/>); the presentation then falls back to its own drawing.
/// </summary>
public sealed class InterfaceData
{
    public static readonly InterfaceData Empty = new();

    /// <summary>The HUD set (§1), the help pictures and the skin's textures; <c>TXMPlsi_icon</c> is missing in both sets.</summary>
    public static readonly IReadOnlyList<string> ArtNames = new[]
    {
        "TXMPleft", "TXMPright", "TXMPleftRing", "TXMPrightRing", "TXMPupdn_arrow", "TXMPleft_help", "TXMPright_help",
        "TXMPlsi_icon", "TXMPnotfoundtex", "TXMPnavi", "TXMPbuttons",
    };

    /// <summary>Decoded HUD textures by exact instance name.</summary>
    public IReadOnlyDictionary<string, Texture> Art { get; init; } = new Dictionary<string, Texture>(StringComparer.Ordinal);

    public OniFontFamily Font { get; init; } = OniFontFamily.Empty;

    /// <summary>Dialogs by instance name (<see cref="Wmdd.TextConsole"/>, <see cref="Wmdd.PauseScreen"/>).</summary>
    public IReadOnlyDictionary<string, DialogLayout> Dialogs { get; init; } = new Dictionary<string, DialogLayout>(StringComparer.Ordinal);

    public HudHelp Help { get; init; } = HudHelp.Empty;

    /// <summary>The UI skin's parts by instance name (<see cref="Pspc.Outline"/>, <see cref="Pspc.ButtonOff"/>, …).</summary>
    public IReadOnlyDictionary<string, PartSpec> Parts { get; init; } = new Dictionary<string, PartSpec>(StringComparer.Ordinal);

    public HealthSettings Health { get; init; } = HealthSettings.Default;

    public IReadOnlyList<LoadIssue> Issues { get; init; } = Array.Empty<LoadIssue>();

    /// <summary>The texture of exactly <paramref name="name"/>, or <c>TXMPnotfoundtex</c> for the missing LSI icon (as the original).</summary>
    public Texture? ArtOf(string name) =>
        Art.TryGetValue(name, out var texture) ? texture : name == "TXMPlsi_icon" ? Art.GetValueOrDefault("TXMPnotfoundtex") : null;

    public DialogLayout? Dialog(string name) => Dialogs.GetValueOrDefault(name);

    public PartSpec? Part(string name) => Parts.GetValueOrDefault(name);
}

public static class InterfaceLoader
{
    public static InterfaceData Load(LevelFiles files, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        var issues = new List<LoadIssue>();
        var globals = files.Globals;
        T? Try<T>(string what, Func<T> read) where T : class
        {
            try
            {
                return read();
            }
            catch (OniFormatException ex) when (!options.Strict)
            {
                issues.Add(new LoadIssue($"{what}: {ex.Message}"));
                return null;
            }
        }
        InstanceRef? Named(string name) =>
            globals.TryFind(name, out int i) && !globals.Instances[i].IsPlaceholder ? new InstanceRef(globals, i) : null;

        var art = new Dictionary<string, Texture>(StringComparer.Ordinal);
        foreach (string name in InterfaceData.ArtNames)
            if (Named(name) is { } instance && Try(name, () => TextureLoader.Load(instance)) is { } texture)
                art[name] = texture;
        var font = Named(Tsft.DefaultFamily) is { } tsff ? Try(Tsft.DefaultFamily, () => Tsft.ReadFamily(tsff, files)) : null;
        var dialogs = new Dictionary<string, DialogLayout>(StringComparer.Ordinal);
        foreach (string name in new[] { Wmdd.TextConsole, Wmdd.PauseScreen })
            if (Named(name) is { } wmdd && Try(name, () => Wmdd.Read(wmdd, files)) is { } dialog)
                dialogs[name] = dialog;
        var help = Named(Ighh.InstanceName) is { } ighh ? Try(Ighh.InstanceName, () => Ighh.Read(ighh, files)) : null;
        var parts = Named(Pspc.Skin) is { } psui ? Try(Pspc.Skin, () => Pspc.ReadSkin(psui, files)) : null;
        var health = Try("health settings", () => GameSettingsHealth.Read(globals));
        return new InterfaceData
        {
            Art = art, Font = font ?? OniFontFamily.Empty, Dialogs = dialogs, Help = help ?? HudHelp.Empty,
            Parts = parts ?? new Dictionary<string, PartSpec>(StringComparer.Ordinal), Health = health ?? HealthSettings.Default,
            Issues = issues,
        };
    }
}
