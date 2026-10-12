namespace OniNextgen.Formats.Templates;

/// <summary>The 19 body parts (bones) in data order; names match OniSplit's TRAMBone enum.</summary>
public enum Bone
{
    Pelvis, LeftThigh, LeftCalf, LeftFoot, RightThigh, RightCalf, RightFoot, Mid, Chest, Neck, Head,
    LeftShoulder, LeftArm, LeftWrist, LeftFist, RightShoulder, RightArm, RightWrist, RightFist,
}

/// <summary>A set of bones, bit = 1 &lt;&lt; bone index; names match OniSplit's TRAMBoneFlags.</summary>
[Flags]
public enum BoneMask : uint
{
    None = 0,
    Pelvis = 1 << 0, LeftThigh = 1 << 1, LeftCalf = 1 << 2, LeftFoot = 1 << 3, RightThigh = 1 << 4,
    RightCalf = 1 << 5, RightFoot = 1 << 6, Mid = 1 << 7, Chest = 1 << 8, Neck = 1 << 9, Head = 1 << 10,
    LeftShoulder = 1 << 11, LeftArm = 1 << 12, LeftWrist = 1 << 13, LeftFist = 1 << 14, RightShoulder = 1 << 15,
    RightArm = 1 << 16, RightWrist = 1 << 17, RightFist = 1 << 18,
    All = (1 << 19) - 1,
}

public static class Bones
{
    public const int Count = 19;

    /// <summary>Part names as OniSplit's Collada export writes them (node ids), in bone order.</summary>
    public static readonly IReadOnlyList<string> NodeNames = new[]
    {
        "pelvis", "left_thigh", "left_calf", "left_foot", "right_thigh", "right_calf", "right_foot", "mid", "chest",
        "neck", "head", "left_shoulder", "left_biceps", "left_wrist", "left_handfist", "right_shoulder",
        "right_biceps", "right_wrist", "right_handfist",
    };

    public static bool Contains(this BoneMask mask, int bone) => ((uint)mask & (1u << bone)) != 0;
}
