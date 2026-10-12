namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Names that resolve nowhere in the shipped data (spec §8.2, docs/formats/characters.md and animations.md). Real-data
/// tests accept exactly these as unresolved and nothing else.
/// </summary>
public static class ExpectedMissing
{
    /// <summary>TRAM placeholders listed in character collections that exist in no file (both data sets).</summary>
    public static readonly IReadOnlySet<string> CollectionAnimations = new HashSet<string>
    {
        "TRAMKONPISrecoil_stand", "TRAMKONCOMpunch_low_thw_tgt", "TRAMKONCOMcrouch_block1", "TRAMKONCOMthrow_rev",
        "TRAMKONRIFturn_right", "TRAMKONOKOlev18_ZomStand", "TRAMKONOKOcorner_hide", "TRAMKONPIScorner_hide",
        "TRAMNINRIFturn_right",
    };

    /// <summary>Vanilla level 18: ONCCsniper_generic's collection.</summary>
    public const string VanillaSniperCollection = "TRACTanker_animations";

    /// <summary>Vanilla level 18: the class of two placements (AE renamed them CopfemA1/CopfemA2).</summary>
    public const string VanillaLevel18Class = "striker_easy_1";
}
