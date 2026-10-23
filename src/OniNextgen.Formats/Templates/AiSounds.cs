namespace OniNextgen.Formats.Templates;

/// <summary>
/// What an AI noise means to the AI that hears it (ai.md §2.2), in stored order: impact-effect sound records and door
/// classes keep these values. OniSplit calls the last one <c>Gunfire</c>.
/// </summary>
public enum AiSoundType
{
    Unimportant, Interesting, Danger, Melee, Gunshot,
}

/// <summary>An AI noise as the data defines it: its type and its radius in units (the distance acuity 1 hears it at).</summary>
public readonly record struct AiSoundSpec(AiSoundType Type, float Radius);

/// <summary>
/// Which AI noises pass a door class while the door is not open (DOOR 0x18, stored values; level-objects.md §2.2):
/// all, "shouting" (danger, melee and gunshot noises), gunshots only, or none [L].
/// </summary>
public enum DoorSoundAllow
{
    All, Shouting, Gunfire, None,
}
