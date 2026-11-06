using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Menus;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// The original's two round HUD dials (docs/formats/hud.md §2), redrawn as vector geometry at modern resolutions
/// (R-HudScale): the 128-pixel reference dial × <see cref="Scale"/> = window height / 480 × the HudScale setting, 10
/// reference pixels from the side edges, flush with the bottom. The weapon dial (bottom-left; R-HudSides, the HudMirror
/// setting swaps the sides) shows the magazine (the weapon's own Empty art under its Fill art revealed clockwise from
/// 15°), up to six spare clips (upper left) and cells (lower left), the weapon icon while drawn, the compass arc toward
/// the objective target (R-Compass; widening as she nears) with the up/down arrow, and beside it the large ammo number
/// (R-AmmoNumber). The health dial (bottom-right) shows health counter-clockwise from 9 o'clock in the game settings'
/// colour ramp (pulsing below 30 %), over-health from 12 o'clock, the hypo fore-shadow and the damage after-shadow, up to
/// six hypos, the hit quadrants (the attacker's side, ahead at the top), the LSI and the countdown. Elements flash with
/// <c>ui_flash_element</c>; <c>ui_show_element left/right</c> hides the weapon/health dial. H shows the original help
/// pictures and labels. The force shield (with an after-shadow like health's) and the phase cloak fill their arcs on the
/// outer ring. Bearings (compass, hits) are relative to the camera's heading, which is what the player steers by.
/// </summary>
public sealed class HudDials
{
    // Colours sampled from the original art (hud.md R-HudScale).
    public static readonly Color Outline = new(0x80 / 255f, 0x70 / 255f, 0xD0 / 255f, 0.9f);
    public static readonly Color Disc = new(0.07f, 0.08f, 0.13f, 0.85f);
    public static readonly Color Backing = new(0, 0, 0, 0.28f);
    public static readonly Color HealthTrack = new(0.25f, 0.02f, 0.02f, 0.75f);
    public static readonly Color Ammo = new(0xF0 / 255f, 0, 0), Cells = new(0x50 / 255f, 0xE0 / 255f, 0), Compass = new(0xF0 / 255f, 0xF0 / 255f, 0);
    public static readonly Color Hypo = new(0xF0 / 255f, 0x50 / 255f, 0x20 / 255f), Hit = new(0xF0 / 255f, 0xA0 / 255f, 0);
    public static readonly Color ShieldColour = new(0xF0 / 255f, 0x80 / 255f, 0xF0 / 255f), InvisColour = new(0, 0xB0 / 255f, 0xE0 / 255f);
    public static readonly Color HelpText = new(0.3f, 1f, 0.3f), HelpShadow = new(0.45f, 0.45f, 0.45f, 0.9f);

    /// <summary>The magazine size the data uses for "infinite" (w10_sni, w12_ba2).</summary>
    public const int InfiniteShots = 9999;

