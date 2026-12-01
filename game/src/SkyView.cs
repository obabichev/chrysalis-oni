using System;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// The level's sky box (ONSK, docs/formats/environment.md "ONSK: sky box") as the world environment's background: a sky
/// shader picks the face the view direction meets, so the box is infinitely far and follows the camera in the viewer and
/// in Play alike. Faces (R-SkyFaces): front +Z, right −X, back −Z, left +X, top +Y with its lower edge toward the
/// front; the horizon is the middle row of the side faces (the eye level). The bottom slot is empty in all data: below
/// the horizon the sides are dark and the bottom face takes the colour of the front face's bottom row. Planets
/// (R-SkyPlanet): additive quads at their azimuth (0 = the back face) and elevation, half a tangent of
/// <see cref="PlanetScale"/> × width (height) wide. Never fogged (the original draws it with fog off; FogView), no stars or sun flare (no
/// level uses them: star count 0, no flare texture).
/// </summary>
public static class SkyView
{
    /// <summary>
    /// Tangent half-size of a planet per unit of its ONSK width or height: sunset's sun (1 × 1) then spans ~7°, the size
    /// of the glow painted in <c>sunset_back</c> behind it (the data's unit is unknown).
    /// </summary>
    public const float PlanetScale = 0.06f;

    private const string ShaderCode = """
        shader_type sky;
        render_mode use_debanding;
        uniform sampler2D top_face : source_color, filter_linear, repeat_disable;
        uniform sampler2D left_face : source_color, filter_linear, repeat_disable;
        uniform sampler2D right_face : source_color, filter_linear, repeat_disable;
        uniform sampler2D front_face : source_color, filter_linear, repeat_disable;
        uniform sampler2D back_face : source_color, filter_linear, repeat_disable;
        uniform vec4 bottom_color : source_color;
        uniform sampler2D planet : source_color, filter_linear, repeat_disable;
        uniform bool planet_on = false;
        uniform vec3 planet_dir = vec3(0.0, 0.0, -1.0);
        uniform vec3 planet_right = vec3(1.0, 0.0, 0.0);
        uniform vec3 planet_up = vec3(0.0, 1.0, 0.0);
        uniform vec2 planet_half = vec2(0.06);

        vec3 face(sampler2D t, float right, float up, float major) {
            return texture(t, vec2(0.5 + 0.5 * right / major, 0.5 - 0.5 * up / major)).rgb;
        }

        void sky() {
            vec3 d = EYEDIR;
            vec3 a = abs(d);
            vec3 c;
            if (a.y >= a.x && a.y >= a.z) {
                c = d.y > 0.0 ? texture(top_face, vec2(0.5 - 0.5 * d.x / a.y, 0.5 + 0.5 * d.z / a.y)).rgb : bottom_color.rgb;
            } else if (a.z >= a.x) {
                c = d.z > 0.0 ? face(front_face, -d.x, d.y, a.z) : face(back_face, d.x, d.y, a.z);
            } else {
                c = d.x < 0.0 ? face(right_face, -d.z, d.y, a.x) : face(left_face, d.z, d.y, a.x);
            }
            if (planet_on) {
                float along = dot(d, planet_dir);
                if (along > 0.0) {
                    vec3 off = d / along - planet_dir;
                    vec2 p = vec2(dot(off, planet_right), dot(off, planet_up)) / planet_half;
                    if (abs(p.x) <= 1.0 && abs(p.y) <= 1.0) c += texture(planet, vec2(0.5 + 0.5 * p.x, 0.5 - 0.5 * p.y)).rgb;
                }
            }
            COLOR = c;
        }
        """;

    private static Shader? _shader;

    /// <summary>The background colour where there is no sky box (a challenge sets its own sky colour after this).</summary>
    public static readonly Color DefaultBackground = new(0.08f, 0.09f, 0.11f);

    /// <summary>Sets <paramref name="environment"/>'s background to <paramref name="sky"/>, or back to <see cref="DefaultBackground"/> for none.</summary>
    public static void Apply(Godot.Environment environment, SkyBox? sky)
    {
        if (sky is null || sky.Face(Onsk.Front) is null)
        {
            environment.BackgroundMode = Godot.Environment.BGMode.Color;
            environment.BackgroundColor = DefaultBackground;   // a challenge's sky colour never carries into the next level
            environment.Sky = null;
            return;
        }
        var material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = ShaderCode } };
        GodotNames.SetShader(material, "top_face", Upload(sky.Face(Onsk.Top)));
        GodotNames.SetShader(material, "left_face", Upload(sky.Face(Onsk.Left)));
        GodotNames.SetShader(material, "right_face", Upload(sky.Face(Onsk.Right)));
        GodotNames.SetShader(material, "front_face", Upload(sky.Face(Onsk.Front)));
        GodotNames.SetShader(material, "back_face", Upload(sky.Face(Onsk.Back)));
        GodotNames.SetShader(material, "bottom_color", BottomRow(sky.Face(Onsk.Front)!));
        if (sky.Planets.Count > 0)
        {
            // Only the first planet: no sky has more than one (sunset's sun).
            var planet = sky.Planets[0];
            float az = planet.Azimuth, el = planet.Elevation;
            var dir = new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), -Mathf.Cos(az) * Mathf.Cos(el));
            var right = dir.Cross(Vector3.Up).Normalized();
            GodotNames.SetShader(material, "planet", Upload(planet.Texture));
            GodotNames.SetShader(material, "planet_on", true);
            GodotNames.SetShader(material, "planet_dir", dir);
            GodotNames.SetShader(material, "planet_right", right);
            GodotNames.SetShader(material, "planet_up", right.Cross(dir));
            GodotNames.SetShader(material, "planet_half", new Vector2(planet.Width, planet.Height) * PlanetScale);
        }
        environment.Sky = new Sky { SkyMaterial = material, RadianceSize = Sky.RadianceSizeEnum.Size32 };
        environment.BackgroundMode = Godot.Environment.BGMode.Sky;
    }

    /// <summary>The texture as a Godot texture; a 1×1 black one for none.</summary>
    private static ImageTexture Upload(OniTexture? source)
    {
        using var image = source is null
            ? Image.CreateFromData(1, 1, false, Image.Format.Rgba8, new byte[] { 0, 0, 0, 255 })
            : Image.CreateFromData(source.Width, source.Height, false, Image.Format.Rgba8, source.Rgba);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>The mean colour of the texture's bottom row (what lies below the horizon).</summary>
    private static Color BottomRow(OniTexture texture)
    {
        int row = (texture.Height - 1) * texture.Width * 4;
        float r = 0, g = 0, b = 0;
        for (int x = 0; x < texture.Width; x++)
        {
            r += texture.Rgba[row + x * 4];
            g += texture.Rgba[row + x * 4 + 1];
            b += texture.Rgba[row + x * 4 + 2];
        }
        float n = Math.Max(1, texture.Width) * 255f;
        return new Color(r / n, g / n, b / n);
    }
}
