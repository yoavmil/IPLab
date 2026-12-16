# IPLab Operators

<!-- STRUCTURE: This file has two parts separated by ---
     1. TOC at the top — one bullet per operator, no details.
     2. Detailed sections below the --- divider — one ## heading per operator.
     New operators: add a bullet to the TOC AND a ## section below. Never put detail content in the TOC block. -->

## I/O
- [LoadImage](#loadimage) — load a color image from disk
- [SaveImage](#saveimage) — save an image to disk

## Color & Channels
- [ConvertToGrayscale](#converttograyscale) — convert BGR image to single-channel grayscale
- [SplitChannels](#splitchannels) — split BGR image into separate R, G, B channel images
- [InvertImage](#invertimage) — invert all pixel values (bitwise NOT)

## Filters
- [Threshold](#threshold) — apply binary threshold to a single-channel image (fixed, Otsu, Triangle, or Adaptive)
- [HistogramEqualization](#histogramequalization) — equalize pixel intensity distribution (EqualizeHist or CLAHE)
- [NoiseFilter](#noisefilter) — smooth an image with a Gaussian or median filter
- [Morphology](#morphology) — morphological operations (erode, dilate, open, close, gradient, top-hat, black-hat)
- [Thinning](#thinning) — skeletonize a binary image via iterative thinning (Zhang-Suen or Guo-Hall)
- [Bitwise](#bitwise) — pixel-wise AND, OR, or XOR of two images
- [DistanceTransform](#distancetransform) — per-pixel distance to the nearest background pixel (L1/L2/C)

## Tools
- [DrawHistogram](#drawhistogram) — render a single-channel image's intensity histogram as an image
- [Sharpness](#sharpness) — measure image focus/sharpness as a single scalar score

## Detection
- [DetectCircles](#detectcircles) — detect circles using Hough Gradient transform
- [DetectSimpleBlobs](#detectsimpleblobs) — detect circular blobs using SimpleBlobDetector
- [ConnectedComponents](#connectedcomponents) — label connected regions; outputs Count, Stats (Mat), Centroids (Mat), LabelImage
- [FindContours](#findcontours) — find contours in a binary image with built-in filter/repair
- [FindStripeEdges](#findstripeedges) — find N strongest 1D edges along a rotated stripe (caliper-style)
- [DetectLinearEdge](#detectlinearedge) — fit a sub-pixel straight line to a single prominent edge within a rotated ROI
- [CircleFit](#circlefit) — fit a sub-pixel circle from radial edge-detection stripes around an estimated center
- [TemplateMatch](#templatematch) — find every occurrence of a selected visual pattern
- [Watershed](#watershed) — marker-based segmentation that splits touching objects (classic coin counting)

## Calibration
- [DistortionCalibration](#distortioncalibration) — detect a checkerboard and build a sparse corner-correspondence calibration file
- [Undistort](#undistort) — bilinear-warp correct an image using a calibration file

## Flow
- [LoopStart](#loopstart) — control how a flat loop body executes (Discrete / Serial / Parallel)
- [LoopEnd](#loopend) — collect up to four loop body values

## Scripting
- [CSharpScript](#csharpscript) — run a user-written C# snippet loaded from a `.cs` file

---

## LoadImage

Loads a color image from disk. Supports a list of images; the active one is determined by `ActiveIndex`. The inspector shows a horizontal thumbnail strip for all listed images — clicking a thumbnail switches the active image and re-runs the flow. Thumbnails are decoded at 120 px wide to limit memory use.

`Mode` (`"Files"` default, or `"Mat"`) lets code drive this operator from an already-loaded `Mat` instead of disk. Both `Mode` and `Mat` are hidden and not wireable — code-only, e.g. `loadImage.Parameters.Set(new ParameterValue { Name = "Mode", Value = "Mat" })` and likewise for `Mat` (the operator clones it, so the caller keeps ownership). `Mode = "Mat"` without a `Mat` value throws a clear error instead of failing silently — this can only arise from hand-editing a `.ipl` file, since a live `Mat` has no JSON form. Worked example: [`LoadImage_FromSavedFlow_SwitchedToMatModeByCode_NeverTouchesDisk`](../IPLab.Core.Tests/BasicFlowTests.cs).

Files are read with `ImageHelper.ReadImage(path, mode)` (`IPLab.Core.Utilities`), which accepts any Unicode path. `Cv2.ImRead` cannot: on Windows it throws `Cannot marshal: Encountered unmappable character` for characters outside the system code page, such as Hebrew or Chinese on a Western-European Windows. Use `ReadImage` in place of `Cv2.ImRead` when loading the image you pass in `Mat` mode, and `ImageHelper.WriteImage` in place of `Cv2.ImWrite`. A missing file throws `FileNotFoundException`.

| Key           | Label        | Type       | Connectable | Description                                                     |
|---------------|--------------|------------|-------------|-------------------------------------------------------------------|
| `FilePaths`   | File Paths   | StringList | No          | Ordered list of image file paths                                 |
| `ActiveIndex` | Active Index | Int        | No          | Zero-based index of the currently active image                   |
| `Mode`        | Mode         | Enum       | No          | `"Files"` (default) or `"Mat"`. Hidden; set from code only.       |
| `Mat`         | Mat          | Object     | No          | Pre-loaded image used when `Mode = "Mat"`. Hidden; set from code only. Cloned before use. |

| Output Port | Type   | Description |
|-------------|--------|-------------|
| Image       | Mat    | Loaded color image |
| FilePath    | string | Full path of the active file |
| Width       | int    | Image width in pixels |
| Height      | int    | Image height in pixels |
| Channels    | int    | Number of channels (1 = grayscale, 3 = BGR, 4 = BGRA) |
| Depth       | string | Element type: `U8`, `S8`, `U16`, `S16`, `S32`, `F32`, `F64` |

---

## SaveImage

Saves an image to disk. No output port — side effect only.

| Key        | Label     | Type   | Connectable | Description           |
|------------|-----------|--------|-------------|-----------------------|
| `Image`    | Image     | Object | Yes         | Image Mat to save     |
| `FilePath` | File Path | FilePath | No        | Destination file path; see [File paths](#file-paths) |

---

## ConvertToGrayscale

Converts a BGR color image to a single-channel grayscale image.

| Key      | Label  | Type   | Connectable | Description                                      |
|----------|--------|--------|-------------|--------------------------------------------------|
| `Image`  | Image  | Object | Yes         | Input BGR Mat                                    |
| `Method` | Method | Enum   | No          | `Luminance` (default) — weighted BGR2GRAY (0.299R + 0.587G + 0.114B); `HsvValue` — max(R,G,B), equal brightness for all pure hues |

| Output Port | Type |
|-------------|------|
| Image       | Mat  |

---

## SplitChannels

Splits a BGR color image into three separate single-channel images.

| Key     | Label | Type   | Connectable | Description   |
|---------|-------|--------|-------------|---------------|
| `Image` | Image | Object | Yes         | Input BGR Mat |

| Output Port | Type | Description            |
|-------------|------|------------------------|
| Red         | Mat  | Red channel (BGR[2])   |
| Green       | Mat  | Green channel (BGR[1]) |
| Blue        | Mat  | Blue channel (BGR[0])  |

---

## InvertImage

Supports [ROI](#roi). Inverts all pixel values in the image using a bitwise NOT (`Cv2.BitwiseNot`). Works on any channel count (grayscale or color). Useful as a pre-processing step when blobs are dark on a bright background and the downstream detector expects light on dark.

| Key     | Label | Type   | Connectable | Description   |
|---------|-------|--------|-------------|---------------|
| `Image` | Image | Object | Yes         | Input Mat     |

| Output Port | Type |
|-------------|------|
| Image       | Mat  |

---

## Threshold

Applies a threshold to a single-channel image. Supports [ROI](#roi).

| Key              | Label           | Type   | Connectable | Description                                                                                                                                      |
|------------------|-----------------|--------|-------------|--------------------------------------------------------------------------------------------------------------------------------------------------|
| `Image`          | Image           | Object | Yes         | Single-channel input Mat                                                                                                                         |
| `Method`         | Method          | Enum   | No          | `Fixed` (default) — use `Thresh` value; `Otsu` — auto threshold (bimodal histograms); `Triangle` — triangle algorithm (unimodal histograms); `Adaptive` — per-pixel local threshold (`Cv2.AdaptiveThreshold`) |
| `Type`           | Output Type     | Enum   | No          | `Binary` (default), `BinaryInv`, `Trunc`, `ToZero`, `ToZeroInv`. When Method is `Adaptive` only `Binary` and `BinaryInv` apply.                 |
| `Thresh`         | Threshold       | Double | No          | Threshold value (default 128); used only when Method is `Fixed`                                                                                  |
| `AdaptiveMethod` | Adaptive Method | Enum   | No          | `MeanC` (default) — local mean; `GaussianC` — Gaussian-weighted mean. Used only when Method is `Adaptive`.                                      |
| `BlockSize`      | Block Size      | Int    | No          | Neighborhood size for local threshold computation (default 11, must be odd ≥ 3). Used only when Method is `Adaptive`.                           |
| `C`              | C               | Double | No          | Constant subtracted from the local mean (default 2). Positive values raise the bar; negative lower it. Used only when Method is `Adaptive`.      |

| Output Port | Type   | Description |
|-------------|--------|-------------|
| Image       | Mat    | Thresholded image |
| Threshold   | double | The threshold applied, as `Cv2.Threshold` returns it: computed by `Otsu`/`Triangle`, otherwise `Thresh`. `null` for `Adaptive`, which has no single threshold. |

---

## HistogramEqualization

Redistributes pixel intensity values to improve contrast before thresholding. Operates on 8-bit single-channel images.

- **Equalize** (`Cv2.EqualizeHist`) — global equalization; stretches the full histogram to cover 0–255. Best when illumination is globally poor.
- **CLAHE** (`Cv2.CreateCLAHE`) — Contrast Limited Adaptive Histogram Equalization; equalizes small local tiles independently, then clips the redistribution at `ClipLimit` to avoid amplifying noise. Better for images with uneven illumination across the frame.

| Key            | Label          | Type   | Connectable | Description                                                                                           |
|----------------|----------------|--------|-------------|-------------------------------------------------------------------------------------------------------|
| `Image`        | Image          | Object | Yes         | 8-bit single-channel input Mat                                                                        |
| `Method`       | Method         | Enum   | No          | `Equalize` (default) — global equalization; `CLAHE` — tile-based adaptive equalization               |
| `ClipLimit`    | Clip Limit     | Double | No          | CLAHE only. Maximum slope of the histogram redistribution (default 2.0). Higher = more contrast, more noise amplification. |
| `TileGridSize` | Tile Grid Size | Int    | No          | CLAHE only. Image is divided into N×N tiles for local equalization (default 8).                      |

| Output Port | Type |
|-------------|------|
| Image       | Mat  |

---

## NoiseFilter

Smooths an image with a Gaussian (`Cv2.GaussianBlur`) or median (`Cv2.MedianBlur`) filter. Gaussian works on any image; Median removes salt-and-pepper noise and thin scratches while keeping step edges sharp, so it is the usual pre-filter before [FindStripeEdges](#findstripeedges) with the Gaussian kernel.

![Gaussian and Median NoiseFilter on one image, each in its own ROI](images/noisefilter-gaussian-vs-median.png)
Salt-and-pepper noise, kernel 5: Gaussian smears the specks, Median removes them. Pixels outside each ROI are unchanged.

Supports [ROI](#roi).

| Key          | Label       | Type   | Connectable | Description                                                                                     |
|--------------|-------------|--------|-------------|-------------------------------------------------------------------------------------------------|
| `Image`      | Image       | Object | Yes         | Input Mat. Median on 16-bit or float images supports only `KernelSize` 3 and 5                  |
| `Method`     | Method      | Enum   | No          | `Gaussian` (default) or `Median`                                                                |
| `KernelSize` | Kernel Size | Int    | No          | Side length of the square kernel (default 5; min 1 for Gaussian, 3 for Median; rounded up to odd) |
| `Sigma`      | Sigma       | Double | No          | Gaussian only: standard deviation (default 0 — computed from `KernelSize`)                      |

| Output Port | Type |
|-------------|------|
| Image       | Mat  |

---

## Morphology

Applies a morphological operation to an image using `Cv2.MorphologyEx`. Works on any single- or multi-channel image. Common uses: erode/dilate to shrink or expand bright regions; open to remove small bright specks; close to fill small dark holes; gradient for edge outlines.

Supports [ROI](#roi).

| Key           | Label        | Type   | Connectable | Description                                                                                        |
|---------------|--------------|--------|-------------|----------------------------------------------------------------------------------------------------|
| `Image`       | Image        | Object | Yes         | Input Mat (any channel count)                                                                      |
| `Operation`   | Operation    | Enum   | No          | `Erode` (default), `Dilate`, `Open`, `Close`, `Gradient`, `TopHat`, `BlackHat`                    |
| `KernelShape` | Kernel Shape | Enum   | No          | `Rect` (default) — filled rectangle; `Ellipse` — filled ellipse; `Cross` — plus-sign shape        |
| `KernelSize`  | Kernel Size  | Int    | No          | Side length of the structuring element in pixels (default 3, must be odd for symmetric anchor)     |
| `Iterations`  | Iterations   | Int    | No          | Number of times the operation is applied (default 1); each pass adds one more ring of erosion/dilation |

| Output Port | Type |
|-------------|------|
| Image       | Mat  |

---

## Thinning

Skeletonizes a binary single-channel image using iterative thinning (`CvXImgProc.Thinning`). Reduces foreground blobs to single-pixel-wide skeletons while preserving connectivity. Input must be an 8-bit single-channel image with pixel values 0 or 255.

Supports [ROI](#roi).

| Key            | Label         | Type   | Connectable | Description                                                                                   |
|----------------|---------------|--------|-------------|-----------------------------------------------------------------------------------------------|
| `Image`        | Image         | Object | Yes         | Binary single-channel input Mat (8-bit, values 0/255)                                         |
| `ThinningType` | Thinning Type | Enum   | No          | `ZhangSuen` (default) — Zhang-Suen algorithm; `GuoHall` — Guo-Hall algorithm (slightly faster) |

| Output Port | Type |
|-------------|------|
| Image       | Mat  |

---

## Bitwise

Applies a pixel-wise bitwise operation to two images (`Cv2.BitwiseAnd`, `Cv2.BitwiseOr`, `Cv2.BitwiseXor`). Both inputs must have the same dimensions, depth, and channel count. Supports integer depths (`CV_8U`, `CV_16U`, `CV_32S`); float images are not supported by OpenCV bitwise functions. Supports grayscale and color inputs — for color images the operation is applied per channel and the result is merged back into a color image.

| Key         | Label     | Type   | Connectable | Description                  |
|-------------|-----------|--------|-------------|------------------------------|
| `ImageA`    | Image A   | Object | Yes         | First input Mat              |
| `ImageB`    | Image B   | Object | Yes         | Second input Mat             |
| `Operation` | Operation | Enum   | No          | `And` (default), `Or`, `Xor` |

| Output Port | Type |
|-------------|------|
| Image       | Mat  |

---

## DistanceTransform

Computes, for every non-zero (foreground) pixel of a binary single-channel image, the distance to the nearest zero (background) pixel (`Cv2.DistanceTransform`). The raw float distance map is exposed on the `Distance` port; the display `Image` is the same map scaled so the largest distance maps to 255 — a display value `v` corresponds to `v / 255 × MaxDistance` pixels. Typical uses: thresholding the display image to produce seed markers that split touching blobs (watershed-style coin counting), or measuring stroke/blob thickness.

| Key            | Label         | Type   | Connectable | Description                                                                                                          |
|----------------|---------------|--------|-------------|----------------------------------------------------------------------------------------------------------------------|
| `Image`        | Image         | Object | Yes         | Binary single-channel input Mat (8-bit; any non-zero pixel counts as foreground)                                       |
| `DistanceType` | Distance Type | Enum   | No          | `L2` (default) — Euclidean; `L1` — city-block; `C` — chessboard                                                        |
| `MaskSize`     | Mask Size     | Enum   | No          | `5` (default), `3`, or `Precise` — aperture of the distance approximation. `Precise` is exact (L2); OpenCV forces 3 for L1/C |

| Output Port | Type   |
|-------------|--------|
| Image       | Mat    |
| Distance    | Mat    |
| MaxDistance | double |

`Image` is the normalized 8-bit display map; `Distance` is the raw `CV_32F` distance map in pixels; `MaxDistance` is the largest distance found (0 when the image has no foreground).

---

## DrawHistogram

Computes the intensity histogram of a single-channel image using `Cv2.CalcHist` and renders it as a BGR image. Each of the 256 bins is drawn as a filled vertical bar scaled to the output height. Useful for visually checking the intensity distribution before or after `HistogramEqualization` or `Threshold`.

| Key     | Label  | Type   | Connectable | Description                                                             |
|---------|--------|--------|-------------|-------------------------------------------------------------------------|
| `Image` | Image  | Object | Yes         | Single-channel 8-bit input Mat                                          |
| `Height`| Height | Int    | No          | Output image height in pixels (default 200)                             |
| `Width` | Width  | Int    | No          | Output image width in pixels — bins are scaled to fill it (default 512) |
| `Color` | Color  | Enum   | No          | Bar color: `Green` (default), `White`, `Cyan`, `Red`, `Yellow`         |

| Output Port | Type |
|-------------|------|
| Image       | Mat  |

---

## Sharpness

Measures image focus/sharpness as a single scalar score using the variance-of-Laplacian method (`Cv2.Laplacian` + `Cv2.MeanStdDev`, score = stddev²): the Laplacian responds strongly to high-frequency edge content, so a sharply focused image has high-variance Laplacian response while a blurred image is smoother and scores lower. There is no universal "sharp" threshold — compare scores across images captured under the same conditions (same scene, lighting, and lens) rather than against an absolute number. Requires a single-channel (grayscale) input.

`Method` is an enum with a single option today (`LaplacianVariance`) so that additional methods (e.g. Tenengrad) can be added later without breaking saved flows.

Supports [ROI](#roi). When an ROI is set, the score is computed only within that region.

| Key                | Label               | Type   | Connectable | Description |
|--------------------|---------------------|--------|-------------|-------------|
| `Image`            | Image               | Object | Yes (Mat)   | Single-channel (grayscale) input Mat |
| `Method`           | Method              | Enum   | No          | `LaplacianVariance` (default, only option currently) |
| `KernelSize`       | Kernel Size         | Int    | No          | Aperture size of the Laplacian kernel (default 1, must be odd — rounded up automatically) |
| `OutputDebugImage` | Output Debug Image  | Bool   | No          | When `true`, outputs the absolute Laplacian response as a display image (default false) |

| Output Port | Type   | Description |
|-------------|--------|-------------|
| Score       | double | Variance of the Laplacian response; higher = sharper. `0` when the ROI is entirely outside the image. |
| DebugImage  | Mat    | Absolute Laplacian response (`Cv2.ConvertScaleAbs`), computed on the active ROI crop — only when `OutputDebugImage = true`; null otherwise |

---

## DetectCircles

Detects circles in a single-channel image using the Hough Gradient transform (`Cv2.HoughCircles`).

Supports [ROI](#roi). When an ROI is set, detection runs only within that region; returned circle coordinates are automatically translated to full-image space.

| Key         | Label                | Type   | Connectable | Description                                        |
|-------------|----------------------|--------|-------------|----------------------------------------------------|
| `Image`     | Image                | Object | Yes         | Single-channel input Mat                           |
| `MinDist`   | Min Distance         | Double | No          | Minimum distance between detected circle centers (default 20) |
| `Param1`    | Canny Threshold      | Double | No          | Canny edge detector upper threshold (default 100)  |
| `Param2`    | Accumulator Thresh   | Double | No          | Accumulator threshold — lower values detect more circles (default 30) |
| `MinRadius` | Min Radius           | Int    | No          | Minimum circle radius in pixels (default 0)        |
| `MaxRadius` | Max Radius           | Int    | No          | Maximum circle radius in pixels (default 0 = unbounded) |
| `OutputDebugImage` | Output Debug Image | Bool | No    | When enabled, outputs the Canny edge map `HoughCircles` operates on internally (default false) |

| Output Port | Type            | Description |
|-------------|-----------------|-------------|
| Circles     | CircleSegment[] | Detected circles (center X/Y, radius) in full-image coordinates, sorted by Hough accumulator score (strongest/most confident match first) |
| DebugImage  | Mat             | Canny edge map `HoughCircles` operates on internally (threshold1 = Param1/2, threshold2 = Param1), computed on the active ROI crop — only when `OutputDebugImage = true`; null otherwise |

---

## DetectSimpleBlobs

Detects circular blobs in a single-channel image using `SimpleBlobDetector`.

Supports [ROI](#roi). When an ROI is set, detection runs only within that region; returned blob coordinates are automatically translated to full-image space.

| Key                  | Label                 | Type   | Connectable | Description                                                       |
|----------------------|-----------------------|--------|-------------|-------------------------------------------------------------------|
| `Image`              | Image                 | Object | Yes         | Single-channel input Mat                                          |
| `Polarity`           | Polarity              | Enum   | No          | `Light on Dark` (default), `Dark on Light`, or `Both`             |
| `MinCircularity`     | Min Circularity       | Double | No          | Minimum circularity score, exclusive of 0 (0.01–1); higher = rounder |
| `MinArea`            | Min Area (px²)        | Double | No          | Minimum blob area in pixels²                                      |
| `MaxArea`            | Max Area (px²)        | Double | No          | Maximum blob area in pixels²                                      |
| `MinDistBetweenBlobs`| Min Dist Between Blobs| Double | No          | Minimum distance between blob centers in pixels                   |
| `MinThreshold`       | Min Threshold         | Double | No          | Lower bound of the internal threshold sweep                       |
| `MaxThreshold`       | Max Threshold         | Double | No          | Upper bound of the internal threshold sweep                       |
| `ThresholdStep`      | Threshold Step        | Double | No          | Step size between threshold levels (default 10)                   |
| `MinRepeatability`   | Min Repeatability     | Int    | No          | How many threshold levels a blob must appear in to be kept (default 2) |
| `Parallel`           | Parallel Threshold Sweep | Bool | No       | Run the per-threshold-level pass (`MinThreshold`..`MaxThreshold` in `ThresholdStep` steps) across threads instead of sequentially (default false). |

Detection runs a custom internal port of OpenCV's `SimpleBlobDetector` algorithm (not the native detector) so the threshold sweep can optionally run in parallel; it reproduces the native detector's output exactly.

| Output Port | Type       |
|-------------|------------|
| Blobs       | KeyPoint[] |

---

## ConnectedComponents

Labels connected regions in a binary (thresholded) single-channel image using `Cv2.ConnectedComponentsWithStats`.

Supports [ROI](#roi). When an ROI is set, labeling runs only within that region; all returned coordinates are in full-image space, and the label image shows component colors inside the ROI on a black background. `Count` is the raw OpenCV label count (background label 0 included); actual components = Count − 1. `Stats` and `Centroids` rows follow OpenCV layout: row 0 = background, rows 1..Count−1 = components.

| Key                | Label              | Type   | Connectable | Description                                                    |
|--------------------|--------------------|--------|-------------|----------------------------------------------------------------|
| `Image`            | Image              | Object | Yes         | Binary single-channel input Mat (e.g. output of Threshold)     |
| `Connectivity`     | Connectivity       | Enum   | No          | `8` (default) — 8-connected; `4` — 4-connected                 |
| `OutputLabelImage` | Output Label Image | Bool   | No          | When `true` (default), produce the colored label image. Set to `false` for offline/batch use to skip the image build. |

| Output Port | Type   | Description                                                                                          |
|-------------|--------|------------------------------------------------------------------------------------------------------|
| Count       | int    | Total label count including background; component count = Count − 1. 0 only when the ROI is entirely outside the image (all other outputs also empty). |
| Labels      | Mat    | `H × W` int32 matrix — each pixel holds its label index: 0 = background, 1..Count−1 = components   |
| Stats       | Mat    | `Count × 5` int32 matrix — row 0 = background, rows 1..Count−1 = components; cols: LEFT, TOP, WIDTH, HEIGHT, AREA; all in full-image coords |
| Centroids   | Mat    | `Count × 2` float64 matrix — row 0 = background, rows 1..Count−1 = components; cols: cx, cy; all in full-image coords |
| LabelImage  | Mat    | BGR image with each component painted a distinct Jet-colormap color; background is black             |

---

## FindContours

Finds contours in a binary (thresholded) single-channel image using `Cv2.FindContours`.

Supports [ROI](#roi). When an ROI is set, contour detection runs only within that region; all returned point coordinates are automatically translated to full-image space. Each contour is a polygon — an ordered array of points tracing one connected boundary. Includes built-in filtering/repair to remove degenerate contours before they reach downstream operators. Visualised as yellow polygon overlays in the Inspector.

Raw output commonly contains degenerate contours (zero area, self-intersecting rings) that render as visual artifacts in the Inspector — use `Filter` or `Fix` to clean them up.

| Key       | Label    | Type   | Connectable | Description                                                                                  |
|-----------|----------|--------|-------------|----------------------------------------------------------------------------------------------|
| `Image`   | Image    | Object | Yes         | Binary single-channel input Mat (e.g. output of Threshold)                                   |
| `Mode`    | Mode     | Enum   | No          | `List` (default) — all contours flat; `External` — outermost only; `CComp` — two-level hierarchy; `Tree` — full hierarchy |
| `Method`  | Method   | Enum   | No          | `Simple` (default) — compress collinear segments; `None` — all points; `TC89L1` / `TC89KCOS` — Teh-Chin approximation |
| `Filter`  | Filter   | Enum   | No          | `Fix` (default) — repair invalid rings via GeometryFixer, splitting self-intersecting rings into valid sub-polygons; `Filter` — drop invalid contours; `None` — raw output, no filtering |
| `MinArea` | Min Area | Double | No          | Minimum contour area in px² (default 1.0); contours below this are always dropped (ignored when Filter = None) |

| Output Port | Type      | Description                                        |
|-------------|-----------|----------------------------------------------------|
| Contours    | Point[][] | Array of contours, each an ordered array of points |

---

## FindStripeEdges

Finds the N most prominent sub-pixel edges along a rotated stripe ROI by sampling a 1D profile via bilinear interpolation, applying a derivative kernel (box-difference or Gaussian), and locating peaks with parabolic sub-pixel refinement.

The ROI band (yellow, arrow = scan direction) and one line per detected edge.

![FindStripeEdges in IPLab: a yellow ROI band across seven dark stripes, with an orange line at each of the 14 detected stripe edges](images/findstripeedges-usage.png)

**Kernels.** `Box` (default) weighs every sample within ±`FilterSize/2` equally. `Gaussian` (σ = `FilterSize`/6) weighs the samples next to the edge, so neighbouring edges and image borders disturb it far less. For both, an ideal step of height A scores about A, so `ThresholdValue` is a contrast in gray levels.

![Weights of the Box and Gaussian derivative kernels at FilterSize 60](images/findstripeedges-kernels.png)

Same edge on a real image (`FilterSize` 60, after a 5 px median `NoiseFilter`): Box is pulled up to 2.9 px off; Gaussian stays within 0.15 px.

![A striped image and a pixel-level zoom of one bright line, with the Box and Gaussian edge positions and a reference position](images/findstripeedges-trench-zoom.png)

Switching an existing flow to `Gaussian` moves its edges.

Supports [ROI](#roi). All returned coordinates are in full-image space.

| Key              | Label           | Type   | Connectable | Description |
|------------------|-----------------|--------|-------------|-------------|
| `Image`          | Image           | Object | Yes (Mat)   | Single-channel (grayscale) input Mat |
| `RoiCX`          | ROI Center X    | Double | Yes         | X coordinate of the stripe center in image pixels |
| `RoiCY`          | ROI Center Y    | Double | Yes         | Y coordinate of the stripe center in image pixels |
| `RoiW`           | ROI Width       | Double | Yes         | Length of the stripe along the search axis in pixels |
| `RoiH`           | ROI Height      | Double | Yes         | Height of the stripe perpendicular to the axis; wider stripes average over more rows, reducing noise |
| `RoiAngle`       | ROI Angle (°)   | Double | Yes         | Rotation of the search axis in degrees; 0 = horizontal left-to-right |
| `FilterSize`     | Filter Size     | Int    | No          | Derivative kernel width (min 2, rounded down to even, clamped to at most Length/2); larger = smoother profile, less noise sensitivity. For `Gaussian`, σ = FilterSize / 6 |
| `Kernel`         | Kernel          | Enum   | No          | `Box` (default) — box-difference derivative; `Gaussian` — Gaussian derivative, see above |
| `Threshold`      | Threshold       | Enum   | No          | `Manual` (default) — use Threshold Value; `Auto` — Otsu on the gradient response distribution |
| `ThresholdValue` | Threshold Value | Double | No          | Minimum gradient response to consider as an edge candidate; shown only when Threshold = Manual (default 10) |
| `Polarity`       | Polarity        | Enum   | No          | `Both` (default) — any transition; `DarkToBright` — rising edges only; `BrightToDark` — falling edges only |
| `MaxEdges`       | Max Edges       | Int    | No          | Maximum number of edges to return (default 1) |

| Output Port | Type            | Description |
|-------------|-----------------|-------------|
| Points      | Point2f[]       | Edge center points in full-image coordinates |
| Score       | double[]        | Absolute gradient response at each edge; parallel to Points |
| Lines       | LineSegment2f[] | One line per edge, perpendicular to the stripe axis, spanning the full stripe Width |
| Polarity    | string[]        | Per-edge polarity: `"DarkToBright"` or `"BrightToDark"`; parallel to Points |

All four output arrays share the same index and are always the same length (≤ Max Edges).

---

## DetectLinearEdge

Fits a sub-pixel straight line to a single prominent edge within a rotated ROI. The ROI is divided into `StripeCount` stripes along its height axis; each stripe calls `FindStripeEdgesOperator` internally to locate one edge candidate. Iterative outlier rejection in the ROI's (s, t) coordinate system fits a line through the surviving positions. The `Line` output spans the full ROI height along the fitted line. Inlier `Points` and `Score` are sorted from one end of the ROI to the other so `Points[0]`…`Points[N-1]` form an ordered polyline.

The ROI (yellow, arrow = scan direction), one edge point per stripe (green) and the fitted line (orange).

![DetectLinearEdge in IPLab: a tall yellow ROI across a vertical bright-to-dark edge, green edge points down its length and the orange fitted line through them](images/detectlinearedge-usage.png)

Supports [ROI](#roi).

| Key              | Label           | Type   | Connectable | Description |
|------------------|-----------------|--------|-------------|-------------|
| `Image`          | Image           | Object | Yes (Mat)   | Single-channel (grayscale) input Mat |
| `RoiCX`          | ROI Center X    | Double | Yes         | X coordinate of the ROI center in image pixels |
| `RoiCY`          | ROI Center Y    | Double | Yes         | Y coordinate of the ROI center in image pixels |
| `RoiW`           | ROI Width       | Double | Yes         | ROI extent along the scan direction (perpendicular to the edge) |
| `RoiH`           | ROI Height      | Double | Yes         | ROI extent along the edge direction |
| `RoiAngle`       | ROI Angle (°)   | Double | Yes         | ROI rotation; 0 = edge runs vertically, scan direction is horizontal |
| `StripeCount`    | Stripe Count    | Int    | No          | Number of stripes to split the ROI into; min 2 (default 5) |
| `StripeWidth`    | Stripe Width    | Int    | No          | Height of each stripe in pixels (default 10) |
| `FilterSize`     | Filter Size     | Int    | No          | Derivative kernel width; min 2 (default 5) |
| `Kernel`         | Kernel          | Enum   | No          | `Box` (default) or `Gaussian`; see [FindStripeEdges](#findstripeedges) |
| `Threshold`      | Threshold       | Enum   | No          | `Manual` (default) or `Auto` (Otsu on the gradient distribution) |
| `ThresholdValue` | Threshold Value | Double | No          | Minimum gradient response; shown when Threshold = Manual (default 10) |
| `Polarity`       | Polarity        | Enum   | No          | `DarkToBright` (default) — rising edges only; `BrightToDark` — falling edges only |
| `EdgeSelect`     | Edge Select     | Enum   | No          | Which edge to pick per stripe: `Strongest` (default), `First`, `Last` |
| `MinScore`       | Min Score       | Double | No          | Minimum fraction [0–1] of stripes that must agree, or the operator throws (default 0.5) |

Throws `InvalidOperationException` when fewer than 2 stripe edges survive outlier rejection, or when the inlier fraction falls below `MinScore`.

| Output Port | Type          | Description |
|-------------|---------------|-------------|
| Line        | LineSegment2f | Fitted edge line clipped to the ROI rectangle — full height extent, bounded by ROI width — with sub-pixel float endpoints in full-image coordinates |
| Points      | Point2f[]     | Per-stripe inlier edge positions sorted from one end of the ROI to the other |
| Score       | double[]      | Gradient response strength at each inlier stripe; parallel to Points |

---

## CircleFit

Finds a sub-pixel circle around an estimated center from `StripeCount` radial edge-detection spokes, fit via an outlier-resistant seed and adaptive-threshold refit. **For the full algorithm walkthrough — with diagrams and real algorithm-generated images — see [CIRCLEFIT.md](CIRCLEFIT.md).**

Does not support [ROI](#roi) — the search region is the ring between Radius Min and Radius Max around Center, not a rectangle.

| Key                | Label             | Type   | Connectable | Description |
|--------------------|-------------------|--------|-------------|-------------|
| `Image`            | Image             | Object | Yes (Mat)   | Single-channel (grayscale) input Mat |
| `CenterX`          | Center X          | Double | Yes         | X coordinate of the estimated circle center |
| `CenterY`          | Center Y          | Double | Yes         | Y coordinate of the estimated circle center |
| `RadiusMin`        | Radius Min        | Double | Yes         | Inner radius of the radial search range |
| `RadiusMax`        | Radius Max        | Double | Yes         | Outer radius of the radial search range |
| `StripeCount`      | Stripe Count      | Int    | No          | Number of radial spokes evenly spaced around the circle; min 3 (default 12) |
| `StripeWidth`      | Stripe Width      | Int    | No          | Tangential width of each spoke in pixels (default 10) |
| `FilterSize`       | Filter Size       | Int    | No          | Box-difference derivative kernel width; min 2 (default 5) |
| `Threshold`        | Threshold         | Enum   | No          | `Manual` (default) or `Auto` (Otsu on the gradient distribution) |
| `ThresholdValue`   | Threshold Value   | Double | No          | Minimum gradient response; shown when Threshold = Manual (default 10) |
| `Polarity`         | Polarity          | Enum   | No          | Scan direction is outward (Radius Min → Radius Max). `DarkToBright` (default) — dark near the inner radius, bright near the outer radius |
| `EdgeSelect`       | Edge Select       | Enum   | No          | Which edge to pick per spoke: `Strongest` (default), `First` (nearest Radius Min), `Last` (nearest Radius Max) |
| `Consensus`        | Consensus         | Double | No          | Fraction [0.1–1] of spoke hits kept as inliers after trimming (default 0.8) |
| `MinCircularity`   | Min Circularity   | Double | No          | Minimum circularity, or the operator throws (default 0.5) |
| `OutputDebugImage` | Output Debug Image| Bool   | No          | When `true` (default `false`), produce the `DebugImage` output. Leave off for batch use to skip the drawing cost. |

Throws `InvalidOperationException` when `RadiusMax ≤ RadiusMin`, when fewer than 3 edge candidates are found across all spokes, when fewer than 3 points survive consensus selection, when `Circularity < MinCircularity`, or when the fitted radius falls outside `[RadiusMin, RadiusMax]`.

| Output Port | Type            | Description |
|-------------|-----------------|-------------|
| Center      | Point2f         | Fitted circle center in full-image coordinates |
| Radius      | double          | Fitted circle radius |
| Circularity | double          | One minus the RMS radial error of the `Points` set divided by the fitted radius (1 = perfectly round). Formula and rationale: [CIRCLEFIT.md](CIRCLEFIT.md#stage-3--points-and-circularity) |
| Circles     | CircleSegment[] | The one detected circle, matching Center/Radius |
| Points      | Point2f[]       | Closest `Consensus` fraction of spoke hits to the fitted circle |
| DebugImage  | Mat             | BGR image (only when `OutputDebugImage = true`): every spoke's stripe outline in gray, each detected edge point in green (in `Points`) or red (not in `Points`), and the fitted circle in blue |

---

## TemplateMatch

Finds every occurrence of a selected visual pattern in an image. Use **Edit Template...** in the
operator settings to draw a box around an example of the pattern. You can also mask rectangular
areas that should be ignored, which is useful when part of the pattern changes between images.

Each result includes the match location, size, and confidence score. **Minimum Score** controls how
closely a region must resemble the template. **Maximum Overlap** removes duplicate boxes around the
same occurrence. An optional ROI limits the search to part of the image.

Scaling is supported: set **Minimum Scale** and **Maximum Scale** to a range and choose how many
**Scale Steps** to test. Leave both at 1.0 to search at the template's original size only. It does not
find rotated versions of the pattern. The input and template channels must match each other.

| Key                 | Label           | Type   | Connectable | Description |
|---------------------|-----------------|--------|-------------|-------------|
| `Image`             | Image           | Object | Yes (Mat)   | Image in which to search for the template |
| `TemplatePath`      | Template        | FilePath | No        | Saved template selected or created with **Edit Template...**; see [File paths](#file-paths) |
| `MinScore`          | Minimum Score   | Double | No          | Required match confidence from 0 to 1; higher values are stricter (default 0.8) |
| `MaxMatches`        | Maximum Matches | Int    | No          | Maximum number of results; 0 means unlimited (default 100) |
| `OverlapThreshold`  | Maximum Overlap | Double | No          | How much two result boxes may overlap before the weaker one is removed (default 0.3) |
| `MinScale`          | Minimum Scale   | Double | Yes         | Smallest scale factor to search; 1.0 = template's original size (default 1.0) |
| `MaxScale`          | Maximum Scale   | Double | Yes         | Largest scale factor to search; must be ≥ MinScale (default 1.0) |
| `ScaleSteps`        | Scale Steps     | Int    | Yes         | Number of scale levels to test between MinScale and MaxScale inclusive (default 10) |
| `RoiCX`             | ROI Center X    | Double | Yes         | Center X of the optional axis-aligned search ROI |
| `RoiCY`             | ROI Center Y    | Double | Yes         | Center Y of the optional axis-aligned search ROI |
| `RoiW`              | ROI Width       | Double | Yes         | Search ROI width; zero disables the ROI |
| `RoiH`              | ROI Height      | Double | Yes         | Search ROI height; zero disables the ROI |

| Output Port | Type     | Description |
|-------------|----------|-------------|
| Matches     | Mat      | One row per result: X, Y, Width, Height, and Score; strongest matches first |
| Rectangles  | Rect[]   | Match boxes in full-image coordinates, displayed in the inspector |
| Scales      | double[] | Scale factor of each match, parallel to Rectangles |

The template editor opens on the operator's current input image. Run the flow first, then select the
template region, add or delete mask rectangles as needed, and save it. The saved template path is
assigned to the operator automatically.

---

## Watershed

Marker-based watershed segmentation (`Cv2.Watershed`): grows labeled seed regions outward until they meet the true object boundaries, splitting objects that touch or overlap — the classic coin-counting technique. The operator prepares the markers the same way as the OpenCV tutorial: input labels are shifted by +1 so unlabeled pixels become sure background (label 1), the foreground `Mask` is dilated to form the sure-background boundary, and the uncertain band in between is set to 0 for watershed to resolve.

Typical flow: `Threshold` (Otsu) → `Morphology` (Open) → `DistanceTransform` → `Threshold` (fixed, ~178 = 70% of max distance) → `ConnectedComponents`, then wire the original image, the opened mask, and the `Labels` output into this operator.

See also: [Image Segmentation with Watershed Algorithm – OpenCV Python](https://www.geeksforgeeks.org/computer-vision/image-segmentation-with-watershed-algorithm-opencv-python/) for a worked walkthrough of the same marker-based technique.

| Key                  | Label               | Type   | Connectable | Description                                                                             |
|----------------------|---------------------|--------|-------------|------------------------------------------------------------------------------------------|
| `Image`              | Image               | Object | Yes         | Input Mat (8-bit; color, or grayscale which is promoted to BGR internally)                 |
| `Markers`            | Markers             | Object | Yes         | `CV_32S` seed label map — 0 = background, 1..N = seeds (the `Labels` output of ConnectedComponents) |
| `Mask`               | Mask                | Object | Yes         | Binary single-channel foreground mask the seeds were derived from                          |
| `BackgroundDilation` | Background Dilation | Int    | No          | 3×3 dilation iterations applied to `Mask` to form the sure-background border (default 3)   |

| Output Port | Type       |
|-------------|------------|
| Contours    | Point[][]  |
| Labels      | Mat        |
| Count       | int        |

`Contours` is one polygon per separated object, extracted directly from the final label map (same shape and convention as [FindContours](#findcontours)'s output — draw or measure it the same way). `Labels` is the final `CV_32S` label map using the OpenCV convention (−1 = boundary, 1 = background, 2..N+1 = objects); `Count` is the number of seed regions.

---

## DistortionCalibration

Detects checkerboard corners using a rotation-invariant saddle filter, infers the grid topology, and (optionally) writes a corner-correspondence calibration file for use with the `Undistort` operator. Requires a single-channel (grayscale) input. The display image is the saddle-response heatmap or a grid-index label overlay, depending on `ShowHeatmap` / `ShowLabels`.

Because the file records where each physically-regular grid corner actually appears in the image, it implicitly captures **all three sources of geometric error in a single pass**: lens distortion (barrel/pincushion warp), camera rotation (the grid axes are canonicalized to horizontal/vertical), and perspective tilt (each cell's corners encode the local scale and shear). The paired `Undistort` operator reverses all three simultaneously — no camera model, no decomposition into intrinsics or distortion coefficients.

Fails when too few inlier corners survive grid inference — i.e. no recognisable checkerboard, or parameters that don't suit the square size.

When **Square Size (mm)** is greater than 0, the physical edge length of one checkerboard square is divided by the measured pixel pitch to emit the `MmPerPixel` scale output; otherwise the scale is unknown and `MmPerPixel` is null.

The schema of the resulting calibration data file can be found at [IPLab.Core/Models/CalibrationData.cs](../IPLab.Core/Models/CalibrationData.cs).

| Key              | Label                 | Type   | Connectable | Description |
|------------------|-----------------------|--------|-------------|-------------|
| `Image`          | Image                 | Object | Yes (Mat)   | Single-channel (grayscale) input Mat |
| `KernelHalfSize` | Square Half-Size (px) | Int    | No          | Half the checkerboard square edge in pixels; sets the saddle kernel size (default 7, min 2) |
| `MinResponse`    | Min Response          | Double | No          | Minimum relative saddle response for a corner peak, 0–1 (default 0.45) |
| `ShowHeatmap`    | Show Response Heatmap | Bool   | No          | When `true`, the display image is the saddle-response heatmap (default false) |
| `ShowLabels`     | Show Grid Indices     | Bool   | No          | When `true`, the display image is the input annotated with grid (col,row) labels (default false) |
| `AnchorX`        | Anchor X              | Double | No          | Normalized X (0–1) of the grid origin anchor; seeds grid inference and indexing (default 0.5) |
| `AnchorY`        | Anchor Y              | Double | No          | Normalized Y (0–1) of the grid origin anchor (default 0.5) |
| `SquareSizeMm`   | Square Size (mm)      | Double | No          | Physical edge length of one square in mm; when > 0 enables the `MmPerPixel` output (default 0 = disabled) |
| `OutputFilePath` | Output File Path      | FilePath | No        | When set, the calibration data is written to this path; left blank to skip saving; see [File paths](#file-paths) |

| Output Port      | Type               | Description |
|------------------|--------------------|-------------|
| Image            | Mat?               | Saddle heatmap or grid-index label overlay (per Show* flags); null when both are off |
| GridCorners      | Point2f[]          | Matched grid-crossing corners (the calibration correspondences) |
| GridLines        | LineSegmentPoint[] | Line segments connecting adjacent matched corners |
| Corners          | Point2f[]          | All raw sub-pixel corner peaks before grid matching |
| InlierCount      | int                | Number of matched grid corners |
| RotationAngleDeg | double             | Estimated board rotation, −90..+90° |
| MmPerPixel       | double?            | mm-per-pixel scale (Square Size ÷ pixel pitch); null when Square Size (mm) ≤ 0 |
| CalibFilePath    | string?            | Path the calibration file was written to; null when Output File Path is blank |

Does not support ROI.

---

## Undistort

Simultaneously corrects lens distortion, camera rotation, and perspective tilt in a single warp pass, using a corner-correspondence calibration file produced by `DistortionCalibration`. For each output pixel the operator finds the enclosing grid cell and bilinear-blends the four corner source positions to determine where to sample in the original image, then remaps via `Cv2.Remap`. The output is axis-aligned — checkerboard rows and columns are horizontal and vertical — with black fill where calibration coverage is absent. No camera model or distortion coefficients are needed; all corrections are implicit in the stored corner correspondences.

The input image size must match the size recorded in the calibration file. The dense warp maps are expensive to build, so they are cached and rebuilt only when the calibration file (path or last-write time) or the input image size changes.

Fails when the input is empty, the calibration file is missing/blank, the image size disagrees with the file, or the file has fewer than 4 distinct corners or no precomputed pitch (regenerate it by re-running `DistortionCalibration`).

| Key              | Label            | Type   | Connectable | Description |
|------------------|------------------|--------|-------------|-------------|
| `Image`          | Image            | Object | Yes (Mat)   | Input Mat to undistort |
| `CalibFilePath`  | Calibration File | FilePath | Yes (string)| Path to a calibration file written by `DistortionCalibration`; see [File paths](#file-paths) |

| Output Port | Type | Description |
|-------------|------|-------------|
| Image       | Mat  | Warp-corrected, axis-aligned image with black fill outside calibration coverage |

Does not support ROI.

---

## LoopStart

Marks the start of a flat loop body. `Source` defines the collection being iterated; `Count` is
derived from it. `Mode` controls execution:

- **Discrete** — runs the body exactly once for the user-set `Index`. Use this for interactive
  single-item debugging.
- **Serial** — runs all iterations 0..Count-1 in order. Default.
- **Parallel** — runs all iterations concurrently.

For a body operator the inspector shows a single iteration: the `Index` iteration in Discrete mode,
and the last iteration (`Count`-1) in Serial and Parallel mode. To inspect one item of a
full loop, switch to Discrete and set `Index`. `LoopStart` does not expose the selected item
directly; downstream operators consume the original source plus `Index` through ordinary upstream
wiring.

`Source` must be a `Mat` or a non-string `IEnumerable`. For a `Mat`, count is `Rows`. For a
collection, count is the number of items.

| Key      | Label  | Type   | Connectable | Description |
|----------|--------|--------|-------------|-------------|
| `Source` | Source | Object | Yes         | Mat or non-string collection that defines the loop count |
| `Index`  | Index  | Int    | No          | The only iteration that runs in Discrete mode |
| `Mode`   | Mode   | Enum   | No          | `Discrete` / `Serial` / `Parallel`; default `Serial` |

| Output Port | Type |
|-------------|------|
| Index       | int  |
| Count       | int  |

---

## LoopEnd

Marks the end of a flat loop body. `LoopEnd` itself is a stateless pass-through — the runtime
accumulates its per-iteration values. After all iterations complete, downstream operators receive
`Out1`–`Out4` as `object?[]` arrays indexed by loop iteration. An iteration that throws leaves
`null` in its slot, and the paired `LoopStart` is marked failed with the failing indices.

`Index` should be wired from the paired `LoopStart.Index`; this identifies which start/end nodes
belong together.

**Inspector:** selecting `LoopEnd` draws the overlays of every iteration and of all four ports on
one image, the nearest upstream image. Each iteration's value is drawn as it is on the operator that
produced it: a `Point2f[]` gives crosses, a `Point2f[][]` or `Point[][]` gives contours, and a single
item such as one `LineSegment2f` is drawn on its own; `null` slots are skipped. Drawn types:
`LineSegment2f`, `LineSegmentPoint[]`, `Point2f[]` (crosses), `Point2f[][]` / `Point[][]`
(contours), `CircleSegment[]`, `KeyPoint[]` and `Rect[]`. Other values, such as a `double[]`, are
listed in the Data tab only. Circles, blobs and rectangles are each drawn alone, in that order of
precedence; lines, crosses and contours are drawn together.

| Key     | Label | Type   | Connectable | Description |
|---------|-------|--------|-------------|-------------|
| `Index` | Index | Object | Yes (int)   | Index from the paired LoopStart |
| `In1`   | In 1  | Object | Yes         | First value to collect |
| `In2`   | In 2  | Object | Yes         | Second value to collect |
| `In3`   | In 3  | Object | Yes         | Third value to collect |
| `In4`   | In 4  | Object | Yes         | Fourth value to collect |

| Output Port | Type   |
|-------------|--------|
| Out1        | object |
| Out2        | object |
| Out3        | object |
| Out4        | object |

---

## ROI

Operators that support ROI expose five extra connectable Double parameters with the following keys and labels:

| Key        | Label        | Description |
|------------|--------------|-------------|
| `RoiCX`    | ROI Center X | X coordinate of the ROI center |
| `RoiCY`    | ROI Center Y | Y coordinate of the ROI center |
| `RoiW`     | ROI Width    | ROI width (or stripe length for rotated operators) |
| `RoiH`     | ROI Height   | ROI height (or stripe height for rotated operators) |
| `RoiAngle` | ROI Angle (°)| Rotation angle; 0 = axis-aligned |

When `RoiW` and `RoiH` are both 0 (the default) the operator runs on the full image. `RoiAngle` is only meaningful for rotated-ROI operators (FindStripeEdges, DetectLinearEdge).

**Image-output operators** (Morphology, Threshold, InvertImage, NoiseFilter): the effect is confined to the ROI rectangle; pixels outside it are copied unchanged from the input.

**Detection operators** (DetectCircles, ConnectedComponents, FindContours, DetectSimpleBlobs): detection runs only within the ROI region, and all returned coordinates are expressed in full-image space.

**Rotated-ROI detection operators** (FindStripeEdges, DetectLinearEdge): support `RoiAngle`; the ROI is sampled directly in image space using bilinear interpolation, and all output coordinates are in full-image space.

**Scalar-output operators** (Sharpness): like the rotated-ROI detection operators, the ROI is warped by `RoiAngle` and cropped before computing the score — but since the result is a single number rather than coordinates, there is no back-projection step.

In both cases, if the rectangle lies entirely outside the image bounds after clamping, image-output operators return the input unchanged, detection operators return an empty result, and Sharpness returns a score of `0`.

All five parameters are connectable, so they can be wired to outputs of upstream operators (e.g. a detected bounding box driving the ROI of a downstream filter). Operators that support ROI also expose **RoiX**, **RoiY**, **RoiW**, **RoiH**, **RoiAngle** as output ports, so their ROI values can be forwarded to downstream operators.

---

## CSharpScript

Executes a user-written C# snippet loaded from a `.cs` file on disk. The file is compiled with Roslyn (`Microsoft.CodeAnalysis.CSharp.Scripting`) at first use and cached for the whole process, so operators that share a script compile it once; if the file's modification date changes the script is recompiled automatically on the next pipeline run.

**Preloading:** the first compile in a process starts Roslyn and takes about 1–3 s; each further script about 0.1 s. `await flowEx.PreloadAsync()` compiles every script the flow references ahead of the first run. Calling it again compiles only scripts whose path or file changed. It throws an `AggregateException` naming each operator whose script failed, after compiling the others. A run that starts while a preload is compiling waits for that compile instead of starting its own. IPLab preloads in the background when a flow opens, after Save As, and when the settings panel closes.

The script body is plain top-level C# (no namespace or class declaration). The following variables are pre-defined:

- `In1`, `In2`, `In3`, `In4` — (`object?`) — values from wired upstream ports; `null` when not connected.
- `Image` — (`Mat?`) — assign a Mat to send it to the primary image output port.
- `Out1`, `Out2`, `Out3`, `Out4`, `Out5` — (`object?`) — assign any value to send it to the corresponding output port.

Auto-imported namespaces: `System`, `System.Linq`, `System.Collections.Generic`, `OpenCvSharp`, `OpenCvSharp.Features2D`, `IPLab.Core.Models`.

**Security note:** scripts run with full trust inside the IPLab process. There is no sandboxing. Only load scripts from sources you trust.

**Example — image filter:**
```csharp
var src = (Mat)In1;
var dst = new Mat();
Cv2.GaussianBlur(src, dst, new Size(5, 5), 0);
Image = dst;
```

**Example — filter array output and pass image through:**
```csharp
var circles = (CircleSegment[])In2;
var big     = circles.Where(c => c.Radius > 20).ToArray();
Image = (Mat)In1;   // pass image through unchanged
Out1  = big;        // filtered circle array
Out2  = big.Length; // scalar count
```

**Debugging in-script:** use `Console.WriteLine`, `Cv2.ImWrite`, or `Cv2.ImShow` / `Cv2.WaitKey` directly in the script. A standalone debug runner project can be scaffolded via the "Scaffold debug project" button in the operator settings.

### File paths

`ScriptPath` and every other parameter of type `FilePath` may be absolute or relative. A relative path resolves against the **folder of the flow file**, so keep a flow and its scripts together: `flows/stripes.ipl` with `ScriptPath = "Scripts/edges.cs"` runs `flows/Scripts/edges.cs`, from the source folder in IPLab and from an application's output folder alike. A flow with no file (not saved yet, or deserialized without a folder) resolves relative paths against the application's folder. Only that one folder is tried; the process's working directory is never used.

- Load a flow with `FlowDefSerializer.Load(path, registry)` so it knows its folder; `Deserialize(json, registry, baseDirectory)` takes the folder explicitly.
- `FlowEx` resolves `FilePath` parameters, literal or wired, before calling `Execute`, so operators always receive full paths. Code that calls `Execute` directly resolves them with `FlowPaths.Resolve(path, baseDirectory)`.
- **Browse / Create Script...** stores a script inside the flow file's folder as a relative path, and any other script (or any script of an unsaved flow) as a full path.
- The settings panel shows the resolved full path as a link under the value; click it to show the file in Explorer. "(not found)" marks a path with no file there.
- `LoadImage`'s image list is not a `FilePath` parameter: its paths are used as given.

Does not support ROI.

| Key          | Label       | Type   | Connectable | Description                               |
|--------------|-------------|--------|-------------|-------------------------------------------|
| `ScriptPath` | Script Path | FilePath | No        | Path to the `.cs` script file; see [File paths](#file-paths) |
| `In1`        | In 1        | Object | Yes         | First wired input (wildcard type)         |
| `In2`        | In 2        | Object | Yes         | Second wired input (wildcard type)        |
| `In3`        | In 3        | Object | Yes         | Third wired input (wildcard type)         |
| `In4`        | In 4        | Object | Yes         | Fourth wired input (wildcard type)        |

| Output Port | Type   |
|-------------|--------|
| Image       | Mat    |
| Out1        | Object |
| Out2        | Object |
| Out3        | Object |
| Out4        | Object |
| Out5        | Object |
