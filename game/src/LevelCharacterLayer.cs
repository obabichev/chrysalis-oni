using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// The characters a level places (spec §3.4), standing in their idle pose at their spot and facing. Characters that are
/// not present at level start are dimmed. Toggles: visibility, class-name labels, "start only", lighting.
/// </summary>
public sealed class LevelCharacterLayer
{
    private readonly List<(CharacterPlacement Placement, BuiltCharacter Built)> _placed = new();
    private readonly List<CharacterAssets> _assets = new();
    private readonly List<string> _failedClasses = new();
    private bool _startOnly;
    private bool _playerHidden;

    private LevelCharacterLayer(LevelCharacters source) => Source = source;

    public Node3D Root { get; } = new() { Name = GodotNames.Of("Characters") };
    public LevelCharacters Source { get; }

    public static LevelCharacterLayer Build(LevelCharacters characters, Dictionary<OniTexture, ImageTexture> textures)
    {
        var layer = new LevelCharacterLayer(characters);
        try
        {
            layer.Populate(textures);
        }
        catch
        {
            layer.Root.Free();   // not in the tree yet: free the half-built layer instead of leaking it
            throw;
        }
        return layer;
    }

    private void Populate(Dictionary<OniTexture, ImageTexture> textures)
    {
        // The level has no lights of its own; this one only matters while the lighting toggle (F7) is on, and it lives
        // under Root so it follows the layer's visibility (hidden in the Characters mode, which has its own light).
        Root.AddChild(new DirectionalLight3D { Name = GodotNames.Of("Light"), RotationDegrees = new Vector3(-50, 30, 0), LightEnergy = 1.1f });
        var assets = new Dictionary<string, CharacterAssets>();
        foreach (var (name, character) in Source.Classes)
        {
            try
            {
                assets[name] = CharacterBuilder.Prepare(character, textures);
            }
            catch (System.Exception ex)
            {
                // One class that cannot be prepared loses its placements, not the whole layer.
                _failedClasses.Add(name);
                GD.PushWarning($"character class {name} could not be prepared: {ex.Message}");
            }
        }
        _assets.AddRange(assets.Values);
        foreach (var placement in Source.Placements)
        {
            if (!assets.TryGetValue(placement.ClassName, out var classAssets)) continue;   // unresolved: counted, not shown
            var built = CharacterBuilder.Instantiate(classAssets, dimmed: !placement.InitiallyPresent);
            built.Root.Name = GodotNames.Of($"{placement.Id}_{placement.ClassName}");
            built.Root.Position = BuiltCharacter.ToGodot(OniSpace.ToEngine(placement.Position));
            built.Root.Quaternion = BuiltCharacter.ToGodot(OniSpace.ToEngine(placement.Facing));
            built.Label = new Label3D
            {
                Text = placement.ClassName + (placement.IsPlayer ? " (player)" : placement.InitiallyPresent ? "" : " (not present at start)"),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                FontSize = 48,
                PixelSize = 0.004f,
                Position = new Vector3(0, 2.0f * classAssets.Character.BodyScale, 0),
                Modulate = placement.IsPlayer ? new Color(1, 0.85f, 0.2f) : placement.InitiallyPresent ? Colors.White : new Color(0.6f, 0.6f, 0.6f),
                Visible = false,
            };
            built.Root.AddChild(built.Label);
            Root.AddChild(built.Root);
            _placed.Add((placement, built));
        }
    }

    /// <summary>Hides the player-start character while Play shows the controlled one in its place.</summary>
    public void SetPlayerHidden(bool hidden)
    {
        _playerHidden = hidden;
        SetStartOnly(_startOnly);
    }

    /// <summary>The F4 toggle; the root is also hidden while the Characters mode is shown.</summary>
    public bool Enabled { get; private set; } = true;

    public void SetEnabled(bool on)
    {
        Enabled = on;
        Root.Visible = on;
    }

    public bool Labels { get; private set; }

    public void SetLabels(bool on)
    {
        Labels = on;
        foreach (var (_, built) in _placed) built.Label!.Visible = on;
    }

    /// <summary>Shows only the characters present at level start (the player and a few others).</summary>
    public void SetStartOnly(bool on)
    {
        _startOnly = on;
        foreach (var (placement, built) in _placed) built.Root.Visible = IsShown(placement);
    }

    /// <summary>"Start only" hides the characters absent at start; Play hides the player-start figure.</summary>
    private bool IsShown(CharacterPlacement placement) =>
        (!_startOnly || placement.InitiallyPresent) && !(_playerHidden && placement.IsPlayer);

    public void SetLit(bool lit)
    {
        foreach (var assets in _assets) assets.SetLit(lit);
    }

    public string Summary
    {
        get
        {
            int notPresent = _placed.Count(p => !p.Placement.InitiallyPresent);
            int shown = _placed.Count(p => IsShown(p.Placement));
            return $"characters {(Enabled ? "on" : "off")}: {shown} shown of {Source.Placements.Count} placed " +
                   $"({notPresent} not present at start{(_startOnly ? ", hidden" : ", dimmed")}) · {Source.Unresolved.Count} unresolved" +
                   $" · {Source.Classes.Count} classes" +
                   (_failedClasses.Count > 0 ? $" ({_failedClasses.Count} failed to build)" : "");
        }
    }
}
