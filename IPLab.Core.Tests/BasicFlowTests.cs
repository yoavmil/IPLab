using IPLab.Core.Models;
using IPLab.Core.Operators;
using IPLab.Core.Runtime;
using IPLab.Core.Serialization;
using OpenCvSharp;

namespace IPLab.Core.Tests;

public class BasicFlowTests
{
    [Fact]
    public async Task LoadImage_OutputPorts_ReflectImageDimensions()
    {
        var path = Path.Combine(Path.GetTempPath(), "iplab-test-loadimage-ports.png");
        using (var mat = new Mat(60, 80, MatType.CV_8UC3, Scalar.All(128)))
            Cv2.ImWrite(path, mat);

        try
        {
            var flow = new FlowDef(
            [
                new Operator
                {
                    Id           = "O1",
                    DisplayName  = "Input",
                    Type         = new LoadImageOperator(),
                    Parameters   = [new ParameterValue { Name = "FilePaths", Value = new string[] { path } }],
                    Dependencies = []
                }
            ]);

            var executor = new FlowEx(flow);
            await executor.RunAllAsync();

            var result = executor.IntermediateResults["O1"] as Dictionary<string, object?>;
            Assert.NotNull(result);
            Assert.Equal(80,   result["Width"]);
            Assert.Equal(60,   result["Height"]);
            Assert.Equal(3,    result["Channels"]);
            Assert.Equal("U8", result["Depth"]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    // FilePaths points nowhere on purpose — Mode="Mat" must fully bypass the file path.
    [Fact]
    public async Task LoadImage_FromSavedFlow_SwitchedToMatModeByCode_NeverTouchesDisk()
    {
        var flowPath = Path.Combine(AppContext.BaseDirectory, "TestFlows", "load_image_from_mat.ipl");
        var json     = await File.ReadAllTextAsync(flowPath);
        var flow     = FlowDefSerializer.Deserialize(json, OperatorRegistry.CreateDefault());

        using var source = new Mat(30, 40, MatType.CV_8UC3, new Scalar(10, 20, 30));

        var loadImage = flow.Def.Operators.First(o => o.Type.TypeName == "LoadImage");
        loadImage.Parameters.Set(new ParameterValue { Name = "Mode", Value = "Mat" });
        loadImage.Parameters.Set(new ParameterValue { Name = "Mat",  Value = source });

        var executor = new FlowEx(flow.Def);
        await executor.RunAllAsync();

        Assert.Equal(OperatorStatus.Success, executor.Statuses["O1"]);
        Assert.Equal(OperatorStatus.Success, executor.Statuses["O2"]);

        var loadResult = executor.IntermediateResults["O1"] as Dictionary<string, object?>;
        Assert.NotNull(loadResult);
        Assert.Equal(40, loadResult["Width"]);
        Assert.Equal(30, loadResult["Height"]);
        Assert.Null(loadResult["FilePath"]);

        var invertResult = executor.IntermediateResults["O2"] as Dictionary<string, object?>;
        using var inverted = invertResult?["Image"] as Mat;
        Assert.NotNull(inverted);
        var pixel = inverted.At<Vec3b>(0, 0);
        Assert.Equal(245, pixel.Item0); // 255 - 10
        Assert.Equal(235, pixel.Item1); // 255 - 20
        Assert.Equal(225, pixel.Item2); // 255 - 30
    }

    [Fact]
    public void LoadImage_ModeMatWithoutMat_ThrowsClearError()
    {
        var op = new LoadImageOperator();
        var ex = Assert.Throws<InvalidOperationException>(() =>
            op.Execute(new Dictionary<string, object?> { ["Mode"] = "Mat" }));
        Assert.Contains("Mode is \"Mat\"", ex.Message);
    }

    [Fact]
    public async Task LoadColorImage_ConvertToGrayscale_Save_OutputIsGrayscale()
    {
        var inputPath  = Path.Combine(Path.GetTempPath(), "iplab-test-input.jpg");
        var outputPath = Path.Combine(Path.GetTempPath(), "iplab-test-output.jpg");

        using (var color = new Mat(100, 100, MatType.CV_8UC3, new Scalar(50, 128, 200)))
            Cv2.ImWrite(inputPath, color);

        try
        {
            var flow = new FlowDef(
            [
                new Operator
                {
                    Id           = "O1",
                    DisplayName  = "Input",
                    Type         = new LoadImageOperator(),
                    Parameters   = [new ParameterValue { Name = "FilePaths", Value = new string[] { inputPath } }],
                    Dependencies = []
                },
                new Operator
                {
                    Id           = "O2",
                    DisplayName  = "Grayscale",
                    Type         = new ConvertToGrayscaleOperator(),
                    Parameters   = [new ParameterValue { Name = "Image", Source = new SourceRef("O1", "Image") }],
                    Dependencies = [new Dependency("D1", "O1")]
                },
                new Operator
                {
                    Id           = "O3",
                    DisplayName  = "Save",
                    Type         = new SaveImageOperator(),
                    Parameters   =
                    [
                        new ParameterValue { Name = "Image",    Source = new SourceRef("O2", "Image") },
                        new ParameterValue { Name = "FilePath", Value  = outputPath }
                    ],
                    Dependencies = [new Dependency("D2", "O2")]
                }
            ]);

            var executor = new FlowEx(flow);
            await executor.RunAllAsync();

            Assert.True(File.Exists(outputPath), "Output file was not created.");

            using var result = Cv2.ImRead(outputPath, ImreadModes.Unchanged);
            Assert.Equal(1, result.Channels());
        }
        finally
        {
            if (File.Exists(inputPath))  File.Delete(inputPath);
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }

    // Reproduces the caller-side symptom: ConvertToGrayscale on an already-grayscale Mat throws
    // inside Execute, but FlowEx.RunOperatorAsync catches every operator exception and records it
    // as a Failed status instead of propagating it. A try/catch around RunAllAsync therefore never
    // fires — the failure is only observable via executor.Statuses / executor.Exceptions / StatusChanged.
    [Fact]
    public async Task ConvertToGrayscale_OnAlreadyGrayscaleImage_FailsSilentlyThroughRunAllAsync()
    {
        using var grayImage = new Mat(50, 50, MatType.CV_8UC1, Scalar.All(100));

        var flow = new FlowDef(
        [
            new Operator
            {
                Id           = "O1",
                DisplayName  = "Grayscale",
                Type         = new ConvertToGrayscaleOperator(),
                Parameters   = [new ParameterValue { Name = "Image", Value = grayImage }],
                Dependencies = []
            }
        ]);

        var executor = new FlowEx(flow);

        Exception? caught = null;
        try
        {
            await executor.RunAllAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            caught = ex;
        }

        Assert.Null(caught); // RunAllAsync completes "successfully" even though O1 failed internally
        Assert.Equal(OperatorStatus.Failed, executor.Statuses["O1"]);
        Assert.True(executor.Exceptions.ContainsKey("O1"));
        Assert.Contains("Invalid number of channels", executor.Exceptions["O1"].Message, StringComparison.OrdinalIgnoreCase);
    }
}
