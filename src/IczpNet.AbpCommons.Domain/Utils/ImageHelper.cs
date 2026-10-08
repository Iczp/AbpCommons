using ImageMagick;
using ImageMagick.Drawing;
using IczpNet.AbpCommons.Imaging;
using System;
using System.Collections.Generic;
using System.IO;

namespace IczpNet.AbpCommons.Utils;

/// <summary>图片处理类- by Iczp.net</summary>
public static class ImageHelper
{
    /// <summary>创建文件所在目录。</summary>
    public static string CreateDirectory(string path)
    {
        var dir = System.IO.Path.GetDirectoryName(path);
        //var dir = HostingEnvironment.MapPath(path);
        var paths = dir.Split('\\');
        var pathList = new List<string>()
        {
            paths[0]
        };
        for (var i = 1; i < paths.Length; i++)
        {
            pathList.Add(paths[i]);
            var dirPath = string.Join("\\", pathList);
            if (!Directory.Exists(dirPath))
            {
                Directory.CreateDirectory(dirPath);
            }
        }
        return dir;
    }

    public static byte[] GetEmptyPngBytes(int width, int height)
    {
        CheckSize(width, height);
        using var image = new MagickImage(MagickColors.Transparent, (uint)width, (uint)height);
        return image.ToByteArray(MagickFormat.Png);
    }

    /// <summary>九宫格图片，最多使用前九张，中心裁剪并保留透明圆角。</summary>
    public static byte[] MakeMergeThumbnails(List<byte[]> imageBytes, int size, int gap = 10, int cornerRadius = 10)
    {
        ArgumentNullException.ThrowIfNull(imageBytes);
        CheckSize(size, size);
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        ArgumentOutOfRangeException.ThrowIfNegative(cornerRadius);
        var cell = (size - gap) / 3;
        var edge = cell - gap;
        if (edge <= 0) throw new ArgumentException("Image size must leave positive space for all three cells and gaps.", nameof(size));
        using var canvas = new MagickImage(MagickColors.Transparent, (uint)size, (uint)size);
        for (var i = 0; i < Math.Min(9, imageBytes.Count); i++)
        {
            using var frames = MagickImageProcessor.Read(imageBytes[i], new MagickImageOptions(), default);
            var image = frames[0];
            var square = Math.Min(image.Width, image.Height);
            image.Crop(square, square, Gravity.Center);
            image.ResetPage();
            image.Resize((uint)edge, (uint)edge);
            ApplyRoundCorners(image, cornerRadius);
            canvas.Composite(image, cell * (i % 3) + gap, cell * (i / 3) + gap, CompositeOperator.Over);
        }
        return canvas.ToByteArray(MagickFormat.Png);
    }

    public static byte[] SetImageRoundCorner(byte[] imageBytes, int cornerRadius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cornerRadius);
        using var frames = MagickImageProcessor.Read(imageBytes, new MagickImageOptions(), default);
        var image = frames[0];
        ApplyRoundCorners(image, cornerRadius);
        return image.ToByteArray(MagickFormat.Png);
    }

    private static void ApplyRoundCorners(IMagickImage<byte> image, int cornerRadius)
    {
        if (cornerRadius == 0) return;
        var radius = Math.Min(cornerRadius, Math.Min(image.Width, image.Height) / 2.0);
        using var mask = new MagickImage(MagickColors.Transparent, image.Width, image.Height);
        new Drawables().FillColor(MagickColors.White).StrokeColor(MagickColors.None)
            .RoundRectangle(0, 0, image.Width - 1, image.Height - 1, radius, radius).Draw(mask);
        image.Alpha(AlphaOption.Set);
        // Multiply the source alpha by the rounded mask instead of overwriting existing transparency.
        image.Composite(mask, CompositeOperator.DstIn);
    }

    private static void CheckSize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        MagickImageProcessor.CheckPixels((uint)width, (uint)height, 1, new MagickImageOptions());
    }

    public static bool IsImageContentType(string contentType)
    {
        var types = new List<string> { "image/pjpeg", "image/jpeg", "image/gif", "image/bmp", "image/png" };
        return types.Contains(contentType);
    }
}