    private readonly HealthMeter _health = new();
    private readonly HealthMeter _shield = new();
    private readonly int[] _hitAt = { int.MinValue, int.MinValue, int.MinValue, int.MinValue };
    /// <summary>The hit and shot events already lit (reference identity), pruned when large.</summary>
    private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);

    /// <summary>The reference-to-screen scale of this frame.</summary>
    public float Scale { get; private set; } = 1;

    /// <summary>Show the original help pictures and labels (H).</summary>
    public bool HelpShown { get; set; }

    /// <summary>The weapon dial's centre and the health dial's centre this frame (screen pixels).</summary>
    public Vector2 WeaponCentre { get; private set; }
    public Vector2 HealthCentre { get; private set; }

    /// <summary>The screen rectangle the dials and the ammo number cover (the marker keeps clear of it).</summary>
    public float TopY => WeaponCentre.Y - HudDial.Size / 2 * Scale;

    public void Reset()
    {
        _health.Update(int.MinValue, 1, 1, 0);
        _shield.Update(int.MinValue, 0, Inventory.FullShield, 0, 1);
        Array.Fill(_hitAt, int.MinValue);
        _seen.Clear();
    }

    /// <summary>Takes the world's state for this frame: the meter's shadows, new hits on her, the layout.</summary>
    public void Update(HudFrame f)
    {
        float size = f.Size.Y / 480 * f.Settings.HudScale;
        Scale = size;
        float half = HudDial.Size / 2 * size, margin = HudDial.Margin * size;
        var left = new Vector2(margin + half, f.Size.Y - half);
        var right = new Vector2(f.Size.X - margin - half, f.Size.Y - half);
        (WeaponCentre, HealthCentre) = f.Settings.HudMirror ? (right, left) : (left, right);
        if (f.Player is not { } player) return;
        _health.Update(f.World.Tick, player.Health, player.MaxHealth, player.PendingHypo, f.Ui.Health.BoostedHealth);
        _shield.Update(f.World.Tick, player.Inventory.Shields, Inventory.FullShield, 0, 1);
        // Her own records and every attacker's: a record is overwritten by the next exchange of either participant, so
        // a blow on her in the same tick as one of hers on someone else is still in the attacker's record.
        if (_seen.Count > 512) _seen.Clear();
        Consider(f, player, player.LastHit, player.LastShot);
        var fighters = f.World.Combat.Fighters;
        for (int i = 0; i < fighters.Count; i++)
            if (fighters[i] != player) Consider(f, player, fighters[i].LastHit, fighters[i].LastShot);
    }

    private void Consider(HudFrame f, Fighter player, HitEvent? hit, ShotEvent? shot)
    {
        if (hit is not null && hit.Victim == player && hit.Attacker != player && _seen.Add(hit)) Light(f, hit.Attacker.Position, hit.Tick);
        if (shot is { Owner: { } owner } && shot.Victim == player && owner != player && _seen.Add(shot)) Light(f, owner.Position, shot.Tick);
    }

    private void Light(HudFrame f, System.Numerics.Vector3 attacker, int tick)
    {
        if (f.Bearing(attacker) is { } bearing) _hitAt[HudDial.HitQuadrant(bearing)] = tick;
    }

    /// <summary>Draws the dials' vector parts and texts (normal blending).</summary>
    public void Draw(CanvasItem c, HudFrame f)
    {
        if (f.Player is not { } player) return;
        var text = f.World.Text;
        if (text.UiShown.GetValueOrDefault("left", true)) DrawWeaponDial(c, f, player);
        if (text.UiShown.GetValueOrDefault("right", true)) DrawHealthDial(c, f, player);
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (HelpShown) DrawHelpLabels(c, f);
    }

    /// <summary>Draws the dials' original art that is additive (the weapon's Empty and Fill, its icon, the help pictures).</summary>
    public void DrawAdditive(CanvasItem c, HudFrame f)
    {
        if (f.Player is not { } player) return;
        var text = f.World.Text;
        if (text.UiShown.GetValueOrDefault("left", true) && player.Weapon is { } weapon)
        {
            Begin(c, WeaponCentre);
            float flash = Flash(f, "ammo");
            if (f.Upload(weapon.Class.AmmoEmpty) is { } empty)
                c.DrawTextureRect(empty, new Rect2(-HudDial.Size / 2, -HudDial.Size / 2, HudDial.Size, HudDial.Size), false, new Color(1, 1, 1, flash));
            if (f.Upload(weapon.Class.AmmoFill) is { } fill && !InfiniteMagazine(weapon))
            {
                var arc = HudDial.Rounds(weapon.Magazine, (int)weapon.Class.Data.MaxShots);
                if (!arc.Empty) Sector(c, HudDial.RoundsInner, HudDial.RoundsOuter, arc, new Color(1, 1, 1, flash), fill);
            }
            if (player.Armed && f.Upload(weapon.Class.AmmoIcon) is { } icon)
            {
                float s = HudDial.IconSize;
                c.DrawTextureRect(icon, new Rect2(-s / 2, -s / 2, s, s), false, new Color(1, 1, 1, Flash(f, "weapon")));
            }
        }
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (!HelpShown) return;
        for (int side = 0; side < 2; side++)
        {
            bool weaponSide = side == 0;
            string? name = weaponSide ? f.Ui.Help.LeftPicture : f.Ui.Help.RightPicture;
            if (name is null || f.UploadArt(name) is not { } picture) continue;
            var (origin, mirrored) = HelpOrigin(f, weaponSide);
            var rect = new Rect2(origin, new Vector2(HudDial.Size, HudDial.Size) * Scale);
            if (mirrored)
            {
                c.DrawSetTransform(new Vector2(rect.Position.X + rect.Size.X, rect.Position.Y), 0, new Vector2(-1, 1));
                c.DrawTextureRect(picture, new Rect2(Vector2.Zero, rect.Size), false);
                c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
            else c.DrawTextureRect(picture, rect, false);
        }
    }

    // ---- weapon dial ----

    private void DrawWeaponDial(CanvasItem c, HudFrame f, Fighter player)
    {
        Begin(c, WeaponCentre);
        Background(c);
        // Spare slots: twelve outlined segments down the left side, filled by the clips (up) and cells (down).
        for (int i = 0; i < HudDial.SpareMarks; i++)
        {
            OutlineSector(c, HudDial.SparesInner, HudDial.SparesOuter, Inset(HudDial.Spare(i, cells: false), 1.5f));
            OutlineSector(c, HudDial.SparesInner, HudDial.SparesOuter, Inset(HudDial.Spare(i, cells: true), 1.5f));
        }
        float ballistic = Flash(f, "ballistic"), energy = Flash(f, "energy");
        for (int i = 0; i < Math.Min(HudDial.SpareMarks, player.Inventory.Clips); i++)
            Sector(c, HudDial.SparesInner + 1, HudDial.SparesOuter - 1, Inset(HudDial.Spare(i, cells: false), 2.5f), Ammo with { A = ballistic });
        for (int i = 0; i < Math.Min(HudDial.SpareMarks, player.Inventory.Cells); i++)
            Sector(c, HudDial.SparesInner + 1, HudDial.SparesOuter - 1, Inset(HudDial.Spare(i, cells: true), 2.5f), Cells with { A = energy });
        // The rounds ring and the compass ring.
        c.DrawArc(Vector2.Zero, HudDial.RoundsOuter, 0, Mathf.Tau, 96, Outline, 1.2f, true);
        c.DrawArc(Vector2.Zero, HudDial.CompassOuter + 1, 0, Mathf.Tau, 96, Outline, 1.2f, true);
        for (int q = 0; q < 4; q++)
        {
            var d = Vector2.FromAngle(q * Mathf.Pi / 2 + Mathf.Pi / 4);
            c.DrawLine(d * HudDial.CompassInner, d * (HudDial.CompassOuter + 1), Outline, 1.2f, true);
        }
        c.DrawArc(new Vector2(HudDial.ArrowOffset, 0), 6, 0, Mathf.Tau, 24, Outline, 1.2f, true);

        // The compass toward the objective target, and the up/down arrow.
        var text = f.World.Text;
        if (text.Target is { } target && f.CompassBearing(target) is { } bearing)
        {
            float distance = System.Numerics.Vector3.Distance(target, player.Position);
            float halfWidth = HudDial.CompassHalfWidth(distance, f.TargetSetDistance, text.TargetMinDistance);
            float alpha = text.ObjectivePromptVisible ? HudDial.FlashAlpha(f.World.Tick) : Flash(f, "compass");
            float centre = HudDial.ScreenAngle(bearing);
            Sector(c, HudDial.CompassInner, HudDial.CompassOuter, new ArcSpan(centre - halfWidth, centre + halfWidth), Compass with { A = alpha });
            float height = target.Y - player.Position.Y;
            if (Math.Abs(height) > HudDial.ArrowHeight && f.UploadArt("TXMPupdn_arrow") is { } arrow)
            {
                // The arrow points up for a target above, flipped for one below.
                float s = HudDial.ArrowSize;
                c.DrawSetTransform(WeaponCentre + new Vector2(HudDial.ArrowOffset, 0) * Scale, 0, new Vector2(Scale, height > 0 ? Scale : -Scale));
                c.DrawTextureRect(arrow, new Rect2(-s / 2, -s / 2, s, s), false, new Color(1, 1, 1, Flash(f, "arrow")));
            }
        }
        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (!HelpShown) DrawAmmoNumber(c, f, player);   // the help labels take its place
    }

    /// <summary>
    /// R-AmmoNumber [R, modern]: beside the weapon dial, toward the screen centre, the magazine in a large bold numeral
    /// with "/magazine" small after it and the spare clips or cells below in their colour; red when empty (pulsing, with
    /// an "R" after the spares, while a spare could reload it: R-ManualReload), a spinner
    /// while reloading, dimmed while holstered, ∞ for infinite magazines; nothing without a weapon or while the help shows.
    /// </summary>
    private void DrawAmmoNumber(CanvasItem c, HudFrame f, Fighter player)
    {
        if (player.Weapon is not { } weapon) return;
        bool right = f.Settings.HudMirror;   // the weapon dial is on the right: the number goes to its left
        float s = Scale;
        var big = UiSkin.Hud.Get(27, true, s);
        var small = UiSkin.Hud.Get(11, true, s);
        var spareFont = UiSkin.Hud.Get(13, true, s);
        float alpha = (player.Holstered ? 0.55f : 1) * Flash(f, "ammo");
        float edge = right ? WeaponCentre.X - (HudDial.Size / 2 + 6) * s : WeaponCentre.X + (HudDial.Size / 2 + 6) * s;
        float baseline = WeaponCentre.Y + 6 * s;
        bool cells = weapon.Class.UsesCells;
        int spares = player.Inventory.Spares(cells);
        bool empty = weapon.Magazine == 0 && !weapon.InfiniteAmmo;
        // R-ManualReload: an empty magazine with a spare carried waits for R, so the red number pulses (steady red: no spare).
        bool reloadable = empty && !player.Reloading && weapon.CanReload(spares);
        float pulse = reloadable ? 0.55f + 0.45f * Mathf.Cos((float)(Time.GetTicksMsec() % 800 / 800.0 * Mathf.Tau)) : 1;
        var colour = empty ? new Color(1f, 0.25f * pulse, 0.15f * pulse, alpha * (0.4f + 0.6f * pulse)) : new Color(1, 1, 1, alpha);
        var shadow = new Color(0, 0, 0, 0.7f * alpha);
        bool infinite = InfiniteMagazine(weapon) || weapon.InfiniteAmmo;
        string magazine = Cached(ref _maxText, (int)weapon.Class.Data.MaxShots, "/");
        string number = Cached(ref _roundsText, weapon.Magazine, "");
        float numberWidth = infinite ? big.Size * 1.1f : big.Width(number);
        float slashWidth = infinite ? 0 : small.Width(magazine);
        float total = numberWidth + 3 * s + slashWidth;
        float x = right ? edge - total : edge;
        if (infinite) DrawInfinity(c, new Vector2(x + numberWidth / 2, baseline - big.Ascent * 0.4f), numberWidth * 0.45f, colour, s);
        else
        {
            c.DrawString(big.Font, new Vector2(x, baseline) + new Vector2(1.5f, 1.5f) * s / 1.35f, number, HorizontalAlignment.Left, -1, big.Size, shadow);
            c.DrawString(big.Font, new Vector2(x, baseline), number, HorizontalAlignment.Left, -1, big.Size, colour);
            c.DrawString(small.Font, new Vector2(x + numberWidth + 3 * s, baseline), magazine, HorizontalAlignment.Left, -1, small.Size,
                new Color(0.75f, 0.75f, 0.8f, alpha));
        }
        // Spares below: the clips' or cells' count in their colour, or a spinner while reloading.
        float line = baseline + spareFont.Height + 2 * s;
        // Light, saturated and shadowed so the count reads on any background (the user found the old meter hard to read).
        var spareColour = (cells ? Cells : Ammo).Lightened(0.45f) with { A = alpha };
        if (player.Reloading)
        {
            var at = new Vector2(right ? edge - 8 * s : x + 8 * s, line - spareFont.Ascent * 0.35f);
            float start = (float)(Time.GetTicksMsec() % 1000 / 1000.0 * Mathf.Tau);
            c.DrawArc(at, 6 * s, start, start + Mathf.Pi * 1.4f, 24, spareColour, 2.2f * s, true);
            return;
        }
        string label = Cached(ref _sparesText, spares, "+");
        float labelX = right ? edge - spareFont.Width(label) - 14 * s : x + 14 * s;
        var mark = new Vector2(right ? edge - 6 * s : x + 6 * s, line - spareFont.Ascent * 0.38f);
        c.DrawRect(new Rect2(mark - new Vector2(4, 5.5f) * s, new Vector2(8, 11) * s), shadow);
        c.DrawRect(new Rect2(mark - new Vector2(3, 4.5f) * s, new Vector2(6, 9) * s), spareColour);
        c.DrawString(spareFont.Font, new Vector2(labelX, line) + Vector2.One * s, label, HorizontalAlignment.Left, -1, spareFont.Size, shadow);
        c.DrawString(spareFont.Font, new Vector2(labelX, line), label, HorizontalAlignment.Left, -1, spareFont.Size, spareColour);
        if (!reloadable) return;
        // The key to press, after the spares (before them on the mirrored side).
        const string key = "R";
        float keyX = right ? labelX - spareFont.Width(key) - 8 * s : labelX + spareFont.Width(label) + 8 * s;
        var keyColour = new Color(1, 1, 1, alpha * (0.4f + 0.6f * pulse));
        c.DrawString(spareFont.Font, new Vector2(keyX, line) + Vector2.One * s, key, HorizontalAlignment.Left, -1, spareFont.Size, shadow);
        c.DrawString(spareFont.Font, new Vector2(keyX, line), key, HorizontalAlignment.Left, -1, spareFont.Size, keyColour);
    }

    private (int Value, string Text) _roundsText = (int.MinValue, ""), _maxText = (int.MinValue, ""), _sparesText = (int.MinValue, "");

    /// <summary>A number's text, rebuilt only when it changes (no string per frame).</summary>
    private static string Cached(ref (int Value, string Text) cache, int value, string prefix)
    {
        if (cache.Value != value) cache = (value, prefix + value);
        return cache.Text;
    }

    private static void DrawInfinity(CanvasItem c, Vector2 centre, float radius, Color colour, float s)
    {
        var points = InfinityPoints;
        for (int i = 0; i < points.Length; i++)
        {
            float t = i / 48f * Mathf.Tau;
            float d = 1 + Mathf.Sin(t) * Mathf.Sin(t);
            points[i] = centre + new Vector2(radius * Mathf.Cos(t) / d, radius * Mathf.Sin(t) * Mathf.Cos(t) / d);
        }
        c.DrawPolyline(points, colour, 3.2f * s, true);
    }

    private static readonly Vector2[] InfinityPoints = new Vector2[49];

    private static bool InfiniteMagazine(Weapon weapon) => weapon.Class.Data.MaxShots >= InfiniteShots;

    // ---- health dial ----

    private void DrawHealthDial(CanvasItem c, HudFrame f, Fighter player)
    {
        Begin(c, HealthCentre);
        Background(c);
        int tick = f.World.Tick;
        // Tracks and slot outlines.
        Sector(c, HudDial.HealthInner, HudDial.HealthOuter, HudDial.Health(1), HealthTrack);
        Sector(c, HudDial.HealthInner, HudDial.OverhealthOuter, HudDial.Overhealth(2), HealthTrack with { A = 0.4f });
        OutlineSector(c, HudDial.HealthInner, HudDial.HealthOuter, HudDial.Health(1));
        OutlineSector(c, HudDial.HealthInner, HudDial.OverhealthOuter, HudDial.Overhealth(2));
        foreach (var segment in HudDial.HypoSegments) OutlineSector(c, HudDial.PowerInner, HudDial.PowerOuter, segment);
        OutlineSector(c, HudDial.PowerInner, HudDial.PowerOuter, HudDial.Shield);
        OutlineSector(c, HudDial.PowerInner, HudDial.PowerOuter, HudDial.Invisibility);
        c.DrawArc(Vector2.Zero, HudDial.HitOuter, 0, Mathf.Tau, 64, Outline, 1.2f, true);

        // Health: the shadows under, the arc in the ramp's colour, over-health from 12 o'clock.
        var ramp = f.Ui.Health;
        float value = _health.Value;
        float healthFlash = Flash(f, "health") * HudDial.LowHealthAlpha(Math.Min(value, 1), tick);
        if (_health.Shadow > value)
        {
            var (main, over) = HudDial.Between(value, _health.Shadow);
            var shade = Argb(ramp.ColourAt(_health.Shadow)) with { A = 127 / 255f };
            Arcs(c, main, over, shade);
        }
        if (_health.Fore > value)
        {
            var (main, over) = HudDial.Between(value, _health.Fore);
            Arcs(c, main, over, Argb(ramp.ColourAt(_health.Fore)) with { A = 80 / 255f });
        }
        var colour = Argb(ramp.ColourAt(value)) with { A = healthFlash };
        Arcs(c, HudDial.Health(value), HudDial.Overhealth(value), colour);
        // Segment notches over the health arcs, as the original ring art has.
        for (int a = 0; a < 270; a += 15)
        {
            var d = Vector2.FromAngle(Mathf.DegToRad(HudDial.HealthStart - a));
            c.DrawLine(d * HudDial.HealthInner, d * HudDial.HealthOuter, new Color(0, 0, 0, 0.35f), 1, true);
        }

        // Hypos (a seventh carried shows as +1), the hit quadrants.
        float hypoFlash = Flash(f, "hypo");
        int hypos = player.Inventory.Hypos;
        for (int i = 0; i < Math.Min(HudDial.HypoMarks, hypos); i++)
            Sector(c, HudDial.PowerInner + 1, HudDial.PowerOuter - 1, Inset(HudDial.HypoSegments[i], 1), Hypo with { A = hypoFlash });
        // The force shield (and what it just lost) and the phase cloak, on the outer ring.
        float shieldFlash = Flash(f, "shield"), invisFlash = Flash(f, "invis");
        if (_shield.Shadow > _shield.Value)
            Sector(c, HudDial.PowerInner + 1, HudDial.PowerOuter - 1, new ArcSpan(HudDial.ShieldArc(_shield.Value).End, HudDial.ShieldArc(_shield.Shadow).End),
                ShieldColour with { A = 127 / 255f * shieldFlash });
        if (_shield.Value > 0)
            Sector(c, HudDial.PowerInner + 1, HudDial.PowerOuter - 1, HudDial.ShieldArc(_shield.Value), ShieldColour with { A = shieldFlash });
        if (player.Inventory.Cloaks > 0)
            Sector(c, HudDial.PowerInner + 1, HudDial.PowerOuter - 1, HudDial.InvisibilityArc(player.Inventory.Cloaks / (float)Inventory.FullCloak),
                InvisColour with { A = invisFlash });
        float damageFlash = Flash(f, "damage");
        for (int q = 0; q < 4; q++)
        {
            int a = HudDial.HitAlpha(tick - _hitAt[q]);
            if (_hitAt[q] != int.MinValue && a > 0)
                Sector(c, HudDial.HitInner, HudDial.HitOuter, Inset(HudDial.HitQuadrants[q], 2), Hit with { A = a / 255f * damageFlash });
        }

        c.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        float s = Scale;
        var font = UiSkin.Hud.Get(7, true, s);
        if (hypos > HudDial.HypoMarks)
        {
            var at = HealthCentre + Vector2.FromAngle(Mathf.DegToRad(135)) * (HudDial.PowerOuter + 7) * s;
            c.DrawString(font.Font, at + new Vector2(-font.Width("+1") / 2, font.Ascent / 2), $"+{hypos - HudDial.HypoMarks}",
                HorizontalAlignment.Left, -1, font.Size, Hypo with { A = hypoFlash });
        }

        // The centre: the LSI (dimmed while a timer runs) and the countdown.
        int? left = f.World.Flow.TimerTicksLeft;
        if (player.Inventory.Lsi)
        {
            var lsi = UiSkin.Hud.Get(10, true, s);
            float a = (left is null ? 1 : 1 / 3f) * Flash(f, "lsi");
            c.DrawString(lsi.Font, HealthCentre + new Vector2(-lsi.Width("LSI") / 2, lsi.Ascent / 2 - (left is null ? 0 : 8 * s)), "LSI",
                HorizontalAlignment.Left, -1, lsi.Size, new Color(0.6f, 0.9f, 1f, a));
        }
        if (left is { } ticks && HudDial.TimerShown(ticks, tick))
        {
            string timer = HudDial.Timer(ticks);
            var timerFont = UiSkin.Hud.Get(9, true, s);
            var at = HealthCentre + new Vector2(-timerFont.Width(timer) / 2, timerFont.Ascent / 2 - 1 * s);
            var timerColour = ticks <= LevelFlow.CriticalTimerTicks ? new Color(1f, 0.35f, 0.25f) : Colors.White;
            c.DrawString(timerFont.Font, at + new Vector2(1, 1) * s / 1.35f, timer, HorizontalAlignment.Left, -1, timerFont.Size, new Color(0, 0, 0, 0.7f));
            c.DrawString(timerFont.Font, at, timer, HorizontalAlignment.Left, -1, timerFont.Size, timerColour);
        }
    }

    private void Arcs(CanvasItem c, ArcSpan main, ArcSpan over, Color colour)
    {
        if (!main.Empty) Sector(c, HudDial.HealthInner, HudDial.HealthOuter, main, colour);
        if (!over.Empty) Sector(c, HudDial.HealthInner, HudDial.OverhealthOuter, over, colour);
    }

    // ---- help ----

    /// <summary>The help picture's top-left for a dial and whether it is drawn mirrored (a dial on the other side than the original's).</summary>
    private (Vector2 Origin, bool Mirrored) HelpOrigin(HudFrame f, bool weaponSide)
    {
        var centre = weaponSide ? WeaponCentre : HealthCentre;
        var (ox, oy) = weaponSide ? f.Ui.Help.LeftOffset : f.Ui.Help.RightOffset;
        bool mirrored = f.Settings.HudMirror;
        float half = HudDial.Size / 2 * Scale;
        var topLeft = centre - new Vector2(half, half);
        if (!mirrored) return (topLeft + new Vector2(ox, oy) * Scale, false);
        // Mirrored about the dial's vertical centre line (the picture's left edge goes where its right edge was).
        return (new Vector2(centre.X - half - ox * Scale, topLeft.Y + oy * Scale), true);
    }

    private (HudHelp? Help, System.Text.Encoding? Encoding, string[] Texts) _helpTexts = (null, null, Array.Empty<string>());

    /// <summary>The help labels decoded once per help layout and code page.</summary>
    private string[] HelpTexts(HudFrame f)
    {
        var help = f.Ui.Help;
        var encoding = f.World.Data.Text.Encoding;
        if (!ReferenceEquals(_helpTexts.Help, help) || !Equals(_helpTexts.Encoding, encoding))
            _helpTexts = (help, encoding, help.Labels.Select(l => l.TextOf(encoding)).ToArray());
        return _helpTexts.Texts;
    }

    private void DrawHelpLabels(CanvasItem c, HudFrame f)
    {
        var help = f.Ui.Help;
        // The labels' size follows the HUD text (never smaller than the dials' scale), their places the help pictures.
        var font = UiSkin.Hud.Get(7, false, Mathf.Max(Scale, HudLayer.TextScaleOf(f.Size.Y)));
        for (int i = 0; i < help.Labels.Count; i++)
        {
            bool weaponSide = i < help.LeftCount;
            var label = help.Labels[i];
            string text = HelpTexts(f)[i];
            var (origin, mirrored) = HelpOrigin(f, weaponSide);
            float lx = mirrored ? HudDial.Size - label.X : label.X;
            bool alignLeft = weaponSide != mirrored;
            var at = origin + new Vector2(lx, label.Y) * Scale;
            float x = alignLeft ? at.X : at.X - font.Width(text);
            var pos = new Vector2(x, at.Y + font.Ascent / 2 - 1);
            c.DrawString(font.Font, pos + Vector2.One, text, HorizontalAlignment.Left, -1, font.Size, HelpShadow);
            c.DrawString(font.Font, pos, text, HorizontalAlignment.Left, -1, font.Size, HelpText);
        }
    }

    // ---- drawing helpers (reference units around the dial's centre) ----

    private void Begin(CanvasItem c, Vector2 centre) => c.DrawSetTransform(centre, 0, new Vector2(Scale, Scale));

    private static void Background(CanvasItem c)
    {
        c.DrawCircle(Vector2.Zero, HudDial.Size / 2, Backing);
        c.DrawCircle(Vector2.Zero, HudDial.RoundsInner, Disc);
        c.DrawArc(Vector2.Zero, HudDial.RoundsInner, 0, Mathf.Tau, 72, Outline, 1.2f, true);
    }

    private float Flash(HudFrame f, string element) =>
        f.World.Text.UiFlashing.GetValueOrDefault(element) ? HudDial.FlashAlpha(f.World.Tick) : 1;

    private static ArcSpan Inset(ArcSpan arc, float degrees)
    {
        float sign = Math.Sign(arc.Sweep);
        return new ArcSpan(arc.Start + sign * degrees / 2, arc.End - sign * degrees / 2);
    }

    /// <summary>
    /// A filled annular sector from <paramref name="inner"/> to <paramref name="outer"/>, optionally textured with the
    /// original's mapping (one texel per reference pixel around the 128-texel texture's centre).
    /// </summary>
    public static void Sector(CanvasItem c, float inner, float outer, ArcSpan arc, Color colour, Texture2D? texture = null)
    {
        int segments = Math.Max(2, (int)MathF.Ceiling(MathF.Abs(arc.Sweep) / 3));
        int n = segments + 1;
        var (points, colours, uvs, indices) = SectorBuffers(segments);
        float size = texture is null ? HudDial.Size : texture.GetWidth();
        for (int i = 0; i < n; i++)
        {
            float t = Mathf.DegToRad(arc.Start + arc.Sweep * i / segments);
            var d = new Vector2(Mathf.Cos(t), Mathf.Sin(t));
            points[2 * i] = d * outer;
            points[2 * i + 1] = d * inner;
            uvs[2 * i] = new Vector2(0.5f, 0.5f) + d * outer / HudDial.Size * (HudDial.Size / size);
            uvs[2 * i + 1] = new Vector2(0.5f, 0.5f) + d * inner / HudDial.Size * (HudDial.Size / size);
            colours[2 * i] = colours[2 * i + 1] = colour;
        }
        RenderingServer.CanvasItemAddTriangleArray(c.GetCanvasItem(), indices, points, colours, uvs, null, null,
            texture?.GetRid() ?? default);
    }

    private static readonly Dictionary<int, (Vector2[] Points, Color[] Colours, Vector2[] Uvs, int[] Indices)> Sectors = new();
    private static readonly Dictionary<int, Vector2[]> Outlines = new();

    /// <summary>The vertex buffers of a sector of <paramref name="segments"/> segments, reused frame to frame (the indices never change).</summary>
    private static (Vector2[] Points, Color[] Colours, Vector2[] Uvs, int[] Indices) SectorBuffers(int segments)
    {
        if (Sectors.TryGetValue(segments, out var buffers)) return buffers;
        int n = segments + 1;
        var indices = new int[segments * 6];
        for (int i = 0; i < segments; i++)
        {
            int o = 2 * i;
            indices[6 * i] = o;
            indices[6 * i + 1] = o + 1;
            indices[6 * i + 2] = o + 2;
            indices[6 * i + 3] = o + 1;
            indices[6 * i + 4] = o + 3;
            indices[6 * i + 5] = o + 2;
        }
        return Sectors[segments] = (new Vector2[2 * n], new Color[2 * n], new Vector2[2 * n], indices);
    }

    private static void OutlineSector(CanvasItem c, float inner, float outer, ArcSpan arc)
    {
        int segments = Math.Max(2, (int)MathF.Ceiling(MathF.Abs(arc.Sweep) / 4));
        if (!Outlines.TryGetValue(segments, out var points)) Outlines[segments] = points = new Vector2[2 * (segments + 1) + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = Mathf.DegToRad(arc.Start + arc.Sweep * i / segments);
            points[i] = Vector2.FromAngle(t) * outer;
            points[2 * (segments + 1) - 1 - i] = Vector2.FromAngle(t) * inner;
        }
        points[^1] = points[0];
        c.DrawPolyline(points, Outline, 1.2f, true);
    }

    public static Color Argb(uint argb) => new(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, (argb >> 24) / 255f);
}

