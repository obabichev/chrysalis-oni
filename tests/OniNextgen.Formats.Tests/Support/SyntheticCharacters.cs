using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using static OniNextgen.Formats.Tests.Support.AnimationPayloads;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// A data folder with characters in both layouts.
/// level0 (AE layout): ONCCkonoko_generic → TRBSkonoko_body, TRMAkonoko (TXMPkonoko_skin, head: TXMPkonoko_head),
///   TRACkonoko_core [TRAMKONOKOidle1 (Stand), TRAMKONOKOrun (Run), TRAMKONOKOrecoil (Overlay)], body size 0.95..1.05.
/// level1 (vanilla layout): ONCCguard (local body/textures, TRAC placeholder → level0 TRACkonoko_core, size 1.7..1.8)
///   and ONCCsniper (TRAC placeholder TRACTanker_animations, which exists nowhere), plus a minimal ONLV/AKEV level.
/// With <paramref name="level1CopyOfKonoko"/> level1 also holds a distinguishable ONCCkonoko_generic (TRBSguard_body, scale 2).
/// <paramref name="level1Extras"/> may add instances to level1 (e.g. placements) before it is written.
/// <paramref name="guardAi"/> writes an ONCC AI block into ONCCguard (characters.md "AI block").
/// </summary>
public static class SyntheticCharacters
{
    public static void Write(string folder, uint headFormat = 1, Action<DatFileBuilder, RawBlob>? level1Extras = null,
        bool level1CopyOfKonoko = false, OnccAi? guardAi = null)
    {
        var raw0 = new RawBlob();
        var g = new DatFileBuilder();
        int body0 = CharacterPayloads.AddBody(g, "TRBSkonoko_body");
        int skin = g.Add("TXMP", "TXMPkonoko_skin", SyntheticLevel.TxmpPayload(1, 1, 1, raw0.Add(BitConverter.GetBytes((ushort)0x7C00))));
        int head = g.Add("TXMP", "TXMPkonoko_head", SyntheticLevel.TxmpPayload(1, 1, headFormat, raw0.Add(BitConverter.GetBytes((ushort)0x001F))));
        int trma0 = AddTextures(g, "TRMAkonoko", skin, head);
        int idle = AddTram(g, raw0, "TRAMKONOKOidle1", AnimationType.Stand);
        int run = AddTram(g, raw0, "TRAMKONOKOrun", AnimationType.Run, AnimationState.RunStart);
        int recoil = AddTram(g, raw0, "TRAMKONOKOrecoil", AnimationType.HitOverlay, AnimationState.Anything,
            AnimationState.Anything, flags: AnimationFlags.Overlay);
        int core = AddTrac(g, "TRACkonoko_core", -1, (100, idle), (100, run), (100, recoil));
        AddClass(g, "ONCCkonoko_generic", body0, trma0, core, 0.95f, 1.05f);

        var raw1 = new RawBlob();
        var l = new DatFileBuilder();
        l.Add("ONLV", "ONLVTest", new PayloadWriter().At(0x08).FixedString("Test", 64).Int32(Link.Encode(1)).ToArray());
        l.Add("AKEV", "AKEVTest", new PayloadWriter().At(0x80).ToArray());
        int body1 = CharacterPayloads.AddBody(l, "TRBSguard_body");
        int guardSkin = l.Add("TXMP", "TXMPguard_skin", SyntheticLevel.TxmpPayload(1, 1, 1, raw1.Add(BitConverter.GetBytes((ushort)0x03E0))));
        int trma1 = AddTextures(l, "TRMAguard", guardSkin, guardSkin);
        int coreHere = l.AddPlaceholder("TRAC", "TRACkonoko_core");
        int tanker = l.AddPlaceholder("TRAC", "TRACTanker_animations");
        var guard = ClassPayload(body1, trma1, coreHere, 1.7f, 1.8f);
        l.Add("ONCC", "ONCCguard", guardAi is null ? guard : AiPayloads.OnccAi(guardAi, guard));
        AddClass(l, "ONCCsniper", body1, trma1, tanker, 1, 1);
        // A second copy of konoko_generic in a level file: its own body (guard's) and body size 1.9..2.1 (scale 2).
        if (level1CopyOfKonoko) AddClass(l, "ONCCkonoko_generic", body1, trma1, coreHere, 1.9f, 2.1f);
        level1Extras?.Invoke(l, raw1);

        File.WriteAllBytes(Path.Combine(folder, "level0_Final.dat"), g.Build());
        File.WriteAllBytes(Path.Combine(folder, "level0_Final.raw"), raw0.ToArray());
        File.WriteAllBytes(Path.Combine(folder, "level1_Final.dat"), l.Build());
        File.WriteAllBytes(Path.Combine(folder, "level1_Final.raw"), raw1.ToArray());
    }

    /// <summary>A TRMA with <paramref name="skin"/> on every part except the head (part 10).</summary>
    private static int AddTextures(DatFileBuilder b, string name, int skin, int head)
    {
        var w = new PayloadWriter().At(0x1E).UInt16(19);
        for (int i = 0; i < 19; i++) w.Int32(Link.Encode(i == (int)Bone.Head ? head : skin));
        return b.Add("TRMA", name, w.At(0x80).ToArray());
    }

    public static byte[] ClassPayload(int bodySet, int textures, int collection, float minSize, float maxSize) =>
        new PayloadWriter().At(0xC3C).Int32(Link.Encode(bodySet)).Int32(Link.Encode(textures))
            .At(0xC60).Single(minSize).Single(maxSize)
            .At(0xC88).Int32(collection < 0 ? 0 : Link.Encode(collection)).Int32(0).At(0xCA0).ToArray();

    private static void AddClass(DatFileBuilder b, string name, int bodySet, int textures, int collection, float min, float max) =>
        b.Add("ONCC", name, ClassPayload(bodySet, textures, collection, min, max));
}
