using Microsoft.Extensions.Options;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Imaging;
using Volo.Abp.Threading;

namespace IczpNet.AbpCommons.Imaging;

public class MagickImageResizer(IOptions<MagickImageOptions> options, IOptions<ImageResizeOptions> resizeOptions,
    ICancellationTokenProvider cancellationTokenProvider) : IImageResizer
{
    public Task<ImageResizeResult<byte[]>> ResizeAsync(byte[] bytes, ImageResizeArgs resizeArgs, string mimeType = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(resizeArgs);
        var token = cancellationTokenProvider.FallbackToProvider(cancellationToken);
        token.ThrowIfCancellationRequested();
        if (!MagickImageProcessor.SupportsMimeType(mimeType) || !MagickImageProcessor.DetectFormat(bytes).HasValue)
            return Task.FromResult(new ImageResizeResult<byte[]>(bytes, ImageProcessState.Unsupported));
        var mode = resizeArgs.Mode == ImageResizeMode.Default ? resizeOptions.Value.DefaultResizeMode : resizeArgs.Mode;
        if (mode == ImageResizeMode.None) return Task.FromResult(new ImageResizeResult<byte[]>(bytes, ImageProcessState.Canceled));
        if (mode is < ImageResizeMode.Stretch or > ImageResizeMode.Pad) throw new NotSupportedException($"Resize mode {mode} is not supported.");
        using var images = MagickImageProcessor.Read(bytes, options.Value, token);
        foreach (var image in images)
        {
            token.ThrowIfCancellationRequested();
            MagickImageProcessor.Resize(image, resizeArgs, mode, options.Value, images.Count);
        }
        var output = MagickImageProcessor.Encode(images, MagickImageProcessor.DetectFormat(bytes).Value, options.Value, token);
        return Task.FromResult(new ImageResizeResult<byte[]>(output, ImageProcessState.Done));
    }

    public async Task<ImageResizeResult<Stream>> ResizeAsync(Stream stream, ImageResizeArgs resizeArgs, string mimeType = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var token = cancellationTokenProvider.FallbackToProvider(cancellationToken);
        token.ThrowIfCancellationRequested();
        if (!stream.CanRead || !MagickImageProcessor.SupportsMimeType(mimeType)) return new(stream, ImageProcessState.Unsupported);
        var bytes = await MagickImageProcessor.ReadBytesAsync(stream, options.Value, token);
        if (stream.CanSeek) stream.Position = 0;
        var result = await ResizeAsync(bytes, resizeArgs, mimeType, token);
        return new ImageResizeResult<Stream>(new MemoryStream(result.Result, false), result.State);
    }
}
