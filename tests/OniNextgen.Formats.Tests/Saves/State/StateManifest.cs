using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// What is NOT saved field by field, with the reason: the one list the field guard and the deep compare share (plan,
/// "What the deep compare ignores"). Edit it when the guard tells you to; every line carries why. A line naming a field or
/// type that no longer exists fails the guard, so the list cannot rot.
/// </summary>
internal static partial class StateManifest
{
    /// <summary>
    /// Guards the dictionaries below: the guard and the compare read them under the read lock, and a test that edits them
    /// (<see cref="ManifestScope"/>) holds the write lock until it has put them back, so parallel test classes never see a half-edited list.
    /// </summary>
    public static readonly ReaderWriterLockSlim Lock = new(LockRecursionPolicy.SupportsRecursion);

    /// <summary>Whole types that never change in play (level data, classes, the AST), or are made anew by the constructors. Neither walked nor checked; the compare asks for the same object.</summary>
    public static readonly Dictionary<Type, string> Static = new();

    /// <summary>Static types compared by a key, because each world makes its own copy.</summary>
    public static readonly Dictionary<Type, Func<object, object>> StaticKeys = new();

    /// <summary>"Type.Field" neither saved nor compared: derived, closure wiring, caches, presentation, debug. The value is the reason.</summary>
    public static readonly Dictionary<string, string> Ignored = new();

    /// <summary>"Type.Field" saved outside the owner's VisitState (the allocation table, a constructor argument): the guard skips it, the compare still compares it.</summary>
    public static readonly Dictionary<string, string> SavedElsewhere = new();

    /// <summary>Owners whose tasks (5–8) have not come yet: skipped by guard and compare. Empty from Task 9 on (<c>Nothing_is_pending</c>).</summary>
    public static readonly Dictionary<Type, string> PendingTypes = new();

    /// <summary>"Type.Field" of a finished owner still waiting for a later task.</summary>
    public static readonly Dictionary<string, string> PendingFields = new();

    /// <summary>Immutable records and structs written by a codec: the method (in <see cref="Type"/> and name) must read every field.</summary>
    public static readonly Dictionary<Type, (Type Holder, string Method)> Values = new();

    /// <summary>Types without a VisitState of their own, saved inside another's: the guard looks in that owner's VisitState.</summary>
    public static readonly Dictionary<Type, Type> InlinedIn = new();

    /// <summary>
    /// "Type.Field" of hash-ordered collections (Dictionary, HashSet) the code only looks things up in or removes from (it
    /// never lets their order reach the simulation or a hash). Anything else must be a SortedDictionary at run time.
    /// </summary>
    public static readonly Dictionary<string, string> LookupOnly = new();

    /// <summary>The objects whose identity means nothing (the same event in several fields comes back as copies): compared by value.</summary>
    public static readonly HashSet<Type> CopiedByValue = new();

    /// <summary>Ghosts (a reference to someone who left the world) keep only these fields (plan, "The ghost rule"); the compare looks at no others.</summary>
    public static readonly Dictionary<Type, string[]> GhostFields = new();
}
