using System;
using System.IO;
using Godot;

namespace OniNextgen.Game.Localization;

/// <summary>
/// The loaded string table (<c>res://text/strings.tsv</c>, read with System.IO from the project folder, so nothing
/// depends on Godot's import step) and the current language (the ruling "Language default": the
/// <c>[text] language</c> setting, or <c>--language</c> for one run, else the OS language). Setting
/// <see cref="Current"/> to another language raises <see cref="Changed"/>; every open screen redraws with it.
/// </summary>
public static class Strings
{
    public const string TablePath = "res://text/strings.tsv";

    private static StringTable _table = StringTable.Parse("");
    private static Language _current = Language.En;

    public static Language Current
    {
        get => _current;
        set
        {
            if (_current == value) return;
            _current = value;
            Changed?.Invoke();
        }
    }

    /// <summary>Raised when <see cref="Current"/> changes.</summary>
    public static event Action? Changed;

    public static StringTable Table => _table;

    public static string Get(string key) => _table.Get(key, _current);

    public static string Format(string key, params object[] args) => _table.Format(key, _current, args);

    /// <summary>Reads the table (a missing or unreadable file leaves every text as its <c>⟦key⟧</c> marker, with a warning) and picks the language.</summary>
    public static void Load(string? languageSetting)
    {
        string path = ProjectSettings.GlobalizePath(TablePath);
        try
        {
            _table = StringTable.Parse(File.ReadAllText(path), w => GD.PushWarning(w));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"strings: {path}: {ex.Message}");
            _table = StringTable.Parse("", w => GD.PushWarning(w));
        }
        Current = StringTable.ParseSetting(languageSetting ?? "") ?? StringTable.DefaultFor(OS.GetLocaleLanguage());
        GD.Print($"strings: {_table.Keys.Count} keys, language {Current}");
    }
}
