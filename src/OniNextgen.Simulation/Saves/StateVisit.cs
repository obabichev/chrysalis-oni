using System.Numerics;
using System.Runtime.CompilerServices;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>Composite values, built on the visitor's primitives, so the three visitors cannot disagree about them.</summary>
public static partial class StateVisit
{
    public static Vector2 Vec2(this IScriptStateVisitor v, Vector2 value)
    {
        float x = v.Float(value.X);
        return new Vector2(x, v.Float(value.Y));
    }

    public static Vector3 Vec3(this IScriptStateVisitor v, Vector3 value)
    {
        float x = v.Float(value.X), y = v.Float(value.Y);
        return new Vector3(x, y, v.Float(value.Z));
    }

    public static Quaternion Quat(this IScriptStateVisitor v, Quaternion value)
    {
        float x = v.Float(value.X), y = v.Float(value.Y), z = v.Float(value.Z);
        return new Quaternion(x, y, z, v.Float(value.W));
    }

    public static Matrix4x4 Mat4(this IScriptStateVisitor v, Matrix4x4 m)
    {
        var r = new Matrix4x4();
        r.M11 = v.Float(m.M11); r.M12 = v.Float(m.M12); r.M13 = v.Float(m.M13); r.M14 = v.Float(m.M14);
        r.M21 = v.Float(m.M21); r.M22 = v.Float(m.M22); r.M23 = v.Float(m.M23); r.M24 = v.Float(m.M24);
        r.M31 = v.Float(m.M31); r.M32 = v.Float(m.M32); r.M33 = v.Float(m.M33); r.M34 = v.Float(m.M34);
        r.M41 = v.Float(m.M41); r.M42 = v.Float(m.M42); r.M43 = v.Float(m.M43); r.M44 = v.Float(m.M44);
        return r;
    }

    /// <summary>Any enum of up to 32 bits.</summary>
    public static T Enum<T>(this IScriptStateVisitor v, T value) where T : struct, Enum
    {
        int raw = Unsafe.SizeOf<T>() switch
        {
            1 => Unsafe.As<T, byte>(ref value),
            2 => Unsafe.As<T, ushort>(ref value),
            4 => Unsafe.As<T, int>(ref value),
            _ => throw new NotSupportedException($"{typeof(T).Name} is wider than 32 bits"),
        };
        raw = v.Int(raw);
        switch (Unsafe.SizeOf<T>())
        {
            case 1:
                byte b = (byte)raw;
                return Unsafe.As<byte, T>(ref b);
            case 2:
                ushort s = (ushort)raw;
                return Unsafe.As<ushort, T>(ref s);
            default:
                return Unsafe.As<int, T>(ref raw);
        }
    }

    /// <summary>A nullable value through its codec: a presence flag, then the value. The codec gets <c>default</c> in the reader.</summary>
    public static T? Opt<T>(this IStateVisitor v, T? value, Func<IStateVisitor, T, T> item) where T : struct =>
        v.Bool(value.HasValue) ? item(v, value.GetValueOrDefault()) : null;

    public static int? OptInt(this IScriptStateVisitor v, int? value) => v.Bool(value.HasValue) ? v.Int(value.GetValueOrDefault()) : null;
    public static float? OptFloat(this IScriptStateVisitor v, float? value) => v.Bool(value.HasValue) ? v.Float(value.GetValueOrDefault()) : null;
    public static Vector2? OptVec2(this IScriptStateVisitor v, Vector2? value) => v.Bool(value.HasValue) ? v.Vec2(value.GetValueOrDefault()) : null;
    public static Vector3? OptVec3(this IScriptStateVisitor v, Vector3? value) => v.Bool(value.HasValue) ? v.Vec3(value.GetValueOrDefault()) : null;
    public static T? OptEnum<T>(this IScriptStateVisitor v, T? value) where T : struct, Enum => v.Bool(value.HasValue) ? v.Enum(value.GetValueOrDefault()) : null;

    /// <summary>A nullable object through its codec. In the reader the codec gets null and makes it.</summary>
    public static T? Ref<T>(this IStateVisitor v, T? value, Func<IStateVisitor, T?, T> item) where T : class
    {
        if (!v.Bool(value is not null)) return null;
        var made = item(v, v.Loading ? default : value);
        // Writing and hashing hand back the object itself: a record's codec makes an equal copy, and a capture must not swap what the world holds (Task 12).
        return v.Loading ? made : value;
    }

    /// <summary>A list in its order: the reader clears it and adds. The item codec gets <c>default</c> in the reader.</summary>
    public static void List<T>(this IStateVisitor v, List<T> list, Func<IStateVisitor, T, T> item)
    {
        int count = v.Count(list.Count);
        if (v.Loading) list.Clear();
        for (int i = 0; i < count; i++)
        {
            var value = item(v, v.Loading ? default! : list[i]);
            if (v.Loading) list.Add(value);
        }
    }

    public static void Queue<T>(this IStateVisitor v, Queue<T> queue, Func<IStateVisitor, T, T> item)
    {
        int count = v.Count(queue.Count);
        if (v.Loading)
        {
            queue.Clear();
            for (int i = 0; i < count; i++) queue.Enqueue(item(v, default!));
            return;
        }
        foreach (var value in queue) item(v, value);
    }

