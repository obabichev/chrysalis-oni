namespace OniNextgen.Formats.Container;

/// <summary>Links are int32 values: 0 = none, otherwise (index &lt;&lt; 8) | 1 into the same file.</summary>
public static class Link
{
    public static int Encode(int index) => (index << 8) | 1;
}
