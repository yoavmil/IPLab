# IPLab.Core – Notes for Claude

This project (`IPLab.Core`) contains all operator implementations, the flow data model, and the runtime executor.
See the root [CLAUDE.md](../CLAUDE.md) for project-level context.

**Rule: whenever a new operator is added, update the operator table in [README.md](README.md) to keep the NuGet-facing docs in sync.**

## XML documentation rules

**Rule: every public type and member must have an XML doc comment (`///`) — the project has `<GenerateDocumentationFile>true</GenerateDocumentationFile>` and treats CS1591 as a warning. Use these conventions:**

- **Classes/interfaces/records/enums:** `<summary>` one sentence describing what it is and does.
- **Positional record parameters:** use `<param>` tags on the record declaration (not on the properties).
- **Interface members:** write the full doc on the interface. Implementing class members use `/// <inheritdoc/>` to inherit it — never duplicate.
- **Operator classes** (`IOperatorType` implementations): write a class-level `<summary>` that names the operation and notes ROI support if applicable. All six interface members (`TypeName`, `Category`, `Icon`, `ParameterSchema`, `OutputPorts`, `Execute`) use `/// <inheritdoc/>`.
- **Operators that wrap a single OpenCV function:** add a `<seealso href="https://docs.opencv.org/4.x/...">OpenCV: functionName</seealso>` tag pointing to the OpenCV 4.x documentation for that function. Use the function-specific anchor (the `#ga…` hash) from `docs.opencv.org/4.x`. For operators that implement a custom algorithm rather than wrapping one function, omit the `<seealso>` link.
- **Every operator class:** add `/// <seealso href="https://github.com/yoavmil/IPLab/blob/master/docs/OPERATORS.md#anchor">Operator reference</seealso>` pointing to its section in OPERATORS.md. The anchor is the heading text lowercased (e.g. `## DistortionCalibration` → `#distortioncalibration`). Place this after any OpenCV `<seealso>` tags, or directly after `</summary>` when there are none.
- **Utility/static methods that already have summaries:** just ensure the class itself also has a `<summary>`.
- **Do not** write doc comments on `private` or `internal` members.
- **Do not** add `<remarks>`, `<param>`, or `<returns>` unless the information is non-obvious from the signature and summary alone.

## Operator implementation rules

**Rule: whenever a new operator is added to `IPLab.Core.Operators`, add a corresponding entry to [docs/OPERATORS.md](../docs/OPERATORS.md).**

