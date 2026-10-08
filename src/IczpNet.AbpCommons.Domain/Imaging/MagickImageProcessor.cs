using ImageMagick;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Imaging;

namespace IczpNet.AbpCommons.Imaging;

// Shared decoding and geometry rules for the ABP adapters and the existing ImageHelper.
internal static class MagickImageProcessor
{
    internal static MagickFormat? DetectFormat(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return MagickFormat.Png;
        if (bytes.Length >= 3 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255) return MagickFormat.Jpeg;
        if (bytes.Length >= 6 && (bytes.AsSpan(0, 6).SequenceEqual("GIF87a"u8) || bytes.AsSpan(0, 6).SequenceEqual("GIF89a"u8))) return MagickFormat.Gif;
        if (bytes.Length >= 2 && bytes[0] == 'B' && bytes[1] == 'M') return MagickFormat.Bmp;
        if (bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return MagickFormat.WebP;
        if (bytes.Length >= 4 &&
            ((bytes[0] == 'I' && bytes[1] == 'I' && bytes[3] == 0 && bytes[2] is 42 or 43) ||
             (bytes[0] == 'M' && bytes[1] == 'M' && bytes[2] == 0 && bytes[3] is 42 or 43))) return MagickFormat.Tiff;
        return null;
    }

    internal static bool SupportsMimeType(string mimeType) => string.IsNullOrWhiteSpace(mimeType) ||
        mimeType.ToLowerInvariant() is "image/jpeg" or "image/pjpeg" or "image/png" or "image/gif" or "image/bmp" or "image/x-ms-bmp" or "image/webp" or "image/tiff" or "image/x-tiff";

    internal static void CheckPixels(ulong width, ulong height, int frames, MagickImageOptions options)
    {
        if (width == 0 || height == 0 || frames <= 0 || frames > options.MaxFrames ||
            width > options.MaxDecodedPixels / height / (ulong)frames)
            throw new InvalidDataException("Image dimensions or frame count exceed the configured decoding limit.");
    }

    internal static MagickImageCollection Read(byte[] bytes, MagickImageOptions options, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (bytes.Length > options.MaxInputBytes) throw new InvalidDataException("Image input exceeds the configured size limit.");
        var format = DetectFormat(bytes) ?? throw new InvalidDataException("Unsupported image format.");
        if (options.MaxFrames <= 0 || options.MaxFrames == int.MaxValue) throw new InvalidOperationException("MaxFrames must be between 1 and int.MaxValue - 1.");
        // Pin the decoder from a byte signature. Never pass an untrusted path, URL, SVG, PDF or coder expression.
        var settings = new MagickReadSettings { Format = format, FrameCount = (uint)options.MaxFrames + 1 };
        using (var headers = new MagickImageCollection())
        {
            headers.Ping(bytes, settings);
            if (headers.Count == 0) throw new InvalidDataException("Image contains no frames.");
            var width = headers.Max(x => Math.Max(x.Width, x.Page.Width));
            var height = headers.Max(x => Math.Max(x.Height, x.Page.Height));
            CheckPixels(width, height, headers.Count, options);
        }
        token.ThrowIfCancellationRequested();
        var images = new MagickImageCollection();
        try
        {
            images.Read(bytes, settings);
            CheckPixels(images.Max(x => Math.Max(x.Width, x.Page.Width)), images.Max(x => Math.Max(x.Height, x.Page.Height)), images.Count, options);
            // Animation frames may be partial canvases; TIFF pages retain their independent dimensions.
            if (images.Count > 1 && format is MagickFormat.Gif or MagickFormat.WebP or MagickFormat.Png) images.Coalesce();
            foreach (var image in images)
            {
                token.ThrowIfCancellationRequested();
                image.AutoOrient();
                image.Orientation = OrientationType.TopLeft;
                var exif = image.GetExifProfile();
                if (exif != null)
                {
                    exif.SetValue(ExifTag.Orientation, (ushort)1);
                    image.SetProfile(exif);
                }
            }
            return images;
        }
        catch { images.Dispose(); throw; }
    }

    internal static void Resize(IMagickImage<byte> image, ImageResizeArgs args, ImageResizeMode mode, MagickImageOptions options, int frames)
    {
        if (args.Width == 0 && args.Height == 0) throw new ArgumentException("At least one resize dimension must be positive.", nameof(args));
        var width = args.Width == 0 ? Math.Max(1u, (uint)Math.Round((double)image.Width * args.Height / image.Height)) : args.Width;
        var height = args.Height == 0 ? Math.Max(1u, (uint)Math.Round((double)image.Height * args.Width / image.Width)) : args.Height;
        CheckPixels(width, height, frames, options);
        if (mode == ImageResizeMode.Min && (width > image.Width || height > image.Height)) return;
        var ratio = mode == ImageResizeMode.Crop
            ? Math.Max((double)width / image.Width, (double)height / image.Height)
            : Math.Min((double)width / image.Width, (double)height / image.Height);
        if (mode == ImageResizeMode.Min)
        {
            // Preserve ABP's minimum-resize rule: choose the axis needing the least pixel reduction.
            var widthReduction = image.Width - width;
            var heightReduction = image.Height - height;
            ratio = widthReduction < heightReduction || (widthReduction == heightReduction && height > width)
                ? (double)width / image.Width : (double)height / image.Height;
        }
        if (mode == ImageResizeMode.BoxPad) ratio = Math.Min(1, ratio);
        var resizedWidth = mode == ImageResizeMode.Stretch ? width : Math.Max(1u, checked((uint)Math.Round(image.Width * ratio)));
        var resizedHeight = mode == ImageResizeMode.Stretch ? height : Math.Max(1u, checked((uint)Math.Round(image.Height * ratio)));
        CheckPixels(resizedWidth, resizedHeight, frames, options);
        image.Resize(new MagickGeometry(resizedWidth, resizedHeight) { IgnoreAspectRatio = true });
        if (mode == ImageResizeMode.Crop) image.Crop(width, height, Gravity.Center);
        else if (mode is ImageResizeMode.Pad or ImageResizeMode.BoxPad) image.Extent(width, height, Gravity.Center, MagickColors.Transparent);
        image.ResetPage();
    }

    internal static byte[] Encode(MagickImageCollection images, MagickFormat format, MagickImageOptions options, CancellationToken token)
    {
        foreach (var image in images)
        {
            token.ThrowIfCancellationRequested();
            image.Format = format;
            if (format == MagickFormat.Jpeg) image.Quality = Math.Clamp(options.JpegQuality, 1, 100);
            if (format == MagickFormat.WebP) image.Quality = Math.Clamp(options.WebpQuality, 1, 100);
            if (format == MagickFormat.Png) image.Settings.SetDefine(MagickFormat.Png, "compression-level", Math.Min(9, options.PngCompressionLevel).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        var output = images.ToByteArray(format);
        token.ThrowIfCancellationRequested();
        return output;
    }

    internal static async Task<byte[]> ReadBytesAsync(Stream stream, MagickImageOptions options, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead) throw new ArgumentException("Image stream must be readable.", nameof(stream));
        using var copy = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), token)) > 0)
        {
            if (copy.Length + count > options.MaxInputBytes) throw new InvalidDataException("Image input exceeds the configured size limit.");
            await copy.WriteAsync(buffer.AsMemory(0, count), token);
        }
        return copy.ToArray();
    }
}
