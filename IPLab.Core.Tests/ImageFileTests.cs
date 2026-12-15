using IPLab.Core.Operators;
using IPLab.Core.Utilities;
using OpenCvSharp;

namespace IPLab.Core.Tests;

// Image file I/O goes through ImageHelper.ReadImage / WriteImage, so paths may contain characters outside the
// Windows ANSI code page, which OpenCV's own Cv2.ImRead / Cv2.ImWrite cannot receive.
public sealed class ImageFileTests : IDisposable
{
    private static readonly string TestImages = Path.Combine(AppContext.BaseDirectory, "TestImages");

    // Hebrew, Chinese and an emoji (a surrogate pair) in the folder name and again in each file name.
    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), $"iplab-תמונות-图像-😀-{Guid.NewGuid():N}")).FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static Mat CreateColorImage()
    {
        var image = new Mat(40, 60, MatType.CV_8UC3);
        Cv2.Randu(image, Scalar.All(0), Scalar.All(256));
        return image;
    }

    [Fact]
    public void WriteImage_ThenReadImage_RoundTripsThroughUnicodePath()
    {
        using var image = CreateColorImage();
        var path = Path.Combine(_dir, "תמונה-图像-😀.png");

        ImageHelper.WriteImage(path, image);
        using var read = ImageHelper.ReadImage(path, ImreadModes.Unchanged);

        Assert.True(File.Exists(path));
        Assert.Equal(image.Size(), read.Size());
        Assert.Equal(image.Type(), read.Type());
        Assert.Equal(0, Cv2.Norm(image, read, NormTypes.INF));
    }

    // ReadImage must decode exactly like Cv2.ImRead (same pixels, type and EXIF orientation handling).
    [Fact]
    public void ReadImage_DecodesEveryTestImageExactlyLikeImRead()
    {
        var files = Directory.GetFiles(TestImages, "*.*", SearchOption.AllDirectories)
            .Where(f => new[] { ".png", ".jpg", ".bmp" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .ToList();
        Assert.NotEmpty(files);

        foreach (var file in files)
        foreach (var mode in new[] { ImreadModes.Color, ImreadModes.Grayscale, ImreadModes.Unchanged })
        {
            using var expected = Cv2.ImRead(file, mode);
            using var actual = ImageHelper.ReadImage(file, mode);
            Assert.Equal(expected.Size(), actual.Size());
            Assert.Equal(expected.Type(), actual.Type());
            Assert.True(Cv2.Norm(expected, actual, NormTypes.INF) == 0, $"{Path.GetFileName(file)} ({mode}) decodes differently");
        }
    }

    [Fact]
    public void ReadImage_MissingFile_Throws()
    {
        Assert.Throws<FileNotFoundException>(() => ImageHelper.ReadImage(Path.Combine(_dir, "missing.png")));
    }

    [Fact]
    public void WriteImage_UnknownExtension_Throws()
    {
        using var image = CreateColorImage();
        var path = Path.Combine(_dir, "image.unknown");

        Assert.ThrowsAny<Exception>(() => ImageHelper.WriteImage(path, image));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void LoadImage_UnicodePath_LoadsTheImage()
    {
        using var image = CreateColorImage();
        var path = Path.Combine(_dir, "טעינה-加载.png");
        Cv2.ImEncode(".png", image, out byte[] png);
        File.WriteAllBytes(path, png);

        var outputs = new LoadImageOperator().Execute(new Dictionary<string, object?>
        {
            ["FilePaths"] = new[] { path }, ["ActiveIndex"] = 0,
        });

        using var loaded = (Mat)outputs["Image"]!;
        Assert.Equal(0, Cv2.Norm(image, loaded, NormTypes.INF));
        Assert.Equal(path, outputs["FilePath"]);
    }

    [Fact]
    public void SaveImage_UnicodePath_WritesTheImage()
    {
        using var image = CreateColorImage();
        var path = Path.Combine(_dir, "שמירה-保存.png");

        new SaveImageOperator().Execute(new Dictionary<string, object?> { ["Image"] = image, ["FilePath"] = path });

        using var saved = Cv2.ImDecode(File.ReadAllBytes(path), ImreadModes.Unchanged);
        Assert.Equal(0, Cv2.Norm(image, saved, NormTypes.INF));
    }

    [Fact]
    public void TemplateMatch_UnicodeTemplatePath_FindsTheSameMatchesAsAsciiPath()
    {
        var asciiTemplate = Path.Combine(TestImages, "CB_Template.png");
        var unicodeTemplate = Path.Combine(_dir, "תבנית-模板.png");
        File.Copy(asciiTemplate, unicodeTemplate);
        using var image = Cv2.ImRead(Path.Combine(TestImages, "CB_undistorted.bmp"), ImreadModes.Color);

        Rect[] Match(string templatePath) => (Rect[])new TemplateMatchOperator().Execute(new Dictionary<string, object?>
        {
            ["Image"] = image, ["TemplatePath"] = templatePath, ["MinScore"] = 0.8, ["MaxMatches"] = 0,
            ["OverlapThreshold"] = 0.3,
        })["Rectangles"]!;

        var expected = Match(asciiTemplate);
        Assert.NotEmpty(expected);
        Assert.Equal(expected, Match(unicodeTemplate));
    }
}
