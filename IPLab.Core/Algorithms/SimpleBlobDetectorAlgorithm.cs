using OpenCvSharp;

namespace IPLab.Core.Algorithms;

// A line-for-line C# port of OpenCV's cv::SimpleBlobDetectorImpl (modules/features2d/src/blobdetector.cpp,
// 4.x branch). Kept structurally close to the C++ source — including variable names and control flow —
// so the two can be diffed against each other when OpenCV's algorithm changes. Reuses OpenCvSharp's own
// SimpleBlobDetector.Params as the parameter bag since it already mirrors cv::SimpleBlobDetector::Params
// field-for-field and carries no native handle.
internal static class SimpleBlobDetectorAlgorithm
{
    private readonly struct Center
    {
        public readonly Point2d Location;
        public readonly double Radius;
        public readonly double Confidence;

        public Center(Point2d location, double radius, double confidence)
        {
            Location = location;
            Radius = radius;
            Confidence = confidence;
        }
    }

    // Only the moment terms FindBlobs ever reads: M00/M10/M01 (area + centroid, always) and
    // Mu20/Mu11/Mu02 (only meaningful — and only computed — when the inertia filter is active).
    private readonly struct BlobMoments
    {
        public readonly double M00, M10, M01, Mu20, Mu11, Mu02;

        public BlobMoments(double m00, double m10, double m01, double mu20, double mu11, double mu02)
        {
            M00 = m00; M10 = m10; M01 = m01;
            Mu20 = mu20; Mu11 = mu11; Mu02 = mu02;
        }
    }

    // C's FLT_EPSILON / DBL_EPSILON — NOT float.Epsilon / double.Epsilon, which are the smallest
    // representable (denormal) values in .NET, not the machine-epsilon constants OpenCV compares against.
    private const double FltEpsilon = 1.19209290e-7;
    private const double DblEpsilon = 2.2204460492503131e-16;

    public static KeyPoint[] Detect(Mat image, SimpleBlobDetector.Params p, bool parallel = false)
    {
        if (p.MinRepeatability == 0)
            throw new InvalidOperationException("SimpleBlobDetector.Params.MinRepeatability must not be 0");
        if (p.ThresholdStep <= 0)
            throw new InvalidOperationException("SimpleBlobDetector.Params.ThresholdStep must be > 0");

        Mat grayscaleImage;
        var ownsGray = image.Channels() is 3 or 4;
        if (ownsGray)
        {
            grayscaleImage = new Mat();
            Cv2.CvtColor(image, grayscaleImage, ColorConversionCodes.BGR2GRAY);
        }
        else
        {
            grayscaleImage = image;
        }

        try
        {
            if (grayscaleImage.Type() != MatType.CV_8UC1)
                throw new InvalidOperationException("Blob detector only supports 8-bit images!");

            // Same accumulation upstream uses (thresh += step, not min + i*step) so the level
            // values — and hence the threshold/contour/moment results — are identical whether
            // this list is consumed sequentially or via Parallel.For below.
            var thresholds = new List<float>();
            for (var thresh = p.MinThreshold; thresh < p.MaxThreshold; thresh += p.ThresholdStep)
                thresholds.Add(thresh);

            // Per-level work (threshold -> findContours -> moments -> filters) is independent of
            // every other level, so it can run in parallel; only the merge step below is sequential.
            var perLevelCenters = new List<Center>[thresholds.Count];
            if (parallel)
            {
                Parallel.For(0, thresholds.Count,
                    i => perLevelCenters[i] = FindBlobsAtThreshold(grayscaleImage, thresholds[i], p));
            }
            else
            {
                for (var i = 0; i < thresholds.Count; i++)
                    perLevelCenters[i] = FindBlobsAtThreshold(grayscaleImage, thresholds[i], p);
            }

            // Center groups accumulated across threshold levels. A group's "current" location/radius
            // used for cross-level distance comparisons is always its middle element by insertion order
            // (matches upstream: centers[j][centers[j].size() / 2]).
            var centerGroups = new List<List<Center>>();

            foreach (var curCenters in perLevelCenters)
            {
                // New groups from this level are only merged into centerGroups after the whole level
                // has been processed, so two new blobs in the same level never merge with each other.
                var newGroups = new List<List<Center>>();
                foreach (var cur in curCenters)
                {
                    var isNew = true;
                    for (var j = 0; j < centerGroups.Count; j++)
                    {
                        var group = centerGroups[j];
                        var mid = group[group.Count / 2];
                        var dist = Distance(mid.Location, cur.Location);
                        isNew = dist >= p.MinDistBetweenBlobs && dist >= mid.Radius && dist >= cur.Radius;
                        if (isNew)
                            continue;

                        group.Add(cur);
                        var k = group.Count - 1;
                        while (k > 0 && cur.Radius < group[k - 1].Radius)
                        {
                            group[k] = group[k - 1];
                            k--;
                        }
                        group[k] = cur;
                        break;
                    }
                    if (isNew)
                        newGroups.Add([cur]);
                }
                centerGroups.AddRange(newGroups);
            }

            var keypoints = new List<KeyPoint>();
            foreach (var group in centerGroups)
            {
                if (group.Count < p.MinRepeatability)
                    continue;

                double sumX = 0, sumY = 0, normalizer = 0;
                foreach (var c in group)
                {
                    sumX += c.Confidence * c.Location.X;
                    sumY += c.Confidence * c.Location.Y;
                    normalizer += c.Confidence;
                }
                sumX /= normalizer;
                sumY /= normalizer;

                var radius = group[group.Count / 2].Radius;
                keypoints.Add(new KeyPoint(new Point2f((float)sumX, (float)sumY), (float)(radius * 2.0)));
            }

            return [.. keypoints];
        }
        finally
        {
            if (ownsGray)
                grayscaleImage.Dispose();
        }
    }

