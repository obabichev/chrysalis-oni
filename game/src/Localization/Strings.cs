using System;
using Godot;

namespace OniNextgen.Game.Localization;

/// <summary>
/// The loaded string table (<c>res://text/strings.tsv</c>, read through Godot's FileAccess, so it is found in the
/// project folder and inside an exported .pck alike; the packaging task's export filter must include <c>text/*.tsv</c>) and the current language (the ruling "Language default": the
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
        _table = StringTable.Load(() =>
        {
            string text = FileAccess.GetFileAsString(TablePath);
            return FileAccess.GetOpenError() == Error.Ok ? text : null;
        }, TablePath, w => GD.PushWarning(w));
        Current = StringTable.ParseSetting(languageSetting ?? "") ?? StringTable.DefaultFor(OS.GetLocaleLanguage());
        GD.Print($"strings: {_table.Keys.Count} keys, language {Current}");
    }
}
