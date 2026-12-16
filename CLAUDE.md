# IPLab – Project Notes for Claude

## Project Goal

IPLab is a C# desktop tool for visually building, tuning, and debugging OpenCV image-processing pipelines.

> IPLab is an offline C# desktop tool for visually building, tuning, and debugging OpenCV image-processing pipelines on saved images, with live previews of each stage and export as C# code or JSON pipeline definitions.

## Current Scope

First version: **offline image processing only** — no live camera, no video, no real-time constraints. The user loads saved image files and builds processing flows around them.

## Main Workflow

1. Open an image or image set.
2. Build an image-processing flow visually.
3. Add processing steps (operators).
4. Connect operators together.
5. Run the full flow or individual operators.
6. Inspect the output of each operator.
7. Tune parameters.
8. Export the flow as JSON + executor module.

## Terminology

**Operator** — one processing step in the flow (Load image, Blur, Threshold, Find contours, etc.). Each operator has inputs, outputs, parameters, execution status, and a displayable result.

**Flow** — the complete visual pipeline: which operators exist, how they are connected, what parameters each uses, enough to save/load/execute.

**Dependency (line)** — an execution-order link drawn as a line between two operators: the target runs after the source. Transitive: A → B → C orders C after A without an A → C line.

**Wire** — a parameter's source: which output port of which operator feeds it (`ParameterValue.Source`). Not drawn; chosen in the parameter's source picker. The source must be an ancestor of the operator (reachable through lines). See [Dependencies (lines) vs. wires](docs/DESIGN.md#dependencies-lines-vs-wires).

**FlowEx** — the runtime executor. Responsibilities: run full flow or a single operator, resolve dependencies, store intermediate results (Mat objects, contours, etc.), report status and errors.

## Task guide

Check [the backlog](docs/TODO.md) first, then read the documents relevant to your task. Update this list when adding, moving or removing project Markdown files.

- **Architecture and workflow** — [Core design](docs/DESIGN.md), [loop plan](docs/loop%20plan.md), [Nodify workflow guide](docs/nodify-workflow-implementation-guide.md)
- **Image processing** — [Core implementation rules](IPLab.Core/CLAUDE.md), [operator catalogue](docs/OPERATORS.md), [edge operator runtime notes](new_tasks/edge-operator-runtime.md)
- **Desktop UI** — [UI and Nodify rules](IPLab.UI/CLAUDE.md), [RControls](3rd/RControls/RControls.md)
- **Libraries and scripts** — [Core package README](IPLab.Core/README.md), [logging](common/Log/readme.md), [Waviness](scripts/Waviness/README.md)
- [Agent entry point](AGENTS.md)

**Rule: before starting any task, check [docs/TODO.md](docs/TODO.md) for an entry that covers or overlaps it.** If one exists, tell the user and follow the design it describes (or discuss the differences). When the task is done, delete that entry.

## Documentation

**Rule: prefer images to long text in the docs.** One informative image (a chart, an annotated crop, a before/after) with a one-line caption replaces paragraphs of explanation. Keep the prose short and let the image carry the explanation.

**Rule: doc captions and alt text describe what the image shows about the operator, never what the image is or where it comes from.** Leave the application out of scope: no names of samples, products, materials or customer jobs (e.g. "foil", "trench"), only what is visible (the ROI, the stripes, the detected edges).

**Rule: when documentation of image-processing behaviour is added or changed (what an operator does to an image, what it detects, how its parameters change the result), ask the user which image to use before writing that section.** Other documentation (file handling, the UI, the runtime, APIs) needs no image unless the user asks for one. Propose concrete candidates (what it would show and from which data), and generate the chosen one. Store doc images under `docs/images/`, named `<operator-or-topic>-<what>.png` (e.g. `findstripeedges-kernels.png`), and link them with relative paths.

## Design Decisions

**Backward compatibility:** IPLab has no users yet, so backward compatibility is not a goal for now. Change APIs, parameters, defaults, JSON schemas and behaviour freely when that gives a better design; no shims, deprecated aliases or migration code. The docs describe only the current behaviour: no "previously…", "existing flows keep…" or migration notes.

**Flow layout:** Free node graph (not a step list), supporting multiple paths and parallel execution.

**Operator interface:** Each operator exposes an auto-generated ID (`O` + number), a type name, and a user-selected display name.

**Non-image data between operators:** Strongly typed at the interface level, stored in runtime memory as `object`.

**Parameter UI generation:** Each operator is self-describing and tells the UI how to render its parameters. Operator-specific actions or modal editors are registered separately in `IPLab.UI.Services.OperatorEditorRegistry`; do not add operator-type checks and bespoke buttons to the generic settings-panel XAML.

**Partial recomputation:** Not supported in MVP. Any parameter change triggers full re-execution.

**Memory management:** No special treatment for large images in MVP.

**Plugin system:** Built-in operators only. Extensibility deferred beyond MVP.

## Resolved Decisions

- **Flow data model:** `FlowDef` → list of `Operator` records, each with `Id`, `DisplayName`, `Type` (`IOperatorType`), `Parameters` (`ParameterValueCollection` — addressable and editable by name like a dictionary), `Dependencies` (`Dependency[]`). Serialized as pretty-printed camelCase JSON via `FlowDefSerializer` (no attributes — private DTO classes inside the serializer).
- **Operator registry:** `OperatorRegistry.CreateDefault()` auto-discovers all concrete `IOperatorType` implementations via reflection — no manual registration needed.
- **Export format:** JSON flow file + compatible runtime executor. No code generation in MVP.
- **Typed output ports:** `IOperatorType.OutputPorts` is `IReadOnlyList<OutputPortDescriptor>`; each port carries `Name`, `DataType: System.Type`, and `IsDisplayImage: bool`. Set `IsDisplayImage = true` on the port whose rendered bitmap the inspector should show; the inspector takes the first such port. `ParameterDescriptor` carries an optional `ConnectableType: Type?`, the CLR type the parameter accepts when wired. An omitted/null `ConnectableType` means the UI does not expose that parameter as connectable; `typeof(object)` is the wildcard type. Compatibility is checked by `PortTypeCompat.IsCompatible`: `typeof(object)` accepts dynamic values, `double` accepts `int` (widening), and other types use assignability. Wire-only parameters (e.g. Image inputs) omit `Type` (defaults to `ParameterType.Object` = no UI control) and declare a `ConnectableType` such as `typeof(Mat)`. Image ports all use `typeof(Mat)`; grayscale vs. colour is not distinguished at this level.

## Operator Status & Failure

An operator fails in exactly one way: **`Execute` throws.** `FlowEx` catches it, marks the node failed, and (via `IOperatorResult`) records the exception and how long the call ran before it failed. There is no separate "logical failure" signalling convention — no well-known boolean output port (the former `"Found"` convention has been retired; `CircleFitOperator` and `DetectLinearEdgeOperator` used to expose it and now throw instead, matching every other operator).

**Resolved:** an operator whose primary task didn't succeed (nothing detected/fitted/calibrated) throws `InvalidOperationException` with a message naming which criterion failed. Collection detectors that can legitimately find *nothing* without that being a failure (e.g. `TemplateMatch`, `DetectSimpleBlobs`) return correctly-shaped empty outputs (`Rect[]`, zero-row `Mat`, etc.) instead of throwing — an empty collection is a valid successful execution.

**Per-operator failure criteria (examples):**
- `DistortionCalibrationOperator` — throws when fewer than the minimum inlier count of corners survive grid inference (image has no recognisable checkerboard, or parameters don't suit the square size).
- `CircleFitOperator` / `DetectLinearEdgeOperator` — throw when too few edge candidates survive outlier rejection, or when the fit doesn't meet `MinCircularity`/`MinScore`/radius-range criteria. A degenerate/unset ROI is not a failure for `DetectLinearEdgeOperator` — it returns empty outputs (the node hasn't been configured yet, which is expected while building a flow).
- Collection detection operators — return empty typed outputs when nothing was detected.
- Transform/filter operators — typically can only fail by exception (bad input size, wrong channel count, etc.).

## Open Questions

1. How should multiple outputs be represented — overlaid on the image, or shown in the textual result panel?
2. Where should the parameter settings panel open when an operator is double-clicked?

## NuGet Distribution

`IPLab.Core` is published as a local NuGet package so external solutions can consume it without a source reference. `IPLab.Core/README.md` is the NuGet-facing readme (shown on nuget.org) — it is included in the package via `<PackageReadmeFile>`.

- **Pack command:** `dotnet pack IPLab.Core\IPLab.Core.csproj -c Release -o .\nupkg` — always output here, nowhere else. Do not copy or pack into `%USERPROFILE%\LocalNuGet\` or any other feed directory.
- **Version:** bump `<Version>` in `IPLab.Core\IPLab.Core.csproj` before packing a new release.
- Publishing to nuget.org from the `.\nupkg` output is a manual step the user does themselves — do not upload/push it.

## MVP Feature List

- Open image, add operators visually, connect into a linear flow
- Run all / run selected
- Preview output image per operator
- Show textual result per operator
- Edit parameters
- Show operator status colors (not run / running / success / failed / disabled)
- Save/load flow as JSON
- Execute saved flow through `FlowEx`
- Edit flow as JSON in the pipeline editor (JSON view tab), with live two-way sync to graph view