    private static List<Center> FindBlobsAtThreshold(Mat grayscaleImage, float thresh, SimpleBlobDetector.Params p)
    {
        using var binarized = new Mat();
        Cv2.Threshold(grayscaleImage, binarized, thresh, 255, ThresholdTypes.Binary);
        return FindBlobs(binarized, p);
    }

    private static List<Center> FindBlobs(Mat binaryImage, SimpleBlobDetector.Params p)
    {
        var centers = new List<Center>();
        Cv2.FindContours(binaryImage, out Point[][] contours, out _, RetrievalModes.List, ContourApproximationModes.ApproxNone);

        foreach (var contour in contours)
        {
            var confidence = 1.0;
            var moms = ComputeMoments(contour, needCentral: p.FilterByInertia);

            if (p.FilterByArea)
            {
                var area = moms.M00;
                if (area < p.MinArea || area >= p.MaxArea)
                    continue;
            }

            if (p.FilterByCircularity)
            {
                var area = moms.M00;
                var perimeter = Cv2.ArcLength(contour, true);
                var ratio = 4 * Math.PI * area / (perimeter * perimeter);
                if (ratio < p.MinCircularity || ratio >= p.MaxCircularity)
                    continue;
            }

            if (p.FilterByInertia)
            {
                var denominator = Math.Sqrt(Math.Pow(2 * moms.Mu11, 2) + Math.Pow(moms.Mu20 - moms.Mu02, 2));
                const double eps = 1e-2;
                double ratio;
                if (denominator > eps)
                {
                    var cosmin = (moms.Mu20 - moms.Mu02) / denominator;
                    var sinmin = 2 * moms.Mu11 / denominator;
                    var cosmax = -cosmin;
                    var sinmax = -sinmin;

                    var imin = 0.5 * (moms.Mu20 + moms.Mu02) - 0.5 * (moms.Mu20 - moms.Mu02) * cosmin - moms.Mu11 * sinmin;
                    var imax = 0.5 * (moms.Mu20 + moms.Mu02) - 0.5 * (moms.Mu20 - moms.Mu02) * cosmax - moms.Mu11 * sinmax;
                    ratio = imin / imax;
                }
                else
                {
                    ratio = 1;
                }

                if (ratio < p.MinInertiaRatio || ratio >= p.MaxInertiaRatio)
                    continue;
                confidence = ratio * ratio;
            }

            if (p.FilterByConvexity)
            {
                var hull = Cv2.ConvexHull(contour, false);
                var area = moms.M00;
                var hullArea = Cv2.ContourArea(hull);
                if (Math.Abs(hullArea) < DblEpsilon)
                    continue;
                var ratio = area / hullArea;
                if (ratio < p.MinConvexity || ratio >= p.MaxConvexity)
                    continue;
            }

            if (moms.M00 == 0.0)
                continue;
            var location = new Point2d(moms.M10 / moms.M00, moms.M01 / moms.M00);

            if (p.FilterByColor)
            {
                var pixel = binaryImage.At<byte>(CvRound(location.Y), CvRound(location.X));
                if (pixel != p.BlobColor)
                    continue;
            }

            double radius;
            {
                var dists = new double[contour.Length];
                for (var i = 0; i < contour.Length; i++)
                    dists[i] = Distance(location, contour[i]);
                Array.Sort(dists);
                var n = dists.Length;
                radius = (dists[(n - 1) / 2] + dists[n / 2]) / 2.0;
            }

            centers.Add(new Center(location, radius, confidence));
        }

        return centers;
    }