**Rule: whenever a new operator is added, decide explicitly whether it supports ROI and discuss with the user before implementing. If it does, spread-include `RoiParameters.Schema` and `RoiParameters.OutputPorts`, and call `RoiParameters.AddToOutputs`. Filter operators use `ApplyImageFilter`. Detection operators use `Extract`, optional `WarpForRoi`, `Clamp`, `BuildTransform`, and `BackProject` so rotated-ROI results return to original-image coordinates. See [docs/OPERATORS.md#roi](../docs/OPERATORS.md) for the full list of ROI-supporting operators. `TemplateMatchOperator` is a temporary axis-aligned exception tracked in [docs/TODO.md](../docs/TODO.md); do not copy its custom four-parameter schema into new operators.**

**Rule: whenever a new operator is added, its `OutputPorts` must use `IReadOnlyList<OutputPortDescriptor>` with an explicit `DataType` per port (e.g. `typeof(Mat)`, `typeof(CircleSegment[])`, `typeof(int)`). Set `IsDisplayImage = true` on the port the inspector should render as an image (omit or leave `false` on data ports like stats matrices). Script/dynamic operators use `typeof(object)` as a wildcard. Connectable input parameters declare `ConnectableType` — the C# type they accept; `null` (omitted) means not connectable; `typeof(object)` means connectable wildcard. Omit `Type` for wire-only sockets (defaults to `ParameterType.Object` = no UI control). There is no `IsConnectable` flag — connectability is implied by `ConnectableType != null`. See `PortTypeCompat.IsCompatible` for the full compatibility rules.**

**Rule: after any meaningful change to `IPLab.Core` or its tests, run the full test suite (`dotnet test`) and confirm it passes before considering the task done.**

**Rule: before bumping `<Version>` in `IPLab.Core.csproj` and packing a new NuGet release, build all scripts that depend on the package to confirm the public API they use has not broken. At minimum run `dotnet build scripts\Waviness\Waviness.csproj -c Release` and fix any compilation errors before publishing.**

**Rule: every operator that supports ROI must have tests covering the rotated-ROI path (angle ≠ 0), not just axis-aligned. The key invariant to assert: all Mat outputs that represent full-image data (display images, label maps, coordinate arrays) must have the same width/height as the input image, even when a rotated ROI is active. Detection operators must also verify that back-projected coordinates fall within the original image bounds.**

**Rule: when an operator back-projects crop coordinates to image space, always use `rect.Width` / `rect.Height` (the clamped dimensions returned by `RoiParameters.Clamp`) — never `roi.Width` / `roi.Height` (the original unclamped dimensions). This applies to both the centre-row/column passed to `BackProject` and to any perpendicular-extent (`perpHalf`) used to compute line endpoints. When the ROI is partially outside the image, `rect` is smaller than the full ROI; using `roi` dimensions causes the back-projected centre and the line endpoints to land outside the visible image area. Tests must cover ROI-at-edge cases (e.g. `cy=0`, `cy=imageHeight`, and for rotated stripes the equivalent axis).**

**Rule: a parameter that holds a file path uses `Type = ParameterType.FilePath`, never `String`.** `FlowEx` then hands the operator a full path, resolved as described in [File paths](../docs/OPERATORS.md#file-paths); operators never resolve paths themselves.

**Rule: operators with file-backed parameters that affect execution must implement `ICacheInvalidationProvider` and include stable file metadata in their cache tokens. If decoded file content is also cached inside the operator, key it by full path plus modification time and length, and dispose replaced `Mat` instances once no running call still uses them. `TemplateMatchOperator` is the reference implementation.**

### Concurrency

**Rule: `Execute` must be safe to call concurrently on one shared instance with shared, read-only input Mats.** `OperatorRegistry` keeps one instance per operator type and `FlowEx` runs independent branches in parallel.

- **Never pass an OpenCvSharp `MatExpr` to an OpenCV call** (`-mat`, `mat * k`, `a + b`, `a & b`, `Cv2.Abs(mat)`, `Mat.Zeros(...)`, `mat.T()`, `mat.Mul(...)`). Under concurrent load such a temporary intermittently yields an empty output `Mat`. Compute into a named `Mat` with `Cv2.Subtract`, `Cv2.Multiply`, `Cv2.Absdiff`, `Cv2.Transpose`, etc.
- **Never modify an input `Mat`**; other branches read it at the same time.
- **Instance caches:** guard them with a lock, and never dispose a cached `Mat` that another call may still be using. Hand out clones (`TemplateMatchOperator`) or leased entries disposed by their last user (`UndistortOperator`).
- `ConcurrentExecuteTests` checks this from many threads under GC pressure. Add a case when an operator gets an instance cache or a hand-written processing pipeline.

## .NET Framework 4.8 compatibility

`IPLab.Core` targets `net8.0;net48`. All new code must compile for both TFMs. Key rules:

**Rule: always build and test with `-c Release` so both TFMs are compiled.** Debug builds may only build one TFM and miss net48 errors. Use:
- `dotnet build IPLab.Core\IPLab.Core.csproj -c Release`
- `dotnet test IPLab.Core.Tests\IPLab.Core.Tests.csproj -c Release`

- **No `Math.Clamp`** — use `Math.Min(max, Math.Max(min, x))` instead.
- **No `float.IsFinite`** — use `!float.IsNaN(x) && !float.IsInfinity(x)` instead.
- **No `MathF`** — PolySharp generates a file-scoped shadow that breaks access from other files on net48. Use `Math.Abs`, `(float)Math.Sqrt(...)`, etc.
- **No `Dictionary<K,V>(IReadOnlyDictionary<K,V>)` constructor** — use `.ToDictionary(kvp => kvp.Key, kvp => kvp.Value)` instead.
- **No `Random.Shuffle`** — the `Polyfill` package provides it as an extension method; the call site is unchanged.
- Language features (records, `init`, `required`, collection expressions, pattern matching) are handled by `PolySharp` and `Polyfill` source generators — no `#if NETFRAMEWORK` guards needed for language features.
- When in doubt, check whether the API exists in .NET Standard 2.0; if it does, it's safe.

## OpenCV usage patterns

### Prefer bulk OpenCV operations over C# loops

**Rule: always prefer native OpenCV functions over hand-written C# pixel loops.** They are compiled with SIMD intrinsics (SSE/AVX/NEON), tested, and run at the same speed on net8.0 and net48, while managed per-pixel loops are several times slower on net48's JIT. Write a C# loop only over small 1-D data (a profile, a list of peaks), never over image pixels.

| Instead of… | Use… |
|---|---|
| Manual column-average double loop | `Cv2.Reduce(mat, dst, ReduceDimension.Row, ReduceTypes.Avg, MatType.CV_64F)` |
| Manual box-filter / convolution loop | `Cv2.Filter2D(src, dst, dtype, kernel, anchor, borderType)` |
| Manual per-pixel arithmetic | `Cv2.Subtract`, `Cv2.Multiply`, `Cv2.Threshold`, etc. |
| Bilinear sampling of a rotated rectangle | Crop its bounding box, then `Cv2.WarpAffine(..., InterpolationFlags.Linear \| InterpolationFlags.WarpInverseMap)` into an upright patch |

`WarpAffine` and `Remap` with `INTER_LINEAR` round every sample position to 1/32 px, for float images too; on 8-bit images the result is also rounded to integers. Convert the crop to `CV_32F` before warping, and expect sub-pixel results to differ from exact bilinear sampling by up to about 0.02 px.

### Element-wise access: never per pixel through `At<T>()` or an indexer

`Mat.At<T>()` and `GetGenericIndexer<T>()` are both slow per element. In OpenCvSharp 4.11 each indexer read is a virtual call, two interface calls for the steps, and `Marshal.PtrToStructure<T>`, which boxes on net48: about 100 ns per read on net48. A bilinear sample through it costs about 400 ns.

When C# logic must iterate element-by-element:

1. **Bulk operation on the whole Mat** — OpenCV function (SIMD path).
2. **Extract to a C# array** (`GetArray`) — then loop over the array with no overhead.

An indexer is fine only for a handful of reads (a small kernel, a few peaks), never inside a loop over pixels.
