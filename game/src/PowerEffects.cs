using System;
using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// How a character's power states look (R-ShieldLook, R-CloakLook, R-DaodanLook; hud.md §8). The data's effect textures
/// (TXMPSHIELD, TXMPINVIS, TXMPDAODAN_SHIELD, with the flags ShieldEffect, InvisibilityEffect, DaodanEffect) are plain
/// white 32×32 squares, so the original's look is its engine's and is not in the data; ours, assumed: a second skin
/// over the body parts, grown a little along the normals, additive, brightest at the silhouette, with a moving
/// shimmer. A force shield shows while she has one, fading as it wears off (the item's page), and brightens on a blow;
/// a boss shield only flashes on a blow; Daodan mode glows with its amount. Colours come from the data's particles:
/// shield hits' blue (<c>hitshi</c>), a super shield's red (<c>hitsupshi</c>), Konoko's purple and Muro's orange
/// (<c>super_e01</c>, <c>murosuper_e01</c>). The phase cloak fades the body and its weapon to almost nothing over the 90
/// ticks an AI takes to lose her, leaving a faint shimmer; a touch brings them back for that moment. The skin's nodes
/// are made the first time a state shows, and cost nothing before; they do not touch the body's own materials or the hit flash's overlay.
/// </summary>
public sealed class PowerEffects
{
    /// <summary>How long a shield's flash on a blow lasts (seconds).</summary>
    public const double HitFlashSeconds = 0.4;

    private const string ShaderCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled;
        uniform vec3 tint = vec3(1.0);
        uniform float strength = 0.0;
        void vertex() { VERTEX += NORMAL * 0.012; }
        void fragment() {
            float rim = pow(1.0 - abs(dot(NORMAL, VIEW)), 1.6);
            float shimmer = 0.75 + 0.25 * sin((UV.x + UV.y) * 40.0 + TIME * 7.0) * sin(UV.y * 23.0 - TIME * 4.0);
            ALBEDO = tint;
            ALPHA = clamp(strength * (0.08 + rim) * shimmer, 0.0, 1.0);
        }
        """;

    private static readonly Shader Skin = new() { Code = ShaderCode };
    private static readonly Color ShieldTint = new(0.1f, 0.5f, 0.95f), SuperShieldTint = new(1, 0.1f, 0.45f), InvisTint = new(0, 0.69f, 0.88f),
        KonokoDaodan = new(0.45f, 0.1f, 0.9f), MuroDaodan = new(1, 0.45f, 0.15f);

    private readonly Fighter _fighter;
    private readonly BuiltCharacter _built;
    private readonly WeaponView _weapon;
    private ShaderMaterial? _material;
    private MeshInstance3D[]? _shells;
    private int _flashSeen = int.MinValue;
    private double _flash;
    private float _fade;

    public PowerEffects(Fighter fighter, BuiltCharacter built, WeaponView weapon)
    {
        _fighter = fighter;
        _built = built;
        _weapon = weapon;
    }

    /// <summary>How much of the body the phase cloak leaves to see, 1 (uncloaked or just touched) to 0 (R-CloakLook).</summary>
    public float BodySeen => _fighter.Alive && _fighter.Inventory.Cloaks > 0
        ? 1 - Mathf.Min(_fighter.CloakedFor / (float)Fighter.CloakHideTicks, 1)
        : 1;

    /// <summary>Takes the fighter's state for this frame.</summary>
    public void Render(double delta)
    {
        var f = _fighter;
        if (f.ShieldHitAt != _flashSeen)
        {
            _flashSeen = f.ShieldHitAt;
            _flash = HitFlashSeconds;
        }
        else if (_flash > 0) _flash -= delta;
        float flash = (float)Mathf.Max(_flash / HitFlashSeconds, 0);
        float shield = f.Alive ? f.Inventory.Shields / (float)Inventory.FullShield : 0;
        float super = f.SuperAmount;
        bool cloaked = f.Alive && f.Inventory.Cloaks > 0;

        // The strongest state picks the colour.
        float strength = 0;
        var tint = ShieldTint;
        void Offer(float s, Color c)
        {
            if (s > strength) (strength, tint) = (s, c);
        }
        Offer(shield > 0 ? 0.35f + 0.65f * shield + flash : 0, ShieldTint);
        if (f.BossShield) Offer(f.Stats.SuperShield ? 1.6f * flash : 1.3f * flash, f.Stats.SuperShield ? SuperShieldTint : ShieldTint);
        Offer(super > 0 ? 0.3f + 0.7f * super : 0, f.Setup.Effects.Particles.TryGetValue("super_glow", out var glow) && glow.ClassName.StartsWith("muro", StringComparison.Ordinal) ? MuroDaodan : KonokoDaodan);
        float seen = BodySeen;
        if (cloaked) Offer(0.25f + 0.6f * seen, InvisTint);
        Show(strength, tint);

        // The body and its weapon fade under the cloak.
        float fade = cloaked ? 0.95f - 0.75f * seen : 0;
        if (fade == _fade) return;
        _fade = fade;
        foreach (var mesh in _built.Instances) mesh.Transparency = fade;
        _weapon.Fade = fade;
    }

    private void Show(float strength, Color tint)
    {
        if (strength <= 0 && _shells is null) return;
        if (_shells is null)
        {
            _material = new ShaderMaterial { Shader = Skin };
            _shells = new MeshInstance3D[_built.Instances.Length];
            for (int i = 0; i < _shells.Length; i++)
            {
                var part = _built.Instances[i];
                _shells[i] = new MeshInstance3D
                {
                    Name = GodotNames.Of("PowerSkin"), Mesh = part.Mesh, MaterialOverride = _material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                part.AddChild(_shells[i]);
            }
        }
        foreach (var shell in _shells) shell.Visible = strength > 0;
        GodotNames.SetShader(_material!, "strength", strength);
        GodotNames.SetShader(_material!, "tint", new Vector3(tint.R, tint.G, tint.B));
    }
}
