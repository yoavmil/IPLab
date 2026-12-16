using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>
/// Simultaneously corrects lens distortion, camera rotation, and perspective tilt in a single
/// bilinear warp pass, using a corner-correspondence calibration file produced by
/// <see cref="DistortionCalibrationOperator"/>. All three geometric errors are absorbed from the
/// stored corner correspondences — no camera model or distortion coefficients are needed.
/// The output is axis-aligned (checkerboard axes map to image axes), with black fill where
/// calibration coverage is absent.
/// </summary>
/// <remarks>
/// The dense warp maps are expensive to build, so they are cached and rebuilt only when the
/// calibration file (path or last-write time) or the input image size changes.
/// <see cref="ICacheInvalidationProvider"/> surfaces the file's last-write time to
/// <see cref="Runtime.FlowEx"/> so the run-level cache re-executes when the file is overwritten.
/// </remarks>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#undistort">Operator reference</seealso>
public class UndistortOperator : IOperatorType, ICacheInvalidationProvider
{
    /// <inheritdoc/>
    public string TypeName => "Undistort";
    /// <inheritdoc/>
    public string Category => "Calibration";
    /// <inheritdoc/>
    public string Icon     => "calibration";

    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "Image",         Label = "Image",            ConnectableType = typeof(Mat) },
        new() { Name = "CalibFilePath", Label = "Calibration File", Type = ParameterType.FilePath, ConnectableType = typeof(string) },
    ];

    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts =>
    [
        new() { Name = "Image", DataType = typeof(Mat), IsDisplayImage = true },
    ];

    // Remap tables for one calibration file version and image size. One operator instance serves concurrent
    // Execute calls, so a call leases the tables under _gate and releases them after its Remap. Replacing the
    // cached entry retires the old one; whoever drops a retired entry's last lease disposes it, so no call ever
    // remaps with tables another call has disposed.
    private sealed class WarpMaps(string path, long mtime, int width, int height, Mat map1, Mat map2)
    {
        public string Path   { get; } = path;
        public long   Mtime  { get; } = mtime;
        public int    Width  { get; } = width;
        public int    Height { get; } = height;
        public Mat    Map1   { get; } = map1;
        public Mat    Map2   { get; } = map2;
        public int    Leases;
        public bool   Retired;

        public void Dispose()
        {
            Map1.Dispose();
            Map2.Dispose();
        }
    }

    private readonly object _gate = new();
    private WarpMaps? _maps;

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        if (parameters.GetValueOrDefault("Image") is not Mat image || image.Empty())
            throw new ArgumentException("Undistort requires an input image.");

        var path = parameters.GetValueOrDefault("CalibFilePath") as string;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new ArgumentException($"Undistort requires an existing calibration file. Path: '{path}'.");

        long mtime = File.GetLastWriteTimeUtc(path).Ticks;
        var maps   = AcquireMaps(path!, mtime, image.Width, image.Height);
        try
        {
            var dst = new Mat();
            Cv2.Remap(image, dst, maps.Map1, maps.Map2, InterpolationFlags.Linear, BorderTypes.Constant);
            return new Dictionary<string, object?> { ["Image"] = dst };
        }
        finally
        {
            ReleaseMaps(maps);
        }
    }

    private void ReleaseMaps(WarpMaps maps)
    {
        lock (_gate)
        {
            if (--maps.Leases == 0 && maps.Retired)
                maps.Dispose();
        }
    }

    // Returns the cached maps with one more lease, rebuilding them first when the calibration file, its
    // last-write time or the image size differs from the cached entry.
    private WarpMaps AcquireMaps(string path, long mtime, int width, int height)
    {
        lock (_gate)
        {
            if (_maps is not null &&
                _maps.Path  == path  && _maps.Mtime  == mtime &&
                _maps.Width == width && _maps.Height == height)
            {
                _maps.Leases++;
                return _maps;
            }

            var data = CalibrationHelpers.Load(path);
            if (data.ImageWidth > 0 && data.ImageHeight > 0 &&
                (data.ImageWidth != width || data.ImageHeight != height))
                throw new ArgumentException(
                    $"Image size {width}×{height} does not match calibration size " +
                    $"{data.ImageWidth}×{data.ImageHeight}.");

            if (data.Corners.Count == 0)
                throw new InvalidDataException("Calibration file contains no corner data.");

            // Build corner map (col, row) → image position and fill sparse gaps.
            Dictionary<(int Col, int Row), Point2f> cornerMap;
            try
            {
                cornerMap = data.Corners.ToDictionary(
                    c => (c.Col, c.Row),
                    c => new Point2f((float)c.ImgX, (float)c.ImgY));
            }
            catch (ArgumentException ex)
            {
                throw new InvalidDataException(
                    "Calibration matrix must be non-empty: duplicate (col, row) corner entries found in calibration file.", ex);
            }

            // Need at least a 2×2 arrangement (4 corners) to form one bilinear cell.
            if (cornerMap.Count < 4)
                throw new InvalidDataException(
                    "Calibration matrix must be non-empty: at least 4 distinct grid corners are required " +
                    $"for bilinear interpolation (file contains {cornerMap.Count}).");

            if (data.Pitch <= 0f)
                throw new InvalidDataException(
                    "Calibration file is outdated (missing precomputed pitch). " +
                    "Re-run DistortionCalibration to regenerate it.");

            float pitch   = data.Pitch;
            float ax      = (float)(data.AnchorX * width);
            float ay      = (float)(data.AnchorY * height);
            float meanCol = data.MeanCol;
            float meanRow = data.MeanRow;

            // For each output pixel, compute the fractional grid coordinate, find the
            // enclosing grid cell, and bilinear-blend the four corner source positions.
            var map1 = new Mat(height, width, MatType.CV_32FC1);
            var map2 = new Mat(height, width, MatType.CV_32FC1);
            var idx1 = map1.GetGenericIndexer<float>();
            var idx2 = map2.GetGenericIndexer<float>();

            for (int oy = 0; oy < height; oy++)
            for (int ox = 0; ox < width; ox++)
            {
                // Map output pixel to fractional grid coordinate.
                // J is up (positive J = up in grid = decreasing image Y).
                float colF = (ox - ax) / pitch + meanCol;
                float rowF = (ay - oy) / pitch + meanRow;

                int   c0 = (int)Math.Floor(colF);
                int   r0 = (int)Math.Floor(rowF);
                float u  = colF - c0;
                float v  = rowF - r0;

                if (!cornerMap.TryGetValue((c0,     r0),     out var p00) ||
                    !cornerMap.TryGetValue((c0 + 1, r0),     out var p10) ||
                    !cornerMap.TryGetValue((c0,     r0 + 1), out var p01) ||
                    !cornerMap.TryGetValue((c0 + 1, r0 + 1), out var p11))
                {
                    // Sentinel: well outside image bounds → Remap + BorderTypes.Constant → black.
                    idx1[oy, ox] = -100f;
                    idx2[oy, ox] = -100f;
                    continue;
                }

                float wu = 1f - u, wv = 1f - v;
                idx1[oy, ox] = wu * wv * p00.X + u * wv * p10.X + wu * v * p01.X + u * v * p11.X;
                idx2[oy, ox] = wu * wv * p00.Y + u * wv * p10.Y + wu * v * p01.Y + u * v * p11.Y;
            }

            var replaced = _maps;
            _maps = new WarpMaps(path, mtime, width, height, map1, map2) { Leases = 1 };
            if (replaced is not null)
            {
                replaced.Retired = true;
                if (replaced.Leases == 0)
                    replaced.Dispose();
            }
            return _maps;
        }
    }

    /// <inheritdoc/>
    public IEnumerable<KeyValuePair<string, object?>> GetCacheTokens(IReadOnlyDictionary<string, object?> parameters)
    {
        var path  = parameters.GetValueOrDefault("CalibFilePath") as string;
        long mtime = !string.IsNullOrWhiteSpace(path) && File.Exists(path)
            ? File.GetLastWriteTimeUtc(path).Ticks
            : 0L;
        yield return new KeyValuePair<string, object?>("__calibFileMtime", mtime);
    }
}
