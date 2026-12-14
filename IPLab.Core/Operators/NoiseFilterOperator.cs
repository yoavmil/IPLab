using IPLab.Core.Interfaces;
using IPLab.Core.Models;
using OpenCvSharp;

namespace IPLab.Core.Operators;

/// <summary>Reduces image noise with a Gaussian or median filter, with optional ROI support.</summary>
/// <seealso href="https://docs.opencv.org/4.x/d4/d86/group__imgproc__filter.html#gaabe8c836e97159a9193fb0b11ac52cf1">OpenCV: GaussianBlur</seealso>
/// <seealso href="https://docs.opencv.org/4.x/d4/d86/group__imgproc__filter.html#ga564869aa33e58769b4469101aac458f9">OpenCV: medianBlur</seealso>
/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#noisefilter">Operator reference</seealso>
public class NoiseFilterOperator : IOperatorType
{
    /// <inheritdoc/>
    public string TypeName => "NoiseFilter";
    /// <inheritdoc/>
    public string Category => "Filters";
    /// <inheritdoc/>
    public string Icon     => "blur";

    /// <inheritdoc/>
    public IReadOnlyList<ParameterDescriptor> ParameterSchema =>
    [
        new() { Name = "Image",      Label = "Image",       ConnectableType = typeof(Mat) },
        new() { Name = "Method",     Label = "Method",      Type = ParameterType.Enum,   DefaultValue = "Gaussian", Options = ["Gaussian", "Median"] },
        new() { Name = "KernelSize", Label = "Kernel Size", Type = ParameterType.Int,    DefaultValue = 5, Min = 1 },
        new() { Name = "Sigma",      Label = "Sigma",       Type = ParameterType.Double, DefaultValue = 0.0, Min = 0.0,
                ShowWhenParam = "Method", ShowWhenValues = ["Gaussian"] },
        ..RoiParameters.Schema,
    ];

    /// <inheritdoc/>
    public IReadOnlyList<OutputPortDescriptor> OutputPorts => [new() { Name = "Image", DataType = typeof(Mat), IsDisplayImage = true }, ..RoiParameters.OutputPorts];

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Execute(IReadOnlyDictionary<string, object?> parameters)
    {
        var image  = (Mat)parameters["Image"]!;
        var method = (string?)parameters.GetValueOrDefault("Method")              ?? "Gaussian";
        var size   = Convert.ToInt32(parameters.GetValueOrDefault("KernelSize")   ?? 5);
        var sigma  = Convert.ToDouble(parameters.GetValueOrDefault("Sigma")       ?? 0.0);

        Func<Mat, Mat> filter = method switch
        {
            "Gaussian" => GaussianFilter(size, sigma),
            "Median"   => MedianFilter(image, size),
            _          => throw new ArgumentOutOfRangeException(nameof(parameters), $"Unknown Method '{method}'; expected Gaussian or Median."),
        };

        var result = RoiParameters.ApplyImageFilter(image, parameters, filter);

        var outputs = new Dictionary<string, object?> { ["Image"] = result };
        RoiParameters.AddToOutputs(outputs, parameters);
        return outputs;
    }

    private static Func<Mat, Mat> GaussianFilter(int size, double sigma)
    {
        if (size  < 1) throw new ArgumentOutOfRangeException("parameters", "KernelSize must be >= 1 for the Gaussian method.");
        if (sigma < 0) throw new ArgumentOutOfRangeException("parameters", "Sigma must be >= 0.");
        size = MakeOdd(size);
        return src => { var r = new Mat(); Cv2.GaussianBlur(src, r, new Size(size, size), sigma); return r; };
    }

    private static Func<Mat, Mat> MedianFilter(Mat image, int size)
    {
        if (size < 3) throw new ArgumentOutOfRangeException("parameters", "KernelSize must be >= 3 for the Median method.");
        size = MakeOdd(size);
        // OpenCV only supports apertures larger than 5 on 8-bit images.
        if (image.Depth() != MatType.CV_8U && size > 5)
            throw new InvalidOperationException(
                $"Median with KernelSize {size} requires an 8-bit image; 16-bit and float images support only 3 and 5.");
        return src => { var r = new Mat(); Cv2.MedianBlur(src, r, size); return r; };
    }

    // Both OpenCV filters need an odd aperture; an even KernelSize is rounded up.
    private static int MakeOdd(int size) => size % 2 == 0 ? size + 1 : size;
}
