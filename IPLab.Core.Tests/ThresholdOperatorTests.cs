using IPLab.Core.Operators;
using OpenCvSharp;

namespace IPLab.Core.Tests;

public class ThresholdOperatorTests
{
    // Bimodal 8-bit image: left half around 60, right half around 190, with fixed-seed noise.
    private static Mat CreateBimodalImage()
    {
        const int w = 200, h = 100;
        var pixels = new byte[w * h];
        var random = new Random(1);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            pixels[y * w + x] = (byte)((x < w / 2 ? 60 : 190) + random.Next(-20, 21));
        var image = new Mat(h, w, MatType.CV_8UC1);
        image.SetArray(pixels);
        return image;
    }

    private static IReadOnlyDictionary<string, object?> Run(Mat image, string method, double thresh = 128.0,
        params (string Key, object? Value)[] extra)
    {
        var parameters = new Dictionary<string, object?> { ["Image"] = image, ["Method"] = method, ["Thresh"] = thresh };
        foreach (var (key, value) in extra) parameters[key] = value;
        return new ThresholdOperator().Execute(parameters);
    }

    [Theory]
    [InlineData("Otsu", ThresholdTypes.Otsu)]
    [InlineData("Triangle", ThresholdTypes.Triangle)]
    public void AutomaticMethods_OutputTheThresholdOpenCvComputed(string method, ThresholdTypes flag)
    {
        using var image = CreateBimodalImage();
        using var expectedImage = new Mat();
        double expected = Cv2.Threshold(image, expectedImage, 0, 255, ThresholdTypes.Binary | flag);

        var outputs = Run(image, method);

        Assert.Equal(expected, Assert.IsType<double>(outputs["Threshold"]));
        using var result = (Mat)outputs["Image"]!;
        Assert.Equal(0, Cv2.Norm(result, expectedImage, NormTypes.INF));
    }

    [Fact]
    public void Otsu_ThresholdLiesBetweenTheTwoModes()
    {
        using var image = CreateBimodalImage();

        var threshold = Assert.IsType<double>(Run(image, "Otsu")["Threshold"]);

        Assert.InRange(threshold, 80.0, 170.0);
    }

    [Fact]
    public void Fixed_OutputsTheThresholdAsOpenCvApplied()
    {
        using var image = CreateBimodalImage();
        using var scratch = new Mat();
        double expected = Cv2.Threshold(image, scratch, 100.7, 255, ThresholdTypes.Binary);

        var outputs = Run(image, "Fixed", thresh: 100.7);

        Assert.Equal(expected, Assert.IsType<double>(outputs["Threshold"]));
    }

    [Fact]
    public void Adaptive_HasNoSingleThreshold()
    {
        using var image = CreateBimodalImage();

        var outputs = Run(image, "Adaptive");

        Assert.Null(outputs["Threshold"]);
        ((Mat)outputs["Image"]!).Dispose();
    }

    // Otsu inside an ROI sees only the ROI's pixels, so the output threshold comes from that crop's histogram.
    [Fact]
    public void Otsu_WithRoi_OutputsTheThresholdOfTheRoiCrop()
    {
        // Horizontal ramp (value = x): Otsu lands mid-range of whatever pixels it sees, so the ROI's threshold
        // clearly differs from the whole image's.
        using var image = new Mat(100, 200, MatType.CV_8UC1);
        var ramp = new byte[200 * 100];
        for (int i = 0; i < ramp.Length; i++) ramp[i] = (byte)(i % 200);
        image.SetArray(ramp);
        var rect = new Rect(20, 20, 60, 40);
        using var crop = new Mat(image, rect);
        using var scratch = new Mat();
        double expected = Cv2.Threshold(crop, scratch, 0, 255, ThresholdTypes.Binary | ThresholdTypes.Otsu);
        using var whole = new Mat();
        double wholeImage = Cv2.Threshold(image, whole, 0, 255, ThresholdTypes.Binary | ThresholdTypes.Otsu);

        var outputs = Run(image, "Otsu", extra:
        [
            ("RoiCX", rect.X + rect.Width / 2.0), ("RoiCY", rect.Y + rect.Height / 2.0),
            ("RoiW", (double)rect.Width), ("RoiH", (double)rect.Height), ("RoiAngle", 0.0),
        ]);

        Assert.Equal(expected, Assert.IsType<double>(outputs["Threshold"]));
        Assert.NotEqual(wholeImage, expected);
        ((Mat)outputs["Image"]!).Dispose();
    }

    [Fact]
    public void OutputPorts_DeclareThresholdAsDouble()
    {
        var port = Assert.Single(new ThresholdOperator().OutputPorts, p => p.Name == "Threshold");
        Assert.Equal(typeof(double), port.DataType);
        Assert.False(port.IsDisplayImage);
    }
}
