using IPLab.Core.Operators;
using OpenCvSharp;

namespace IPLab.Core.Tests;

public class WatershedOperatorTests
{
    private static readonly WatershedOperator Op = new();

    private static IReadOnlyDictionary<string, object?> Execute(
        Mat image, Mat markers, Mat mask, int backgroundDilation = 3)
        => Op.Execute(new Dictionary<string, object?>
        {
            ["Image"]              = image,
            ["Markers"]            = markers,
            ["Mask"]               = mask,
            ["BackgroundDilation"] = backgroundDilation,
        });

    /// <summary>Two overlapping "coins" plus per-coin seed markers — the classic watershed scenario.</summary>
    private static (Mat Image, Mat Mask, Mat Markers) BuildTouchingCoins()
    {
        var image = new Mat(50, 70, MatType.CV_8UC3, Scalar.Black);
        Cv2.Circle(image, new OpenCvSharp.Point(25, 25), 10, new Scalar(180, 170, 160), -1);
        Cv2.Circle(image, new OpenCvSharp.Point(43, 25), 10, new Scalar(180, 170, 160), -1);

        var mask = new Mat(50, 70, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(mask, new OpenCvSharp.Point(25, 25), 10, Scalar.White, -1);
        Cv2.Circle(mask, new OpenCvSharp.Point(43, 25), 10, Scalar.White, -1);

        // Seeds: small blobs at each coin center (what thresholding the distance transform yields).
        using var seeds = new Mat(50, 70, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(seeds, new OpenCvSharp.Point(25, 25), 3, Scalar.White, -1);
        Cv2.Circle(seeds, new OpenCvSharp.Point(43, 25), 3, Scalar.White, -1);
        var markers = new Mat();
        Cv2.ConnectedComponents(seeds, markers);

        return (image, mask, markers);
    }

    [Fact]
    public void Execute_TouchingCoins_SplitsIntoTwoLabeledRegions()
    {
        var (image, mask, markers) = BuildTouchingCoins();
        using (image)
        using (mask)
        using (markers)
        {
            var outputs = Execute(image, markers, mask);
            using var labels  = (Mat)outputs["Labels"]!;
            var contours      = (Point[][])outputs["Contours"]!;

            Assert.Equal(2, (int)outputs["Count"]!);
            Assert.Equal(MatType.CV_32SC1, labels.Type());
            Assert.Equal(image.Size(), labels.Size());
            Assert.Equal(2, contours.Length);

            // Each coin center keeps its own region; background label is 1 far away.
            int left  = labels.At<int>(25, 25);
            int right = labels.At<int>(25, 43);
            Assert.True(left  >= 2, $"left coin label was {left}");
            Assert.True(right >= 2, $"right coin label was {right}");
            Assert.NotEqual(left, right);
            Assert.Equal(1, labels.At<int>(2, 2));

            // A watershed boundary (-1) exists between the two coins.
            Cv2.MinMaxLoc(labels, out double min, out _);
            Assert.Equal(-1.0, min);

            // One contour centered near each coin (order from FindContours is not guaranteed).
            var centersX = contours.Select(c => c.Average(p => p.X)).OrderBy(x => x).ToArray();
            Assert.InRange(centersX[0], 18, 32);
            Assert.InRange(centersX[1], 36, 50);
        }
    }

    [Fact]
    public void Execute_DiagonallyTouchingCoins_ProduceTwoDistinctContours()
    {
        // Regression test: coins offset both in X and Y meet along a diagonal watershed
        // boundary. A single FindContours pass over a blanket "labels>1" mask would bridge
        // across that diagonal one-pixel gap via 8-connectivity and merge them into one
        // contour, even though Labels itself correctly holds two distinct label values.
        using var image = new Mat(60, 60, MatType.CV_8UC3, Scalar.Black);
        Cv2.Circle(image, new OpenCvSharp.Point(20, 20), 12, new Scalar(180, 170, 160), -1);
        Cv2.Circle(image, new OpenCvSharp.Point(38, 38), 12, new Scalar(180, 170, 160), -1);

        using var mask = new Mat(60, 60, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(mask, new OpenCvSharp.Point(20, 20), 12, Scalar.White, -1);
        Cv2.Circle(mask, new OpenCvSharp.Point(38, 38), 12, Scalar.White, -1);

        using var seeds = new Mat(60, 60, MatType.CV_8UC1, Scalar.Black);
        Cv2.Circle(seeds, new OpenCvSharp.Point(20, 20), 3, Scalar.White, -1);
        Cv2.Circle(seeds, new OpenCvSharp.Point(38, 38), 3, Scalar.White, -1);
        using var markers = new Mat();
        Cv2.ConnectedComponents(seeds, markers);

        var outputs  = Execute(image, markers, mask);
        var contours = (Point[][])outputs["Contours"]!;
        using var labels = (Mat)outputs["Labels"]!;

        Assert.Equal(2, (int)outputs["Count"]!);
        Assert.Equal(2, contours.Length);

        var centers = contours.Select(c => (c.Average(p => p.X), c.Average(p => p.Y)))
            .OrderBy(c => c.Item1).ToArray();
        Assert.InRange(centers[0].Item1, 12, 28);
        Assert.InRange(centers[1].Item1, 30, 46);
    }

    [Fact]
    public void Execute_GrayscaleImage_IsPromotedToColor()
    {
        var (color, mask, markers) = BuildTouchingCoins();
        using (color)
        using (mask)
        using (markers)
        {
            using var gray = new Mat();
            Cv2.CvtColor(color, gray, ColorConversionCodes.BGR2GRAY);

            var outputs = Execute(gray, markers, mask);
            var contours = (Point[][])outputs["Contours"]!;

            Assert.Equal(2, (int)outputs["Count"]!);
            Assert.Equal(2, contours.Length);
            ((Mat)outputs["Labels"]!).Dispose();
        }
    }

    [Fact]
    public void Execute_NoSeeds_ReturnsZeroCount()
    {
        var (image, mask, markers) = BuildTouchingCoins();
        using (image)
        using (mask)
        using (markers)
        {
            using var emptyMarkers = new Mat(image.Rows, image.Cols, MatType.CV_32SC1, Scalar.All(0));

            var outputs = Execute(image, emptyMarkers, mask);
            Assert.Equal(0, (int)outputs["Count"]!);
            Assert.Empty((Point[][])outputs["Contours"]!);
            ((Mat)outputs["Labels"]!).Dispose();
        }
    }

    [Fact]
    public void Execute_MarkersNotInt32_Throws()
    {
        var (image, mask, markers) = BuildTouchingCoins();
        using (image)
        using (mask)
        using (markers)
        {
            using var badMarkers = new Mat(image.Rows, image.Cols, MatType.CV_8UC1, Scalar.Black);
            Assert.Throws<InvalidOperationException>(() => Execute(image, badMarkers, mask));
        }
    }

    [Fact]
    public void Execute_ColorMask_Throws()
    {
        var (image, mask, markers) = BuildTouchingCoins();
        using (image)
        using (mask)
        using (markers)
        {
            using var badMask = new Mat(image.Rows, image.Cols, MatType.CV_8UC3, Scalar.Black);
            Assert.Throws<InvalidOperationException>(() => Execute(image, markers, badMask));
        }
    }
}
