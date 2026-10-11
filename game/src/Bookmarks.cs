using Godot;

namespace OniNextgen.Game;

/// <summary>Saved camera poses per level in user://bookmarks.cfg, for repeatable before/after screenshots.</summary>
public sealed class Bookmarks
{
    private const string FilePath = "user://bookmarks.cfg";
    private readonly ConfigFile _config = new();

    public Bookmarks() => _config.Load(FilePath);

    public void Store(string level, int slot, Vector3 position, float yaw, float pitch)
    {
        _config.SetValue(level, $"slot{slot}", new Godot.Collections.Array { position, yaw, pitch });
        _config.Save(FilePath);
    }

    public bool TryGet(string level, int slot, out Vector3 position, out float yaw, out float pitch)
    {
        position = Vector3.Zero;
        yaw = pitch = 0;
        if (!_config.HasSectionKey(level, $"slot{slot}")) return false;
        var values = _config.GetValue(level, $"slot{slot}").AsGodotArray();
        position = values[0].AsVector3();
        yaw = values[1].AsSingle();
        pitch = values[2].AsSingle();
        return true;
    }
}
