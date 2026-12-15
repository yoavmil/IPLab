using OpenCvSharp;

namespace IPLab.Core.Utilities;

/// <summary>Utility methods for reading and writing image files and for converting OpenCV <see cref="OpenCvSharp.Mat"/> objects for use outside the core library.</summary>
public static class ImageHelper
{
    // OpenCV's own file functions (Cv2.ImRead, Cv2.ImWrite) receive the path as an ANSI string in the Windows
    // system code page, so a path with characters outside it (e.g. Hebrew or Chinese on a Western-European
    // Windows) throws "Cannot marshal: Encountered unmappable character". These helpers do the file I/O in .NET,
    // which handles any Unicode path, and hand OpenCV only the encoded bytes.

    /// <summary>
    /// Reads and decodes an image file like <see cref="Cv2.ImRead"/>, but accepts any Unicode path.
    /// Throws when the file cannot be read; returns an empty <see cref="Mat"/> when its content cannot be decoded.
    /// </summary>
    public static Mat ReadImage(string path, ImreadModes mode = ImreadModes.Color)
    {
        var bytes = File.ReadAllBytes(path);
        return bytes.Length == 0 ? new Mat() : Cv2.ImDecode(bytes, mode);
    }

    /// <summary>
    /// Encodes and writes an image like <see cref="Cv2.ImWrite(string, Mat, ImageEncodingParam[])"/>, but accepts
    /// any Unicode path. The format follows the file extension. Throws when OpenCV cannot encode the image in that
    /// format or the file cannot be written.
    /// </summary>
    public static void WriteImage(string path, Mat image, params ImageEncodingParam[] parameters)
    {
        Cv2.ImEncode(Path.GetExtension(path), image, out byte[] bytes, parameters);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>
    /// Returns BMP-encoded bytes if <paramref name="result"/> is a Mat, otherwise null.
    /// BMP is used (not PNG) because it is uncompressed and encodes ~10x faster.
    /// Lets callers (e.g. the UI) work with plain bytes without a direct OpenCvSharp reference.
    /// </summary>
    public static byte[]? TryGetPngBytes(object? result)
    {
        if (result is Mat mat && !mat.IsDisposed && !mat.Empty())
            return mat.ToBytes(".bmp");
        return null;
    }
}