    /// <summary>
    /// A dictionary in the canonical order <paramref name="order"/> (plan, "Canonical dictionary order"): the bytes do not
    /// depend on its history. The reader clears it and adds in that order.
    /// </summary>
    public static void Map<K, V>(this IStateVisitor v, IDictionary<K, V> map, Func<IStateVisitor, K, K> key, Func<IStateVisitor, V, V> value, IComparer<K> order)
        where K : notnull
    {
        int count = v.Count(map.Count);
        if (v.Loading)
        {
            map.Clear();
            for (int i = 0; i < count; i++)
            {
                var k = key(v, default!);
                map[k] = value(v, default!);
            }
            return;
        }
        foreach (var (k, val) in map.OrderBy(e => e.Key, order))
        {
            key(v, k);
            value(v, val);
        }
    }

    /// <summary>A set in the canonical order, as <see cref="Map"/>.</summary>
    public static void Set<T>(this IStateVisitor v, ISet<T> set, Func<IStateVisitor, T, T> item, IComparer<T> order)
    {
        int count = v.Count(set.Count);
        if (v.Loading)
        {
            set.Clear();
            for (int i = 0; i < count; i++) set.Add(item(v, default!));
            return;
        }
        foreach (var value in set.OrderBy(x => x, order)) item(v, value);
    }

    /// <summary>An array whose length the constructor fixed: the reader refuses another length.</summary>
    public static void Floats(this IScriptStateVisitor v, float[] values)
    {
        v.Length(values.Length);
        for (int i = 0; i < values.Length; i++) values[i] = v.Float(values[i]);
    }

    public static void UInts(this IScriptStateVisitor v, uint[] values)
    {
        v.Length(values.Length);
        for (int i = 0; i < values.Length; i++) values[i] = v.UInt(values[i]);
    }

    public static void Ints(this IScriptStateVisitor v, int[] values)
    {
        v.Length(values.Length);
        for (int i = 0; i < values.Length; i++) values[i] = v.Int(values[i]);
    }

    public static void Bools(this IScriptStateVisitor v, bool[] values)
    {
        v.Length(values.Length);
        for (int i = 0; i < values.Length; i++) values[i] = v.Bool(values[i]);
    }

    private static void Length(this IScriptStateVisitor v, int length)
    {
        int stored = v.Count(length);
        if (stored != length) throw new SnapshotException($"an array of {stored} for one of {length}");
    }

    public static PieceKey Piece(this IScriptStateVisitor v, PieceKey key)
    {
        var kind = v.Enum(key.Kind);
        return new PieceKey(kind, v.Int(key.Id));
    }

    // ---- Static data by name or place. A name the level lacks refuses the snapshot. ----

    public static ParticleClass ParticleClass(this IStateVisitor v, ParticleClass? c)
    {
        string name = v.Str(c?.Name) ?? "";
        return c ?? v.Tables.World.Combat.Particles.Library.Find(name) ?? throw new SnapshotException($"no particle class '{name}'");
    }

    public static WeaponClass WeaponClass(this IStateVisitor v, WeaponClass? c)
    {
        string name = v.Str(c?.Name) ?? "";
        return c ?? v.Tables.World.Data.Armory.Find(name) ?? throw new SnapshotException($"no weapon class '{name}'");
    }

    public static DoorState? Door(this IStateVisitor v, DoorState? door)
    {
        var all = v.Tables.World.Doors.All;
        int at = v.Int(door is null ? -1 : v.Tables.PlaceOf(all, door));
        return InRange(at, all.Count, "door") ? all[at] : null;
    }

    public static ConsoleState? Console(this IStateVisitor v, ConsoleState? console)
    {
        var all = v.Tables.World.Consoles.All;
        int at = v.Int(console is null ? -1 : v.Tables.PlaceOf(all, console));
        return InRange(at, all.Count, "console") ? all[at] : null;
    }

    /// <summary>False for -1 (none); a place the level's list lacks refuses the snapshot.</summary>
    internal static bool InRange(int at, int count, string what) =>
        at < 0 ? (at == -1 ? false : throw new SnapshotException($"no {what} {at}")) : at < count ? true : throw new SnapshotException($"no {what} {at}");
}

/// <summary>The canonical orders of keys: by the id they already have, never by reference or hash.</summary>
public static class StateOrder
{
    public static readonly IComparer<Fighter> Fighters = Comparer<Fighter>.Create((a, b) => a.Id.CompareTo(b.Id));
    public static readonly IComparer<WorldItem> Items = Comparer<WorldItem>.Create((a, b) => a.Id.CompareTo(b.Id));
    public static readonly IComparer<ScriptCharacter> Characters = Comparer<ScriptCharacter>.Create((a, b) => a.Index.CompareTo(b.Index));
    public static readonly IComparer<int> Ints = Comparer<int>.Default;
    public static readonly IComparer<string> Strings = StringComparer.Ordinal;
    public static readonly IComparer<PieceKey> Pieces = Comparer<PieceKey>.Create((a, b) =>
        a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Id.CompareTo(b.Id));
}
