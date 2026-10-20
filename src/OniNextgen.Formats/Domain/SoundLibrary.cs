using System.Collections.Concurrent;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>A decoded sample: interleaved 16-bit PCM at the stored rate (never resampled).</summary>
public sealed record SoundSample(string Name, int Channels, int SampleRate, int DurationTicks, short[] Pcm)
{
    public int Frames => Pcm.Length / Channels;
}

/// <summary>
/// The sound records and samples one level can play (R-SndIndex, R-SndDecode, R-SndMissing; docs/formats/sound.md §1–§3).
/// Records are found by name ignoring case, with spaces read as underscores; the three kinds have separate names.
/// Samples decode lazily on first use and stay cached for the level; nothing is written to disk. Missing names and
/// undecodable samples are warnings (once per name), never exceptions. Owns the level file it reads samples from
/// (level0 belongs to <see cref="GameData"/>).
/// </summary>
public sealed class SoundLibrary : IDisposable
{
    /// <summary>A dialogue line's length when its sample is unknown (sound.md §6.5).</summary>
    public const int DefaultDialogueTicks = 120;

    private readonly Dictionary<string, AmbientSound> _ambients;
    private readonly Dictionary<string, SoundGroup> _groups;
    private readonly Dictionary<string, ImpulseSound> _impulses;
    private readonly Dictionary<string, (InstanceRef Instance, SnddRecord Header)> _samples;
    private readonly ConcurrentDictionary<string, Lazy<SoundSample?>> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _warned = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _warnings = new();
    private readonly IDisposable? _owned;

    internal SoundLibrary(IEnumerable<SoundRecord> records, IEnumerable<(InstanceRef Instance, SnddRecord Header)> samples,
        IEnumerable<string> warnings, IDisposable? owned)
    {
        _ambients = new(StringComparer.Ordinal);
        _groups = new(StringComparer.Ordinal);
        _impulses = new(StringComparer.Ordinal);
        foreach (var r in records)
        {
            switch (r)
            {
                case AmbientSound a: _ambients[Key(a.Name)] = a; break;
                case SoundGroup g: _groups[Key(g.Name)] = g; break;
                case ImpulseSound i: _impulses[Key(i.Name)] = i; break;
            }
        }
        _samples = new(StringComparer.OrdinalIgnoreCase);
        foreach (var s in samples) _samples.TryAdd(s.Header.Name, s);
        foreach (var w in warnings) _warnings.Enqueue(w);
        _owned = owned;
    }

    public static SoundLibrary Empty { get; } = new(Array.Empty<SoundRecord>(),
        Array.Empty<(InstanceRef, SnddRecord)>(), Array.Empty<string>(), null);

    public int AmbientCount => _ambients.Count;
    public int GroupCount => _groups.Count;
    public int ImpulseCount => _impulses.Count;
    public int SampleCount => _samples.Count;

    /// <summary>Load problems and missing names, in the order they were met.</summary>
    public IReadOnlyList<string> Warnings => _warnings.ToArray();

    /// <summary>The lookup key of a record name: lower case, spaces → underscores.</summary>
    public static string Key(string name) => name.Replace(' ', '_').ToLowerInvariant();

    public AmbientSound? Ambient(string name) => _ambients.GetValueOrDefault(Key(name));
    public SoundGroup? Group(string name) => _groups.GetValueOrDefault(Key(name));
    public ImpulseSound? Impulse(string name) => _impulses.GetValueOrDefault(Key(name));

    public SnddRecord? SampleInfo(string sample) => _samples.TryGetValue(sample, out var s) ? s.Header : null;
    public bool HasSample(string sample) => _samples.ContainsKey(sample);

    /// <summary>The decoded sample, decoded on first use (thread-safe); null with a warning when missing or undecodable.</summary>
    public SoundSample? Sample(string sample) =>
        _cache.GetOrAdd(sample, name => new Lazy<SoundSample?>(() => Decode(name), LazyThreadSafetyMode.ExecutionAndPublication)).Value;

    /// <summary>The sample's stored (encoded) bytes; null when it is missing. For oracles and diagnostics.</summary>
    public byte[]? SampleBytes(string sample) =>
        _samples.TryGetValue(sample, out var s) ? Sndd.ReadData(s.Instance, s.Header) : null;

