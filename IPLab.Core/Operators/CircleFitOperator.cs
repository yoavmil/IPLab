using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using MathNet.Numerics.LinearAlgebra;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>
/// Finds a sub-pixel circle around an estimated center by sampling <c>StripeCount</c> radial
/// edge-detection stripes between <c>RadiusMin</c> and <c>RadiusMax</c>, then fitting a circle to
/// the detected edge points via an algebraic least-squares (Kasa) fit with iterative consensus
/// trimming. Outputs the fitted center, radius, and a circularity score — one minus the RMS
/// radial error of the inlier points divided by the fitted radius.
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

        // ── Two-pass consensus fit: initial fit, then refine on the closest Consensus fraction ──
        int target = Math.Min(hits.Count, Math.Max(3, (int)Math.Round(consensus * hits.Count)));

        var (v1Cx, v1Cy, v1R) = FitCircleKasa([.. hits.Select(h => h.point)]);

        var core = hits
            .Select(h => (h, residual: Math.Abs(Distance(h.point, v1Cx, v1Cy) - v1R)))
            .OrderBy(t => t.residual)
            .Take(target)
            .Select(t => t.h)
            .ToList();

        var (fitCx, fitCy, fitR) = FitCircleKasa([.. core.Select(h => h.point)]);

        double SqResidual(Point2f p)
        {
            double d = Distance(p, fitCx, fitCy) - fitR;
            return d * d;
        }

        // ── Greedily re-admit non-core spokes that don't raise the mean-square error ─────
        // Candidates are tried in ascending residual order, so the first rejection (squared
        // residual above the running mean-square) means every later candidate would fail too.
        var coreSpokes = new HashSet<int>(core.Select(h => h.spoke));
        var candidates = hits
            .Where(h => !coreSpokes.Contains(h.spoke))
            .Select(h => (h, sq: SqResidual(h.point)))
            .OrderBy(t => t.sq);

        var kept = new List<(int spoke, Point2f point)>(core);
        double sumSq = core.Sum(h => SqResidual(h.point));

        foreach (var (h, sq) in candidates)
        {
            if (sq > sumSq / kept.Count)
                break;
            kept.Add(h);
            sumSq += sq;
        }

        // ── Circularity: one minus the RMS radial error over the fitted radius ───
        double rmsResid = Math.Sqrt(sumSq / kept.Count);
        double circularity = fitR > 1e-6 ? Math.Max(0.0, 1.0 - rmsResid / fitR) : 0.0;

        bool found = kept.Count >= 3 && circularity >= minCircularity;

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