/// <summary>What the HUD draws from on one frame.</summary>
public sealed class HudFrame
{
    public required LevelWorld World { get; init; }
    public required Fighter? Player { get; init; }
    public required Camera3D? Camera { get; init; }

    /// <summary>The physics space the level's bodies are in (the HUD's occlusion rays), or null: the camera's scene's.</summary>
    public PhysicsDirectSpaceState3D? Space { get; init; }
    public required Vector2 Size { get; init; }
    public required Settings Settings { get; init; }
    public required InterfaceData Ui { get; init; }
    public required Func<OniTexture?, Texture2D?> Upload { get; init; }

    /// <summary>Her distance to the target when it was set (the compass's d₀).</summary>
    public float TargetSetDistance { get; init; }

    public Texture2D? UploadArt(string name) => Upload(Ui.ArtOf(name));

    /// <summary>
    /// The bearing (degrees, positive to the right) of a point relative to the camera's heading on the ground, from the
    /// player; null without a camera.
    /// </summary>
    public float? Bearing(System.Numerics.Vector3 point)
    {
        if (Camera is null || Player is null) return null;
        var from = OniSpace.ToEngine(Player.Position);
        var to = OniSpace.ToEngine(point);
        var d = new Vector3(to.X - from.X, 0, to.Z - from.Z);
        if (d.LengthSquared() < 1e-8f) return 0;
        var basis = Camera.GlobalBasis;
        var right = new Vector3(basis.X.X, 0, basis.X.Z);
        var forward = new Vector3(-basis.Z.X, 0, -basis.Z.Z);
        return Mathf.RadToDeg(Mathf.Atan2(d.Dot(right), d.Dot(forward)));
    }

    public float? CompassBearing(System.Numerics.Vector3 target) => Bearing(target);
}
