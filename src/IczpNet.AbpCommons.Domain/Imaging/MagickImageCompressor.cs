using Microsoft.Extensions.Options;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Imaging;
using Volo.Abp.Threading;

namespace IczpNet.AbpCommons.Imaging;

public class MagickImageCompressor(IOptions<MagickImageOptions> options, ICancellationTokenProvider cancellationTokenProvider) : IImageCompressor
{
    public Task<ImageCompressResult<byte[]>> CompressAsync(byte[] bytes, string mimeType = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var token = cancellationTokenProvider.FallbackToProvider(cancellationToken);
        token.ThrowIfCancellationRequested();
        var format = MagickImageProcessor.DetectFormat(bytes);
        if (!MagickImageProcessor.SupportsMimeType(mimeType) || !format.HasValue)
            return Task.FromResult(new ImageCompressResult<byte[]>(bytes, ImageProcessState.Unsupported));
        using var images = MagickImageProcessor.Read(bytes, options.Value, token);
        var output = MagickImageProcessor.Encode(images, format.Value, options.Value, token);
        return Task.FromResult(output.Length < bytes.Length
            ? new ImageCompressResult<byte[]>(output, ImageProcessState.Done)
            : new ImageCompressResult<byte[]>(bytes, ImageProcessState.Canceled));
    }

    public async Task<ImageCompressResult<Stream>> CompressAsync(Stream stream, string mimeType = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var token = cancellationTokenProvider.FallbackToProvider(cancellationToken);
        token.ThrowIfCancellationRequested();
        if (!stream.CanRead || !MagickImageProcessor.SupportsMimeType(mimeType)) return new(stream, ImageProcessState.Unsupported);
        var bytes = await MagickImageProcessor.ReadBytesAsync(stream, options.Value, token);
        if (stream.CanSeek) stream.Position = 0;
        var result = await CompressAsync(bytes, mimeType, token);
        return new ImageCompressResult<Stream>(new MemoryStream(result.Result, false), result.State);
    }
}