    /// <summary>Decodes the given samples now (in parallel), so that playing them later costs nothing.</summary>
    public void Preload(IEnumerable<string> samples) =>
        Parallel.ForEach(samples.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), s => Sample(s));

    /// <summary>
    /// A dialogue line's length in ticks: the stored duration of the first permutation of the ambient's base track 1
    /// (sound.md §6.5); <see cref="DefaultDialogueTicks"/> when any link is missing.
    /// </summary>
    public int DialogueTicks(string ambient)
    {
        if (Ambient(ambient)?.Base1 is not { } base1 || Group(base1) is not { Permutations.Count: > 0 } group) return DefaultDialogueTicks;
        return SampleInfo(group.Permutations[0].Sample)?.DurationTicks ?? DefaultDialogueTicks;
    }

    /// <summary>
    /// Every sample name the given ambients and impulses can reach (their groups' permutations, alternate impulses
    /// included), distinct, in first-reached order. Names without a sample are included (check <see cref="HasSample"/>);
    /// missing records are warnings.
    /// </summary>
    public IReadOnlyList<string> Closure(IEnumerable<string> ambients, IEnumerable<string> impulses)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenImpulses = new HashSet<string>(StringComparer.Ordinal);
        void AddGroup(string? name)
        {
            if (name is null) return;
            if (Group(name) is not { } group)
            {
                Warn($"missing sound group {name}");
                return;
            }
            foreach (var p in group.Permutations)
                if (seen.Add(p.Sample)) result.Add(p.Sample);
        }
        foreach (var name in ambients)
        {
            if (Ambient(name) is not { } a)
            {
                Warn($"missing ambient sound {name}");
                continue;
            }
            AddGroup(a.In);
            AddGroup(a.Base1);
            AddGroup(a.Base2);
            AddGroup(a.Detail);
            AddGroup(a.Out);
        }
        var pending = new Queue<string>(impulses);
        while (pending.TryDequeue(out var name))
        {
            if (!seenImpulses.Add(Key(name))) continue;
            if (Impulse(name) is not { } i)
            {
                Warn($"missing impulse sound {name}");
                continue;
            }
            AddGroup(i.Group);
            if (i.AlternateImpulse is { } alternate) pending.Enqueue(alternate);
        }
        return result;
    }

    /// <summary>Records a warning once per distinct text.</summary>
    public void Warn(string message)
    {
        if (_warned.TryAdd(message, 0)) _warnings.Enqueue(message);
    }

    private SoundSample? Decode(string name)
    {
        if (!_samples.TryGetValue(name, out var s))
        {
            Warn($"missing sample {name}");
            return null;
        }
        var h = s.Header;
        try
        {
            var data = Sndd.ReadData(s.Instance, h);
            short[] pcm = h.Format == SoundFormat.MsAdpcm
                ? MsAdpcm.Decode(data, h.Channels, h.BlockAlign, h.SamplesPerBlock, h.Coefficients)
                : h.BlockAlign == 2 * h.Channels
                    ? MsAdpcm.DecodePcm16(data)
                    : throw new OniFormatException(h.Name, $"PCM with block alignment {h.BlockAlign} is not 16-bit");
            return new SoundSample(h.Name, h.Channels, h.SampleRate, h.DurationTicks, pcm);
        }
        catch (Exception ex) when (ex is OniFormatException or ArgumentException)
        {
            Warn($"sample {name} cannot be decoded: {ex.Message}");
            return null;
        }
    }

    public void Dispose() => _owned?.Dispose();
}

public static class SoundLibraryLoader
{
    /// <summary>
    /// Indexes level0 and the level file (R-SndIndex): samples from level0 first, so level0 wins a duplicate name, and
    /// zero-length samples are skipped; records from level0 then the level, a later record of the same kind and name
    /// replacing the earlier one. Lenient unless <see cref="LoadOptions.Strict"/>: unreadable records and headers are
    /// warnings. The returned library keeps the level file open until disposed.
    /// </summary>
    public static SoundLibrary Load(GameData data, int level, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        var warnings = new List<string>();
        var levelFile = level == 0 ? null : InstanceFile.Open(data.FilePath(level));
        try
        {
            var records = new List<SoundRecord>();
            var samples = new List<(InstanceRef, SnddRecord)>();
            foreach (var file in levelFile is null ? new[] { data.Globals } : new[] { data.Globals, levelFile })
            {
                records.AddRange(Osbd.ReadAll(file, options.Strict ? null : warnings));
                foreach (var d in file.Instances)
                {
                    if (d.Tag != Sndd.Id || d.IsPlaceholder) continue;
                    var instance = new InstanceRef(file, d.Index);
                    try
                    {
                        var header = Sndd.Read(instance);
                        if (header.DataSize > 0) samples.Add((instance, header));
                    }
                    catch (OniFormatException ex) when (!options.Strict)
                    {
                        warnings.Add(ex.Message);
                    }
                }
            }
            return new SoundLibrary(records, samples, warnings, levelFile);
        }
        catch
        {
            levelFile?.Dispose();
            throw;
        }
    }
}
