using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using MathNet.Numerics.LinearAlgebra;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>
/// Finds a sub-pixel circle around an estimated center by sampling <c>StripeCount</c> radial
/// edge-detection stripes between <c>RadiusMin</c> and <c>RadiusMax</c>, then fitting a circle to
/// the detected edge points in three stages, deliberately decoupling outlier robustness (for
/// <c>Center</c>/<c>Radius</c>) from shape measurement (for <c>Points</c>/<c>Circularity</c>) since
/// the two have conflicting needs — see the Execute body for why. (1) An outlier-resistant seed
/// from exhaustive 3-point combinations, scored by least median of squares. (2) A data-adaptive
/// (MAD-based) inlier threshold around that seed, refit via algebraic least-squares (Kasa) — this
/// is <c>Center</c>/<c>Radius</c>. (3) <c>Points</c>/<c>Circularity</c> come from the closest
/// <c>Consensus</c> fraction of hits to that fitted circle, independent of stage 2's inlier set.
/// Optionally produces an annotated debug image (stripes, per-stripe edge points colored by
/// consensus membership, and the fitted circle) for wiring into <see cref="SaveImageOperator"/>.
/// </summary>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#circlefit">Operator reference</seealso>
public class CircleFitOperator : IOperatorType
{
    /// <inheritdoc/>
    public string TypeName => "CircleFit";
    /// <inheritdoc/>
    public string Category => "Detection";
    /// <inheritdoc/>
    public string Icon => "circle-fit";

    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "Image",            Label = "Image",             ConnectableType = typeof(Mat) },
        new() { Name = "CenterX",          Label = "Center X",          Type = ParameterType.Double, ConnectableType = typeof(double), DefaultValue = 0.0 },
        new() { Name = "CenterY",          Label = "Center Y",          Type = ParameterType.Double, ConnectableType = typeof(double), DefaultValue = 0.0 },
        new() { Name = "RadiusMin",        Label = "Radius Min",        Type = ParameterType.Double, ConnectableType = typeof(double), DefaultValue = 10.0, Min = 0.0 },
        new() { Name = "RadiusMax",        Label = "Radius Max",        Type = ParameterType.Double, ConnectableType = typeof(double), DefaultValue = 50.0, Min = 0.0 },
        new() { Name = "StripeCount",      Label = "Stripe Count",      Type = ParameterType.Int,    DefaultValue = 12,             Min = 3.0 },
        new() { Name = "StripeWidth",      Label = "Stripe Width",      Type = ParameterType.Int,    DefaultValue = 10,             Min = 1.0 },
        new() { Name = "FilterSize",       Label = "Filter Size",       Type = ParameterType.Int,    DefaultValue = 5,              Min = 2.0 },
        new() { Name = "Threshold",        Label = "Threshold",         Type = ParameterType.Enum,   DefaultValue = "Manual",       Options = ["Manual", "Auto"] },
        new() { Name = "ThresholdValue",   Label = "Threshold Value",   Type = ParameterType.Double, DefaultValue = 10.0,           Min = 0.0,
                ShowWhenParam = "Threshold", ShowWhenValues = ["Manual"] },
        new() { Name = "Polarity",         Label = "Polarity",          Type = ParameterType.Enum,   DefaultValue = "DarkToBright", Options = ["DarkToBright", "BrightToDark"] },
        new() { Name = "EdgeSelect",       Label = "Edge Select",       Type = ParameterType.Enum,   DefaultValue = "Strongest",    Options = ["Strongest", "First", "Last"] },
        new() { Name = "Consensus",        Label = "Consensus",         Type = ParameterType.Double, DefaultValue = 0.8,            Min = 0.1, Max = 1.0 },
        new() { Name = "MinCircularity",   Label = "Min Circularity",   Type = ParameterType.Double, DefaultValue = 0.5,            Min = 0.0, Max = 1.0 },
        new() { Name = "OutputDebugImage", Label = "Output Debug Image",Type = ParameterType.Bool,   DefaultValue = false },
    ];

    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts =>
    [
        new() { Name = "Center",      DataType = typeof(Point2f) },
        new() { Name = "Radius",      DataType = typeof(double) },
        new() { Name = "Circularity", DataType = typeof(double) },
        new() { Name = "Circles",     DataType = typeof(CircleSegment[]) },
        new() { Name = "Points",      DataType = typeof(Point2f[]) },
        new() { Name = "Found",       DataType = typeof(bool) },
        new() { Name = "DebugImage",  DataType = typeof(Mat), IsDisplayImage = true },
    ];

    private static readonly Scalar StripeColor    = new(180, 180, 180); // gray
    private static readonly Scalar ConsensusColor = new(0, 255, 0);     // green (BGR)
    private static readonly Scalar OutlierColor   = new(0, 0, 255);     // red   (BGR)
    private static readonly Scalar CircleColor    = new(255, 0, 0);     // blue  (BGR)

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        var image             = (Mat)parameters["Image"]!;
        double centerX        = Convert.ToDouble(parameters.GetValueOrDefault("CenterX")     ?? 0.0);
        double centerY        = Convert.ToDouble(parameters.GetValueOrDefault("CenterY")     ?? 0.0);
        double radiusMin      = Convert.ToDouble(parameters.GetValueOrDefault("RadiusMin")   ?? 10.0);
        double radiusMax      = Convert.ToDouble(parameters.GetValueOrDefault("RadiusMax")   ?? 50.0);
        int stripeCount       = Math.Max(3, Convert.ToInt32(parameters.GetValueOrDefault("StripeCount") ?? 12));
        int stripeWidth       = Math.Max(1, Convert.ToInt32(parameters.GetValueOrDefault("StripeWidth") ?? 10));
        int filterSize        = Math.Max(2, Convert.ToInt32(parameters.GetValueOrDefault("FilterSize")  ?? 5));
        var threshMode        = (string?)parameters.GetValueOrDefault("Threshold")               ?? "Manual";
        var threshVal         = Convert.ToDouble(parameters.GetValueOrDefault("ThresholdValue")  ?? 10.0);
        var polarity          = (string?)parameters.GetValueOrDefault("Polarity")                ?? "DarkToBright";
        var edgeSelect        = (string?)parameters.GetValueOrDefault("EdgeSelect")               ?? "Strongest";
        double consensus      = Math.Min(1.0, Math.Max(0.1, Convert.ToDouble(parameters.GetValueOrDefault("Consensus") ?? 0.8)));
        double minCircularity = Convert.ToDouble(parameters.GetValueOrDefault("MinCircularity")  ?? 0.5);
        bool outputDebugImage = parameters.GetValueOrDefault("OutputDebugImage") is true;

        if (image.Channels() != 1)
            throw new InvalidOperationException("CircleFit requires a single-channel (grayscale) image.");

        if (radiusMax <= radiusMin)
            return MakeEmpty(outputDebugImage ? BuildDebugImage(image, [], [], [], null) : null);

        double midRadius  = (radiusMin + radiusMax) / 2.0;
        double scanLength = radiusMax - radiusMin;

        // ── Per-spoke radial edge detection ───────────────────────────────────────
        // Spokes are evenly spaced around the full circle; each is a rotated stripe ROI
        // scanning radially outward from RadiusMin to RadiusMax at the estimated center.
        var spokeRois = new RoiDef[stripeCount];
        var hitPoints = new Point2f?[stripeCount];

        for (int k = 0; k < stripeCount; k++)
        {
            double phi        = k * 2.0 * Math.PI / stripeCount;
            double spokeCx     = centerX + midRadius * Math.Cos(phi);
            double spokeCy     = centerY + midRadius * Math.Sin(phi);
            double roiAngleDeg = -phi * 180.0 / Math.PI; // scan direction (ux,uy) = (cos φ, sin φ)

            var spokeRoi = new RoiDef(spokeCx, spokeCy, scanLength, stripeWidth, roiAngleDeg);
            spokeRois[k] = spokeRoi;

            var edges = FindStripeEdgesOperator.FindEdges(
                image, spokeRoi, filterSize, threshMode, threshVal, polarity,
                maxEdges: 1, edgeSelect: edgeSelect);

            if (edges.Count > 0)
                hitPoints[k] = edges[0].Point;
        }

        var hits = hitPoints
            .Select((p, k) => (spoke: k, point: p))
            .Where(t => t.point.HasValue)
            .Select(t => (t.spoke, point: t.point!.Value))
            .ToList();

        if (hits.Count < 3)
        {
            var debug = outputDebugImage ? BuildDebugImage(image, spokeRois, hitPoints, [], null) : null;
            return MakeEmpty(debug);
        }

        // ── Stage 1: robust seed via exhaustive minimal-subset RANSAC ────────────────────
        // An unweighted fit over every hit has no outlier resistance: a handful of grossly wrong
        // points (e.g. edges detected on an unrelated feature) can pull it off target. Instead,
        // exact-fit every 3-point combination from `hits` (cheap: StripeCount is small, and the
        // closed-form circumcenter avoids a MathNet solve per triple) and seed from whichever has
        // the smallest median squared residual across all hits (least median of squares — a fixed
        // ~50% breakdown point). A triple drawn from outliers fits almost nothing else and scores
        // poorly, so it naturally loses.
        var (seedCx, seedCy, seedR) = FindRobustSeed(hits);

        // ── Stage 2: adaptive-threshold inlier classification around the seed → robust Center/Radius ──
        // The seed alone can still sit slightly off; refit on whichever hits actually agree with
        // it. "Agree" is a data-adaptive threshold (median + 3 robust-sigma via MAD) rather than a
        // hardcoded pixel tolerance, since how tightly hits cluster depends on image noise/edge
        // sharpness, not a fixed constant. This determines Center/Radius only — it deliberately
        // does NOT feed Points/Circularity below, so it can be as aggressive about excluding
        // outliers as the data calls for without also stripping legitimate high-residual points
        // that are part of a genuinely non-circular shape (e.g. a square's corners look, purely
        // statistically, identical to a handful of outliers — there's no telling them apart from
        // residual magnitude alone).
        var seedResiduals = hits.Select(h => Math.Abs(Distance(h.point, seedCx, seedCy) - seedR)).ToList();
        double medianResidual = Median(seedResiduals);
        double mad = Median(seedResiduals.Select(r => Math.Abs(r - medianResidual)));
        double robustThreshold = medianResidual + 3.0 * 1.4826 * Math.Max(mad, 1e-9);

        var robustInliers = hits
            .Where(h => Math.Abs(Distance(h.point, seedCx, seedCy) - seedR) <= robustThreshold)
            .ToList();

        var (fitCx, fitCy, fitR) = robustInliers.Count >= 3
            ? FitCircleKasa([.. robustInliers.Select(h => h.point)])
            : (seedCx, seedCy, seedR);

        // ── Stage 3: Points/Circularity — closest Consensus fraction to the robust circle ───────
        int target = Math.Min(hits.Count, Math.Max(3, (int)Math.Round(consensus * hits.Count)));

        var kept = hits
            .Select(h => (h, residual: Math.Abs(Distance(h.point, fitCx, fitCy) - fitR)))
            .OrderBy(t => t.residual)
            .Take(target)
            .Select(t => t.h)
            .ToList();

        // ── Circularity: one minus the RMS radial error over the fitted radius ───
        double sumSq = kept.Sum(h => Math.Pow(Distance(h.point, fitCx, fitCy) - fitR, 2));
        double rmsResid = Math.Sqrt(sumSq / kept.Count);
        double circularity = fitR > 1e-6 ? Math.Max(0.0, 1.0 - rmsResid / fitR) : 0.0;

        bool found = kept.Count >= 3 && circularity >= minCircularity
                     && fitR >= radiusMin && fitR <= radiusMax;

        var center  = new Point2f((float)fitCx, (float)fitCy);
        var circles = found ? new[] { new CircleSegment(center, (float)fitR) } : Array.Empty<CircleSegment>();

        var keptSpokes = new HashSet<int>(kept.Select(h => h.spoke));
        Mat? debugImage = outputDebugImage
            ? BuildDebugImage(image, spokeRois, hitPoints, keptSpokes, (fitCx, fitCy, fitR))
            : null;

        return new Dictionary<string, object?>
        {
            ["Center"]      = found ? center : default(Point2f),
            ["Radius"]      = found ? fitR : 0.0,
            ["Circularity"] = circularity,
            ["Circles"]     = circles,
            ["Points"]      = kept.Select(h => h.point).ToArray(),
            ["Found"]       = found,
            ["DebugImage"]  = debugImage,
        };
    }

    private static Dictionary<string, object?> MakeEmpty(Mat? debugImage) => new()
    {
        ["Center"]      = default(Point2f),
        ["Radius"]      = 0.0,
        ["Circularity"] = 0.0,
        ["Circles"]     = Array.Empty<CircleSegment>(),
        ["Points"]      = Array.Empty<Point2f>(),
        ["Found"]       = false,
        ["DebugImage"]  = debugImage,
    };

    private static double Distance(Point2f p, double cx, double cy)
    {
        double dx = p.X - cx, dy = p.Y - cy;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        int mid = sorted.Length / 2;
        return sorted.Length % 2 == 0 ? (sorted[mid - 1] + sorted[mid]) / 2.0 : sorted[mid];
    }

    /// <summary>Algebraic least-squares (Kasa) circle fit through the given points.</summary>
    private static (double cx, double cy, double r) FitCircleKasa(IReadOnlyList<Point2f> points)
    {
        int n = points.Count;
        var a = Matrix<double>.Build.Dense(n, 3);
        var b = Vector<double>.Build.Dense(n);
        for (int i = 0; i < n; i++)
        {
            double x = points[i].X, y = points[i].Y;
            a[i, 0] = 2.0 * x;
            a[i, 1] = 2.0 * y;
            a[i, 2] = 1.0;
            b[i] = x * x + y * y;
        }

        var sol = a.QR().Solve(b);
        double cx = sol[0], cy = sol[1], c = sol[2];
        double r  = Math.Sqrt(Math.Max(0.0, c + cx * cx + cy * cy));
        return (cx, cy, r);
    }

    /// <summary>
    /// Computes the exact circle through three points via closed-form circumcenter (cheaper than
    /// a MathNet solve when called O(n³) times). Near-collinear triples are rejected rather than
    /// letting an unstable, enormous-radius circle into scoring.
    /// </summary>
    private static bool TryCircleFrom3Points(Point2f p1, Point2f p2, Point2f p3, out double cx, out double cy, out double r)
    {
        double x1 = p1.X, y1 = p1.Y;
        double x2 = p2.X, y2 = p2.Y;
        double x3 = p3.X, y3 = p3.Y;

        double d = 2.0 * (x1 * (y2 - y3) + x2 * (y3 - y1) + x3 * (y1 - y2));
        if (Math.Abs(d) < 1e-6)
        {
            cx = cy = r = 0.0;
            return false;
        }

        double s1 = x1 * x1 + y1 * y1;
        double s2 = x2 * x2 + y2 * y2;
        double s3 = x3 * x3 + y3 * y3;

        cx = (s1 * (y2 - y3) + s2 * (y3 - y1) + s3 * (y1 - y2)) / d;
        cy = (s1 * (x3 - x2) + s2 * (x1 - x3) + s3 * (x2 - x1)) / d;
        r  = Distance(p1, cx, cy);

        return !double.IsNaN(cx) && !double.IsInfinity(cx)
            && !double.IsNaN(cy) && !double.IsInfinity(cy)
            && !double.IsNaN(r)  && !double.IsInfinity(r) && r > 1e-6;
    }

    /// <summary>
    /// Finds an outlier-resistant seed circle by exact-fitting every 3-point combination of
    /// <paramref name="hits"/> (closed-form circumcenter, not a MathNet solve — this loop runs
    /// O(n³) times) and keeping the one with the smallest <b>median</b> squared residual across
    /// all hits (least median of squares) — a fixed ~50% breakdown point regardless of
    /// <c>Consensus</c>, unlike scoring against a fixed count of closest points, which only
    /// tolerates as many outliers as that count leaves room for. A triple drawn from outliers
    /// produces a circle almost nothing else agrees with, so it scores poorly and loses; a
    /// degenerate (near-collinear) triple is skipped outright rather than let an unstable
    /// enormous-radius circle into scoring.
    /// </summary>
    private static (double cx, double cy, double r) FindRobustSeed(IReadOnlyList<(int spoke, Point2f point)> hits)
    {
        double bestScore = double.PositiveInfinity;
        (double cx, double cy, double r) best = default;

        int n = hits.Count;
        int medianIndex = n / 2;
        for (int i = 0; i < n - 2; i++)
        for (int j = i + 1; j < n - 1; j++)
        for (int k = j + 1; k < n; k++)
        {
            if (!TryCircleFrom3Points(hits[i].point, hits[j].point, hits[k].point,
                                      out double cx, out double cy, out double r))
                continue;
            var candidate = (cx, cy, r);

            var sortedSq = hits
                .Select(h => Distance(h.point, candidate.cx, candidate.cy) - candidate.r)
                .Select(d => d * d)
                .OrderBy(sq => sq)
                .ToArray();
            double score = sortedSq[medianIndex];

            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return best;
    }

    /// <summary>
    /// Draws every spoke's stripe outline (gray), each detected edge point colored by consensus
    /// membership (green = kept inlier, red = rejected outlier), and the fitted circle (blue).
    /// </summary>
    private static Mat BuildDebugImage(
        Mat image, IReadOnlyList<RoiDef> spokeRois, IReadOnlyList<Point2f?> hitPoints,
        HashSet<int> keptSpokes, (double cx, double cy, double r)? circle)
    {
        var debug = new Mat();
        Cv2.CvtColor(image, debug, ColorConversionCodes.GRAY2BGR);

        for (int k = 0; k < spokeRois.Count; k++)
        {
            Cv2.Polylines(debug, new[] { RoiCorners(spokeRois[k]) }, isClosed: true, StripeColor,
                          thickness: 1, LineTypes.AntiAlias);

            if (hitPoints[k] is { } p)
            {
                var color = keptSpokes.Contains(k) ? ConsensusColor : OutlierColor;
                Cv2.Circle(debug, new Point((int)Math.Round(p.X), (int)Math.Round(p.Y)),
                           radius: 3, color, thickness: -1, LineTypes.AntiAlias);
            }
        }

        if (circle is { } c)
        {
            var center = new Point((int)Math.Round(c.cx), (int)Math.Round(c.cy));
            Cv2.Circle(debug, center, (int)Math.Round(c.r), CircleColor, thickness: 2, LineTypes.AntiAlias);
            Cv2.Circle(debug, center, radius: 3, CircleColor, thickness: -1, LineTypes.AntiAlias);
        }

        return debug;
    }

    /// <summary>Computes the four corners of a (possibly rotated) <see cref="RoiDef"/> rectangle.</summary>
    private static Point[] RoiCorners(RoiDef roi)
    {
        double theta = roi.Angle * Math.PI / 180.0;
        double ux = Math.Cos(theta), uy = -Math.Sin(theta);
        double vx = Math.Sin(theta), vy = Math.Cos(theta);
        double hw = roi.Width / 2.0, hh = roi.Height / 2.0;

        Point Corner(double sw, double sh) => new(
            (int)Math.Round(roi.CX + sw * hw * ux + sh * hh * vx),
            (int)Math.Round(roi.CY + sw * hw * uy + sh * hh * vy));

        return [Corner(-1, -1), Corner(1, -1), Corner(1, 1), Corner(-1, 1)];
    }
}
