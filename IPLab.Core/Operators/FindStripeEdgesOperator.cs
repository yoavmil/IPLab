using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using IPLab.Core.Spatial;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>One detected stripe edge with its center point, score, visual line, and polarity.</summary>
/// <param name="Point">The detected edge center in full-image coordinates.</param>
/// <param name="Score">The interpolated gradient response strength.</param>
/// <param name="Line">A line segment perpendicular to the stripe axis and centered on the edge.</param>
/// <param name="Polarity">The detected transition polarity: <c>DarkToBright</c> or <c>BrightToDark</c>.</param>
internal readonly record struct FindStripeEdge(Point2f Point, double Score, LineSegment2f Line, string Polarity);

/// <summary>Detects sub-pixel stripe edges within a rotated ROI by warping the ROI upright and averaging it into a 1D stripe profile. Outputs edge positions, scores, line segments, and polarity labels.</summary>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#findstripeedges">Operator reference</seealso>
public class FindStripeEdgesOperator : IOperatorType
{
    /// <inheritdoc/>
    public string TypeName => "FindStripeEdges";
    /// <inheritdoc/>
    public string Category => "Detection";
    /// <inheritdoc/>
    public string Icon => "stripe-edge";

    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "Image",          Label = "Image",           ConnectableType = typeof(Mat) },
        ..RoiParameters.Schema,
        new() { Name = "FilterSize",     Label = "Filter Size",     Type = ParameterType.Int,    DefaultValue = 5, Min = 2.0 },
        new() { Name = "Kernel",         Label = "Kernel",          Type = ParameterType.Enum,   DefaultValue = "Box", Options = ["Box", "Gaussian"] },
        new() { Name = "Threshold",      Label = "Threshold",       Type = ParameterType.Enum,   DefaultValue = "Manual", Options = ["Manual", "Auto"] },
        new() { Name = "ThresholdValue", Label = "Threshold Value", Type = ParameterType.Double, DefaultValue = 10.0, Min = 0.0,
                ShowWhenParam = "Threshold", ShowWhenValues = ["Manual"] },
        new() { Name = "Polarity",       Label = "Polarity",        Type = ParameterType.Enum,   DefaultValue = "Both", Options = ["Both", "DarkToBright", "BrightToDark"] },
        new() { Name = "MaxEdges",       Label = "Max Edges",       Type = ParameterType.Int,    DefaultValue = 1, Min = 1.0 },
    ];

    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts =>
    [
        new() { Name = "Points",   DataType = typeof(Point2f[]) },
        new() { Name = "Score",    DataType = typeof(double[]) },
        new() { Name = "Lines",    DataType = typeof(LineSegment2f[]) },
        new() { Name = "Polarity", DataType = typeof(string[]) },
        ..RoiParameters.OutputPorts,
    ];

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        var image      = (Mat)parameters["Image"]!;
        var filterSize = Convert.ToInt32(parameters.GetValueOrDefault("FilterSize")      ?? 5);
        var kernel     = (string?)parameters.GetValueOrDefault("Kernel")                 ?? "Box";
        var threshMode = (string?)parameters.GetValueOrDefault("Threshold")              ?? "Manual";
        var threshVal  = Convert.ToDouble(parameters.GetValueOrDefault("ThresholdValue") ?? 10.0);
        var polarity   = (string?)parameters.GetValueOrDefault("Polarity")               ?? "Both";
        var maxEdges   = Convert.ToInt32(parameters.GetValueOrDefault("MaxEdges")        ?? 1);

        var roi = RoiParameters.Extract(parameters);
        var edges = roi is null
            ? []
            : FindEdges(image, roi, filterSize, threshMode, threshVal, polarity, maxEdges, kernel: kernel);

        var outputs = new Dictionary<string, object?>
        {
            ["Points"] = edges.Select(e => e.Point).ToArray(),
            ["Score"] = edges.Select(e => e.Score).ToArray(),
            ["Lines"] = edges.Select(e => e.Line).ToArray(),
            ["Polarity"] = edges.Select(e => e.Polarity).ToArray(),
        };
        RoiParameters.AddToOutputs(outputs, parameters);
        return outputs;
    }

    /// <summary>Finds stripe edges directly from the source image without creating or executing an operator instance.</summary>
    internal static IReadOnlyList<FindStripeEdge> FindEdges(
        Mat image,
        RoiDef roi,
        int filterSize = 5,
        string threshold = "Manual",
        double thresholdValue = 10.0,
        string polarity = "Both",
        int maxEdges = 1,
        string edgeSelect = "Strongest",
        string kernel = "Box")
        => FindEdges(image, new[] { roi }, filterSize, threshold, thresholdValue, polarity, maxEdges, edgeSelect, kernel)[0];

    // Finds edges in several stripes that share Width, Height and Angle, each with its own centre, in one pass: the
    // image is cropped and converted once for all stripes, and the derivative kernel runs once over all profiles as
    // rows of one matrix.
    // Returns one edge list per stripe, in the order given.
    internal static IReadOnlyList<FindStripeEdge>[] FindEdges(
        Mat image,
        IReadOnlyList<RoiDef> stripes,
        int filterSize,
        string threshold,
        double thresholdValue,
        string polarity,
        int maxEdges,
        string edgeSelect,
        string kernel)
    {
        if (image.Channels() != 1)
            throw new InvalidOperationException("FindStripeEdges requires a single-channel (grayscale) image.");

        var results = new IReadOnlyList<FindStripeEdge>[stripes.Count];
        for (int k = 0; k < results.Length; k++)
            results[k] = Array.Empty<FindStripeEdge>();

        if (stripes.Count == 0 || stripes[0].Width <= 0 || stripes[0].Height <= 0 || maxEdges <= 0)
            return results;

        int w = (int)Math.Round(stripes[0].Width);
        int h = (int)Math.Round(stripes[0].Height);
        if (w <= 0 || h <= 0)
            return results;

        filterSize = Math.Min(Math.Max(2, w / 2), Math.Max(2, filterSize));
        if ((filterSize & 1) == 1)
            filterSize--;
        filterSize = Math.Max(2, filterSize);
        int half = filterSize / 2;

        double theta = stripes[0].Angle * Math.PI / 180.0;
        double ux = Math.Cos(theta);
        double uy = -Math.Sin(theta);
        double vx = Math.Sin(theta);
        double vy =  Math.Cos(theta);

        var profiles = BuildProfiles(image, stripes, w, h, ux, uy, vx, vy, out var found);
        if (profiles is null)
            return results;

        // grad[k·w + i] is stripe k's derivative response at profile position i − 0.5 for both kernels.
        // Peaks are searched for i in [searchLo, searchHi): each candidate needs both parabola
        // neighbours to be real responses. The box kernel is only valid `half` samples in from the
        // ends; the Gaussian response is valid for every i ≥ 1 because its smoothing already
        // handled the borders.
        var grad = kernel == "Gaussian"
            ? GaussianGradient(profiles, stripes.Count, w, half)
            : BoxGradient(profiles, stripes.Count, w, filterSize, half);
        int searchLo = kernel == "Gaussian" ? 2 : half + 1;
        int searchHi = kernel == "Gaussian" ? w - 1 : w - half - 1;

        double halfW = (w - 1) / 2.0;
        double halfH = (h - 1) / 2.0;
        var response = new double[w];

        for (int k = 0; k < stripes.Count; k++)
        {
            if (!found[k])
                continue;

            int row = k * w;
            for (int i = 0; i < w; i++)
            {
                double g = grad[row + i];
                response[i] = polarity switch
                {
                    "DarkToBright" => g > 0 ? g : 0.0,
                    "BrightToDark" => g < 0 ? -g : 0.0,
                    _              => Math.Abs(g),
                };
            }

            double thresholdValueToUse = threshold == "Auto" ? OtsuThreshold(response) : thresholdValue;

            var peaks = new List<(double col, double strength, int gradIndex)>();
            for (int i = searchLo; i < searchHi; i++)
            {
                if (!(response[i] > response[i - 1] && response[i] >= response[i + 1])) continue;

                double y0 = response[i - 1], y1 = response[i], y2 = response[i + 1];
                double denom    = y0 - 2.0 * y1 + y2;
                bool   curved   = Math.Abs(denom) > 1e-6;
                double dx       = curved ? (y0 - y2) / (2.0 * denom) : 0.0;
                double strength = curved ? y1 - (y2 - y0) * (y2 - y0) / (8.0 * denom) : y1;

                if (strength <= thresholdValueToUse) continue;

                double edgeCol = i - 0.5 + Math.Min(0.5, Math.Max(-0.5, dx));
                peaks.Add((edgeCol, strength, i));
            }

            Comparison<(double col, double strength, int gradIndex)> sorter = edgeSelect switch
            {
                "First" => (a, b) => a.col.CompareTo(b.col),
                "Last"  => (a, b) => b.col.CompareTo(a.col),
                _       => (a, b) => b.strength.CompareTo(a.strength),
            };
            peaks.Sort(sorter);
            if (peaks.Count > maxEdges)
                peaks.RemoveRange(maxEdges, peaks.Count - maxEdges);

            var stripe = stripes[k];
            var edges = new FindStripeEdge[peaks.Count];
            for (int idx = 0; idx < peaks.Count; idx++)
            {
                var (col, strength, gradIndex) = peaks[idx];

                double s = col - halfW;
                double imgX = stripe.CX + s * ux;
                double imgY = stripe.CY + s * uy;

                var point = new Point2f((float)imgX, (float)imgY);
                var line = new LineSegment2f(
                    new Point2f((float)(imgX - halfH * vx), (float)(imgY - halfH * vy)),
                    new Point2f((float)(imgX + halfH * vx), (float)(imgY + halfH * vy)));
                var detectedPolarity = grad[row + gradIndex] > 0 ? "DarkToBright" : "BrightToDark";
                edges[idx] = new FindStripeEdge(point, strength, line, detectedPolarity);
            }
            results[k] = edges;
        }

        return results;
    }

    // Otsu threshold of one response profile, computed on its 8-bit conversion.
    private static double OtsuThreshold(double[] response)
    {
        using var responseMat = new Mat(1, response.Length, MatType.CV_64F);
        responseMat.SetArray(response);
        using var resp8u = new Mat();
        responseMat.ConvertTo(resp8u, MatType.CV_8U);
        using var dummy = new Mat();
        return Cv2.Threshold(resp8u, dummy, 0, 255, ThresholdTypes.Otsu | ThresholdTypes.Binary);
    }

    // Box-difference derivative of each profile row: mean of the `half` samples right of i − 0.5 minus the
    // mean of the `half` samples left of it, with zero padding beyond the profile ends.
    private static double[] BoxGradient(double[] profiles, int rows, int w, int filterSize, int half)
    {
        var k = new double[filterSize];
        for (int j = 0; j < half; j++) k[j] = -1.0 / half;
        for (int j = half; j < filterSize; j++) k[j] = 1.0 / half;

        using var kmat = new Mat(1, filterSize, MatType.CV_64F);
        kmat.SetArray(k);
        using var profileMat = new Mat(rows, w, MatType.CV_64F);
        profileMat.SetArray(profiles);
        using var gradMat = new Mat();
        Cv2.Filter2D(profileMat, gradMat, MatType.CV_64F, kmat,
                     anchor: new Point(half, 0), borderType: BorderTypes.Constant);
        gradMat.GetArray(out double[] grad);
        return grad;
    }

    // Gaussian-derivative caliper response of each profile row: the profile is smoothed with a
    // normalized Gaussian of σ = half / 3 truncated at ±half, using replicated profile ends (reflected ends
    // would mirror an edge a few pixels from the border onto itself and cancel it). The response at
    // position i − 0.5 is (s[i] − s[i−1]) / G0 with G0 = 1 / (σ√(2π)), so an ideal step of height A gives a
    // peak of about A and the threshold is in gray levels. Entry 0 has no left sample and is set to 0.
    private static double[] GaussianGradient(double[] profiles, int rows, int w, int half)
    {
        double sigma = half / 3.0;

        var k = new double[2 * half + 1];
        double sum = 0.0;
        for (int j = -half; j <= half; j++)
        {
            k[j + half] = Math.Exp(-(j * j) / (2.0 * sigma * sigma));
            sum += k[j + half];
        }
        for (int j = 0; j < k.Length; j++) k[j] /= sum;

        using var kmat = new Mat(1, k.Length, MatType.CV_64F);
        kmat.SetArray(k);
        using var profileMat = new Mat(rows, w, MatType.CV_64F);
        profileMat.SetArray(profiles);
        using var smooth = new Mat();
        Cv2.Filter2D(profileMat, smooth, MatType.CV_64F, kmat,
                     anchor: new Point(half, 0), borderType: BorderTypes.Replicate);
        smooth.GetArray(out double[] s);

        double g0 = 1.0 / (sigma * Math.Sqrt(2.0 * Math.PI));
        var grad = new double[s.Length];
        for (int r = 0; r < rows; r++)
        for (int i = r * w + 1; i < (r + 1) * w; i++)
            grad[i] = (s[i] - s[i - 1]) / g0;
        return grad;
    }

    // Profiles of the stripes' w × h sampling grids, one row of w values per stripe. Sample (i, j) of a stripe sits
    // at (CX, CY) + (i − (w−1)/2)·u + (j − (h−1)/2)·v, and profile[i] is the mean of column i. The bounding box of
    // all grids is cropped and converted to float once, each grid is warped upright with bilinear interpolation,
    // and each stripe's rows are averaged. OpenCV rounds each sample position to 1/32 px, so edges can move by up
    // to about 0.02 px against exact bilinear sampling. Where a grid reaches outside the image, a mask of ones is
    // warped the same way with a zero border, so each column is the mean of its in-image samples;
    // columns with no in-image sample are filled from their neighbours. found[k] is false for a stripe that misses
    // the image entirely; returns null when every stripe does.
    private static double[]? BuildProfiles(
        Mat image,
        IReadOnlyList<RoiDef> stripes,
        int w,
        int h,
        double ux,
        double uy,
        double vx,
        double vy,
        out bool[] found)
    {
        int count = stripes.Count;
        found = new bool[count];
        double halfW = (w - 1) / 2.0;
        double halfH = (h - 1) / 2.0;

        // Sample (i, j) of stripe k is at x = ox[k] + ux·i + vx·j, y = oy[k] + uy·i + vy·j.
        var ox = new double[count];
        var oy = new double[count];
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        for (int k = 0; k < count; k++)
        {
            ox[k] = stripes[k].CX - halfW * ux - halfH * vx;
            oy[k] = stripes[k].CY - halfW * uy - halfH * vy;
            for (int corner = 0; corner < 4; corner++)
            {
                double i = (corner & 1) == 0 ? 0 : w - 1;
                double j = (corner & 2) == 0 ? 0 : h - 1;
                double x = ox[k] + ux * i + vx * j;
                double y = oy[k] + uy * i + vy * j;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            }
        }

        if (maxX < 0 || maxY < 0 || minX > image.Width - 1 || minY > image.Height - 1)
            return null;
        bool inside = minX >= 0 && minY >= 0 && maxX <= image.Width - 1 && maxY <= image.Height - 1;

        int left   = (int)Math.Floor(Math.Max(0, minX));
        int top    = (int)Math.Floor(Math.Max(0, minY));
        int right  = Math.Min(image.Width - 1, (int)Math.Floor(Math.Min(image.Width - 1, maxX)) + 1);
        int bottom = Math.Min(image.Height - 1, (int)Math.Floor(Math.Min(image.Height - 1, maxY)) + 1);

        using var crop = new Mat(image, new Rect(left, top, right - left + 1, bottom - top + 1));
        int depth = image.Depth();
        using var converted = depth == MatType.CV_32F || depth == MatType.CV_64F ? null : new Mat();
        if (converted is not null)
            crop.ConvertTo(converted, MatType.CV_32F);
        var src = converted ?? crop;

        // Each stripe is warped into its own h-row block of one patch: sample (i, j) of stripe k becomes
        // patch pixel (i, k·h + j). The blocks are sub-matrices of the patch, so WarpAffine writes into them in place.
        var size = new Size(w, h);
        const InterpolationFlags flags = InterpolationFlags.Linear | InterpolationFlags.WarpInverseMap;
        using var patch = new Mat(count * h, w, src.Type());
        using var weight = inside ? null : new Mat(count * h, w, MatType.CV_32F);
        using var ones = inside ? null : new Mat(src.Size(), MatType.CV_32F, Scalar.All(1));
        using var m = new Mat(2, 3, MatType.CV_64F);
        for (int k = 0; k < count; k++)
        {
            m.SetArray(new[] { ux, vx, ox[k] - left, uy, vy, oy[k] - top });
            using var block = patch.RowRange(k * h, (k + 1) * h);
            Cv2.WarpAffine(src, block, m, size, flags, BorderTypes.Constant, Scalar.All(0));
            if (weight is null)
                continue;
            using var weightBlock = weight.RowRange(k * h, (k + 1) * h);
            Cv2.WarpAffine(ones!, weightBlock, m, size, flags, BorderTypes.Constant, Scalar.All(0));
        }

        var profiles = new double[count * w];
        var values = new double[w];
        var valid = new bool[w];
        using var reduced = new Mat();
        using var weightReduced = new Mat();
        for (int k = 0; k < count; k++)
        {
            using var block = patch.RowRange(k * h, (k + 1) * h);
            if (weight is null)
            {
                Cv2.Reduce(block, reduced, ReduceDimension.Row, ReduceTypes.Avg, MatType.CV_64F);
                reduced.GetArray(out double[] mean);
                Array.Copy(mean, 0, profiles, k * w, w);
                found[k] = true;
                continue;
            }

            using var weightBlock = weight.RowRange(k * h, (k + 1) * h);
            Cv2.Reduce(block, reduced, ReduceDimension.Row, ReduceTypes.Sum, MatType.CV_64F);
            Cv2.Reduce(weightBlock, weightReduced, ReduceDimension.Row, ReduceTypes.Sum, MatType.CV_64F);
            reduced.GetArray(out double[] sum);
            weightReduced.GetArray(out double[] weightSum);
            for (int i = 0; i < w; i++)
            {
                valid[i] = weightSum[i] > 1e-6;
                values[i] = valid[i] ? sum[i] / weightSum[i] : 0.0;
            }
            if (!FillGaps(values, valid))
                continue;
            Array.Copy(values, 0, profiles, k * w, w);
            found[k] = true;
        }

        return Array.IndexOf(found, true) < 0 ? null : profiles;
    }

    // Fills invalid entries by linear interpolation between the nearest valid neighbours, and copies the first
    // and last valid values outward. Returns false when no entry is valid.
    private static bool FillGaps(double[] values, bool[] valid)
    {
        int firstValid = Array.IndexOf(valid, true);
        if (firstValid < 0)
            return false;

        for (int i = 0; i < firstValid; i++)
            values[i] = values[firstValid];

        int lastValid = firstValid;
        for (int i = firstValid + 1; i < values.Length; i++)
        {
            if (!valid[i])
                continue;

            for (int k = lastValid + 1; k < i; k++)
            {
                double alpha = (double)(k - lastValid) / (i - lastValid);
                values[k] = values[lastValid] + (values[i] - values[lastValid]) * alpha;
            }
            lastValid = i;
        }

        for (int i = lastValid + 1; i < values.Length; i++)
            values[i] = values[lastValid];

        return true;
    }
}
