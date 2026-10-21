using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>Command argument matching (docs/formats/bsl.md §4.2 and the argument oracles of §14).</summary>
public class CommandSignatureTests
{
    private const string Chr = "[ai_name:string | script_id:int]";

    private static BslValue[] Args(params object[] values) => values.Select(v => v switch
    {
        int i => BslValue.Of(i),
        float f => BslValue.Of(f),
        bool b => BslValue.Of(b),
        string s => BslValue.Of(s),
        _ => throw new ArgumentException(v.ToString()),
    }).ToArray();

    [Fact]
    public void Groups_expand_into_flat_alternatives()
    {
        var sig = CommandSignature.Parse($"{Chr} anim_name:string [num_frames:int] [interp_frames:int | ]");
        Assert.Equal(8, sig.Alternatives.Count);
        Assert.Equal(new[] { "ai_name", "anim_name", "num_frames", "interp_frames" }, sig.Alternatives[0].Select(p => p.Name));
        Assert.Equal(new[] { "script_id", "anim_name" }, sig.Alternatives[7].Select(p => p.Name));
        var legal = CommandSignature.Parse("name:string enable:int{0 | 1} [type:string{\"all\" | \"entry\" | \"inside\" | \"exit\"}]");
        Assert.Equal(new[] { BslValue.Of(0), BslValue.Of(1) }, legal.Alternatives[0][1].Legal);
        Assert.Equal(BslValue.Of("inside"), legal.Alternatives[0][2].Legal![2]);
        Assert.Single(CommandSignature.Parse("").Alternatives);
        Assert.Empty(CommandSignature.Parse("").Alternatives[0]);
        Assert.True(CommandSignature.Parse("*").IsRaw);
        Assert.Throws<FormatException>(() => CommandSignature.Parse("x:number"));
        Assert.Throws<FormatException>(() => CommandSignature.Parse("[x:int"));
    }

    [Fact]
    public void A_missing_argument_is_filled_with_its_default()
    {
        var fadeIn = CommandSignature.Parse("ticks:int").Match(Args())!;
        Assert.Equal(new[] { BslValue.Of(0) }, fadeIn.Values);
        Assert.Equal(1, fadeIn.Filled);
        var interpolate = CommandSignature.Parse("cam_name:string num_frames:int").Match(Args("X"))!;
        Assert.Equal(new[] { BslValue.Of("X"), BslValue.Of(0) }, interpolate.Values);
    }

    [Fact]
    public void A_wrong_type_matches_nothing()
    {
        Assert.Null(CommandSignature.Parse($"alarm_id:int {Chr}").Match(Args("konoko", 1)));
        Assert.Null(CommandSignature.Parse("astring:string").Match(Args(3)));
        Assert.Null(CommandSignature.Parse("n:int").Match(Args(2.5f)));
        Assert.Null(CommandSignature.Parse("n:float").Match(Args("1")));
    }

    [Fact]
    public void Extra_arguments_are_discarded()
    {
        var m = CommandSignature.Parse($"{Chr} path_name:string").Match(Args("A", "patrol_1", 1))!;
        Assert.Equal(new[] { BslValue.Of("A"), BslValue.Of("patrol_1") }, m.Values);
        Assert.Equal(1, m.Discarded);
        Assert.Equal(2, CommandSignature.Parse("").Match(Args(1, 2))!.Discarded);
    }

    [Fact]
    public void Only_bool_to_int_int_to_float_and_int_to_bool_promote()
    {
        var far = CommandSignature.Parse("plane:float").Match(Args(5000))!;
        Assert.Equal(new[] { BslValue.Of(5000f) }, far.Values);
        Assert.Equal(1, far.Promoted);
        Assert.Equal(new[] { BslValue.Of(1) }, CommandSignature.Parse("n:int").Match(Args(true))!.Values);
        Assert.Equal(new[] { BslValue.Of(false) }, CommandSignature.Parse("b:bool").Match(Args(0))!.Values);
        Assert.Null(CommandSignature.Parse("b:bool").Match(Args(0f)));
    }

    [Fact]
    public void Fewest_discarded_then_filled_then_promoted_wins()
    {
        var sig = CommandSignature.Parse($"{Chr} hit_points:int");
        Assert.Equal(1, sig.Match(Args(0, 50))!.Alternative);
        Assert.Equal(0, sig.Match(Args("dum_hit_flash", 50))!.Alternative);
        var fade = CommandSignature.Parse("[r:float | r:int] [g:float | g:int] [b:float | b:int] ticks:int");
        var black = fade.Match(Args(0, 0, 0, 120))!;
        Assert.Equal(0, black.Promoted);
        Assert.Equal(BslValue.Of(0), black.Values[0]);
        // A group without an empty alternative is required: one argument is r, the rest are filled.
        var one = fade.Match(Args(60))!;
        Assert.Equal((0, 3, 0), (one.Discarded, one.Filled, one.Promoted));
        Assert.Equal(new[] { BslValue.Of(60), BslValue.Of(0f), BslValue.Of(0f), BslValue.Of(0) }, one.Values);
        var reset = CommandSignature.Parse("[maxspeed:float] [maxFocalAccel:float]").Match(Args())!;
        Assert.Empty(reset.Values);
    }

    [Fact]
    public void Legal_values_must_match_when_given()
    {
        var sig = CommandSignature.Parse("gq_ref:int on_off:int{0 | 1}");
        Assert.NotNull(sig.Match(Args(31, 1)));
        Assert.Null(sig.Match(Args(31, 2)));
        Assert.Equal(new[] { BslValue.Of(31), BslValue.Of(0) }, sig.Match(Args(31))!.Values);
        var cam = CommandSignature.Parse("cam_spec:string{\"move\" | \"look\" | \"both\"} anim_name:string");
        Assert.NotNull(cam.Match(Args("both", "OutroCam03")));
        Assert.Null(cam.Match(Args("all", "OutroCam03")));
    }

    [Fact]
    public void A_rest_parameter_takes_every_remaining_argument_and_raw_takes_them_as_given()
    {
        var wait = CommandSignature.Parse($"{Chr} anim_type:string+");
        Assert.Equal(new[] { "0", "jump", "land" }, wait.Match(Args(0, "jump", "land"))!.Values.Select(v => v.Text));
        Assert.Equal(1, wait.Match(Args(0))!.Filled);
        var raw = CommandSignature.Raw.Match(Args("tag", 1, 2.5f))!;
        Assert.Equal(Args("tag", 1, 2.5f), raw.Values);
    }
}
