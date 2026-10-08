namespace IczpNet.AbpCommons.Imaging;

/// <summary>Encoding settings and per-operation image allocation limits.</summary>
public class MagickImageOptions
{
    public uint JpegQuality { get; set; } = 75;
    public uint WebpQuality { get; set; } = 75;
    public uint PngCompressionLevel { get; set; } = 9;
    public int MaxInputBytes { get; set; } = 32 * 1024 * 1024;
    public ulong MaxDecodedPixels { get; set; } = 40_000_000;
    public int MaxFrames { get; set; } = 128;
}