    // A minimal port of OpenCV's contourMoments (modules/imgproc/src/moments.cpp), computing only
    // the accumulators FindBlobs actually uses: a00/a10/a01 (area + first-order, always) and, only
    // when needCentral is set, a20/a11/a02 (feeding Mu20/Mu11/Mu02 for the inertia filter). A full
    // Cv2.Moments() call always computes all 24 raw/central/normalized terms up to 3rd order — most
    // of which FindBlobs never reads — so skipping them (and the native call itself) cuts the
    // per-contour cost roughly in proportion, which matters since findContours+moments dominate
    // this algorithm's runtime. Produces bit-identical M00/M10/M01/Mu20/Mu11/Mu02 to Cv2.Moments
    // (verified by SimpleBlobDetectorAlgorithmParityTests, which compare final KeyPoint[] output —
    // position and size both derive from these terms — against the native SimpleBlobDetector).
    private static BlobMoments ComputeMoments(Point[] contour, bool needCentral)
    {
        var lpt = contour.Length;
        if (lpt == 0)
            return default;

        double a00 = 0, a10 = 0, a01 = 0, a20 = 0, a11 = 0, a02 = 0;

        double xi_1 = contour[lpt - 1].X;
        double yi_1 = contour[lpt - 1].Y;

        for (var i = 0; i < lpt; i++)
        {
            double xi = contour[i].X;
            double yi = contour[i].Y;
            var dxy = xi_1 * yi - xi * yi_1;
            var xii_1 = xi_1 + xi;
            var yii_1 = yi_1 + yi;

            a00 += dxy;
            a10 += dxy * xii_1;
            a01 += dxy * yii_1;
            if (needCentral)
            {
                a20 += dxy * (xi_1 * xii_1 + xi * xi);
                a11 += dxy * (xi_1 * (yii_1 + yi_1) + xi * (yii_1 + yi));
                a02 += dxy * (yi_1 * yii_1 + yi * yi);
            }

            xi_1 = xi;
            yi_1 = yi;
        }

        if (Math.Abs(a00) <= FltEpsilon)
            return default;

        var sign = a00 > 0 ? 1.0 : -1.0;
        var m00 = a00 * sign * 0.5;
        var m10 = a10 * sign * (1.0 / 6.0);
        var m01 = a01 * sign * (1.0 / 6.0);

        if (!needCentral)
            return new BlobMoments(m00, m10, m01, 0, 0, 0);

        var m20 = a20 * sign * (1.0 / 12.0);
        var m11 = a11 * sign * (1.0 / 24.0);
        var m02 = a02 * sign * (1.0 / 12.0);

        double cx = 0, cy = 0;
        if (Math.Abs(m00) > DblEpsilon)
        {
            var invM00 = 1.0 / m00;
            cx = m10 * invM00;
            cy = m01 * invM00;
        }
        var mu20 = m20 - m10 * cx;
        var mu11 = m11 - m10 * cy;
        var mu02 = m02 - m01 * cy;

        return new BlobMoments(m00, m10, m01, mu20, mu11, mu02);
    }

    private static double Distance(Point2d a, Point2d b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double Distance(Point2d a, Point b) => Distance(a, new Point2d(b.X, b.Y));

    // Mirrors OpenCV's cvRound: round to nearest, ties to even.
    private static int CvRound(double value) => (int)Math.Round(value, MidpointRounding.ToEven);
}
