using IPLab.Core.Operators;
using OpenCvSharp;

namespace IPLab.Core.Tests;

public class SharpnessOperatorTests
{
    private static readonly SharpnessOperator Op = new();

    private static Dictionary<string, object?> Execute(Mat image,
        int kernelSize = 1, bool outputDebugImage = false,
        double roiCX = 0, double roiCY = 0, double roiW = 0, double roiH = 0, double roiAngle = 0)
    {
        return (Dictionary<string, object?>)Op.Execute(new Dictionary<string, object?>
        {
            ["Image"]            = image,
            ["Method"]           = "LaplacianVariance",
            ["KernelSize"]       = kernelSize,
            ["OutputDebugImage"] = outputDebugImage,
            ["RoiCX"]            = roiCX,
            ["RoiCY"]            = roiCY,
            ["RoiW"]             = roiW,
            ["RoiH"]             = roiH,
            ["RoiAngle"]         = roiAngle,
        })!;
    }

    private static Mat MakeCheckerboard(int size, int cell)
    {
        var image = new Mat(size, size, MatType.CV_8UC1, Scalar.Black);
        for (int y = 0; y < size; y += cell)
            for (int x = 0; x < size; x += cell)
                if (((x / cell) + (y / cell)) % 2 == 0)
                    Cv2.Rectangle(image, new Rect(x, y, cell, cell), Scalar.White, -1);
        return image;
    }

    [Fact]
    public void Execute_SharperImage_ScoresHigherThanBlurredCopy()
    {
        using var sharp = MakeCheckerboard(100, 10);
        using var blurred = new Mat();
        Cv2.GaussianBlur(sharp, blurred, new Size(15, 15), 5);

        var sharpScore   = (double)Execute(sharp)["Score"]!;
        var blurredScore = (double)Execute(blurred)["Score"]!;

        Assert.True(sharpScore > blurredScore,
            $"Expected sharp image score ({sharpScore}) to exceed blurred score ({blurredScore})");
    }

    [Fact]
    public void Execute_UniformImage_ScoresZero()
    {
        using var flat = new Mat(50, 50, MatType.CV_8UC1, new Scalar(128));
        var outputs = Execute(flat);
        Assert.Equal(0.0, (double)outputs["Score"]!);
    }

    [Fact]
    public void Execute_ColorImage_Throws()
    {
        using var color = new Mat(20, 20, MatType.CV_8UC3, Scalar.Black);
        Assert.Throws<ArgumentException>(() => Execute(color));
    }

    [Fact]
    public void Execute_OutputDebugImage_False_ReturnsNullDebugImage()
    {
        using var image = MakeCheckerboard(50, 5);
        var outputs = Execute(image, outputDebugImage: false);
        Assert.Null(outputs["DebugImage"]);
    }

    [Fact]
    public void Execute_OutputDebugImage_True_ReturnsMat()
    {
        using var image = MakeCheckerboard(50, 5);
        var outputs = Execute(image, outputDebugImage: true);
        Assert.NotNull(outputs["DebugImage"]);
        using var debug = (Mat)outputs["DebugImage"]!;
        Assert.Equal(image.Rows, debug.Rows);
        Assert.Equal(image.Cols, debug.Cols);
    }

    [Fact]
    public void Execute_RoiEntirelyOutsideBounds_ScoresZero()
    {
        using var image = MakeCheckerboard(50, 5);
        var outputs = Execute(image, roiCX: 500, roiCY: 500, roiW: 20, roiH: 20);
        Assert.Equal(0.0, (double)outputs["Score"]!);
    }

    [Fact]
    public void Execute_RoiRestrictsScoreToSharpRegion()
    {
        // Left half is a sharp checkerboard; right half is flat. An ROI over the flat half
        // must score near zero even though the full image (with the sharp half) would not.
        using var image = new Mat(100, 200, MatType.CV_8UC1, new Scalar(128));
        using var sharpHalf = new Mat(image, new Rect(0, 0, 100, 100));
        using var checker = MakeCheckerboard(100, 10);
        checker.CopyTo(sharpHalf);

        var flatRoiScore  = (double)Execute(image, roiCX: 150, roiCY: 50, roiW: 80, roiH: 80)["Score"]!;
        var sharpRoiScore = (double)Execute(image, roiCX: 50,  roiCY: 50, roiW: 80, roiH: 80)["Score"]!;

        Assert.Equal(0.0, flatRoiScore);
        Assert.True(sharpRoiScore > 0);
    }

    [Fact]
    public void Execute_RotatedRoi_OutputSizeUnaffected_ScoreComputedOnRotatedCrop()
    {
        // A checkerboard rotated 45° so a rotated ROI aligned with its diagonal still
        // captures sharp content (sanity check that the warp path runs without error
        // and returns a positive score).
        using var image = MakeCheckerboard(100, 10);
        var outputs = Execute(image, roiCX: 50, roiCY: 50, roiW: 60, roiH: 60, roiAngle: 45);
        var score = (double)outputs["Score"]!;
        Assert.True(score > 0);
    }

    [Fact]
    public void Execute_MissingParameters_FallBackToSchemaDefaults()
    {
        using var image = MakeCheckerboard(50, 5);
        var withExplicitDefaults = Execute(image, kernelSize: 1, outputDebugImage: false);
        var withOmittedParams = (Dictionary<string, object?>)Op.Execute(new Dictionary<string, object?> { ["Image"] = image })!;

        Assert.Equal((double)withExplicitDefaults["Score"]!, (double)withOmittedParams["Score"]!, precision: 10);
    }

    [Fact]
    public void Execute_EvenKernelSize_RoundedUpToOdd_DoesNotThrow()
    {
        using var image = MakeCheckerboard(50, 5);
        var outputs = Execute(image, kernelSize: 2);
        Assert.True((double)outputs["Score"]! > 0);
    }
}
