# IPLab – Interface Design

## Core Interfaces

```mermaid
classDiagram
    direction TB

    class IOperatorType {
        <<interface>>
        +string TypeName
        +string Icon
        +IReadOnlyList~ParameterDescriptor~ ParameterSchema
        +IReadOnlyList~OutputPortDescriptor~ OutputPorts
        +Execute(parameters: ParameterValue[]) object
    }

    class IOperator {
        <<interface>>
        +string Id
        +string DisplayName
        +IOperatorType Type
        +IReadOnlyList~ParameterValue~ Parameters
        +IReadOnlyList~Dependency~ Dependencies
        +Execute() object
    }

    class IFlowDef {
        <<interface>>
        +IReadOnlyList~IOperator~ Operators
        +Validate() ValidationResult
    }

    class IFlowLayout {
        <<interface>>
        +IReadOnlyList~OperatorLayout~ Operators
        +IReadOnlyList~DependencyLayout~ Dependencies
    }

    class IFlowEx {
        <<interface>>
        +IFlowDef Flow
        +RunAll()
        +RunSingle(operatorId: string)
        +IReadOnlyDictionary~string,object~ IntermediateResults
        +IReadOnlyDictionary~string,OperatorStatus~ Statuses
        +IReadOnlyDictionary~string,Exception~ Exceptions
        +ClearResults()
    }

    class IFlow {
        <<interface>>
        +IFlowDef Def
        +IFlowLayout Layout
    }

    IOperator --> IOperatorType : instance of
    IFlowDef "1" *-- "many" IOperator : contains
    IFlowEx --> IFlowDef : bound to
    IFlow *-- IFlowDef
    IFlow *-- IFlowLayout
```

## Supporting Types

```mermaid
classDiagram
    direction LR

    class ParameterValue {
        +string Name
        +object? Value
        +SourceRef? Source
    }

    class SourceRef {
        +string OperatorId
        +string Port
    }

    class OutputPortDescriptor {
        +string Name
        +Type DataType
        +bool IsDisplayImage
    }

    class ParameterDescriptor {
        +string Name
        +string Label
        +ParameterType Type
        +Type? ConnectableType
        +object? DefaultValue
        +object? Min
        +object? Max
        +string[]? Options
        +IReadOnlyList~ParameterDescriptor~? Children
    }

    class ParameterType {
        <<enumeration>>
        Int
        Double
        Bool
        String
        Enum
        Group
    }

    class Dependency {
        +string DependencyId
        +string OperatorId
    }

    class OperatorLayout {
        +string OperatorId
        +Point Position
        +IReadOnlyList~ResultDisplayOption~ ResultDisplayOptions
    }

    class DependencyLayout {
        +string DependencyId
        +ConnectionSide SourceSide
        +ConnectionSide TargetSide
    }

    class ConnectionSide {
        <<enumeration>>
        Left
        Top
        Right
        Bottom
    }

    class OperatorStatus {
        <<enumeration>>
        NotRun
        Running
        Success
        Failed
        Disabled
    }

    class ResultDisplayOption {
        <<enumeration>>
        ImagePreview
        TextData
        Overlay
    }

    ParameterValue --> SourceRef : wired via
    ParameterDescriptor --> ParameterType : typed by
    ParameterDescriptor "1" *-- "0..*" ParameterDescriptor : children (Group only)
```

## Responsibilities

| Interface | Responsibility |
|---|---|
| `IOperatorType` | The operator **template** — type name, icon, parameter schema (structure + constraints), output port names, and the OpenCV execution logic. Shared across all instances of the same type. |
| `IOperator` | A specific operator **instance** in a flow — ID, display name, reference to its `IOperatorType`, current parameter values (literal or wired), and direct dependencies. |
| `IFlowDef` | The serializable flow **definition** — the list of operator instances. Also owns flow-level validation (no circular dependencies, every wire's source an ancestor of its operator). Saved as JSON for headless use. |
| `IFlowLayout` | The **visual layout** — canvas positions per operator, and the connection side (Left/Top/Right/Bottom) for each end of a dependency line. Serialized alongside `IFlowDef` in the project file, but not needed for headless execution. |
| `IFlowEx` | Standalone runtime **executor**, constructed from an `IFlowDef`. Runs the full flow or a single operator. Owns all intermediate results (OpenCV `Mat`, contours, etc.) and per-operator status. Transient — created on demand, never serialized. |
| `IFlow` | The **open project document** — holds `IFlowDef` and `IFlowLayout`. This is what the desktop app keeps in memory. Not serialized itself; its two parts are serialized separately. |

## Operator Class vs. Instance

`IOperatorType` is the template. `IOperator` is the instance. The same type can appear multiple times in a flow with different IDs, names, and parameter values:

```
NoiseFilterType
  ├── O21  "LeftEdgeBlur"   Method=Median  KernelSize=5
  └── O34  "RightEdgeBlur"  Method=Median  KernelSize=9
```

## Parameters: Values vs. Wired Sources

Each parameter in an operator instance carries either a literal `value` or a `source` reference (a wire) — never both. A `source` points to a named output port on an ancestor operator (see below).

`ParameterDescriptor.ConnectableType` declares whether a parameter can accept a wired source, and of which type. A `FilePath` parameter may hold a relative path; see [File paths](OPERATORS.md#file-paths). Constraints (`Min`, `Max`, `Options`) live on the descriptor in `IOperatorType` — they are never serialized into the instance JSON.

## Dependencies (Lines) vs. Wires

Operators are linked in two different ways:

| | **Dependency** (line) | **Wire** |
|---|---|---|
| Means | *This operator runs after that one.* Execution order only. | *This parameter takes that operator's output port.* Data flow. |
| Stored in | `IOperator.Dependencies` | `ParameterValue.Source` |
| In the UI | Drawn as a line between two nodes. | Not drawn; chosen in the parameter's source picker. |
| Rule | **Transitive**: A → B and B → C mean C runs after A. | Its source must be an **ancestor**: an operator that reaches this one through lines. |

![Lines A → B → C and A → D; a dashed wire from A into C is allowed, a dashed wire from D into C is not](images/dependencies-lines-vs-wires.png)
C may take a wire from A without its own A → C line, because A → B → C already orders them. D runs after A but is not an ancestor of C, so C cannot take a wire from D.

Draw only the lines that ordering needs: a line already implied by a path adds nothing and clutters the canvas. The source picker lists the output ports of every ancestor, and deleting a line clears any wire whose source is no longer an ancestor. A wire from a non-ancestor would read a result that may not exist yet, since that operator can run after this one or in parallel with it.

A dependency has **one entry per unique upstream operator**, however many parameters are wired to that operator.

Dependency ID format: `D_{sourceOperatorId}_{targetOperatorId}` (e.g. `D_O2_O3`). This uniquely identifies the visual connection line between the two nodes and is the key used by `IFlowLayout.Dependencies` to store connector sides.

If an operator has two parameters both wired from the same upstream operator, there is still only one `Dependency` (one line) but two `ParameterValue.Source` entries.

Visual connections and `Dependency` entries are always 1-to-1: one visual line = one `Dependency` = one `DependencyLayout`. Duplicate connections from the same source to the same target are not allowed; drawing one replaces the previous.

## Validation

`IFlowDef.Validate()` must verify:
1. All operator IDs are unique.
2. Every `ParameterValue.Source` references an ancestor of its operator: an operator that reaches it through dependencies. *(`FlowDef.Validate()` still requires a direct dependency.)*
3. Every `ParameterValue.Source` port name exists in the referenced operator type's `OutputPorts`. *(implemented)*
4. No circular dependencies exist in the dependency graph.
5. The port's `DataType` is compatible with the target parameter's `ConnectableType`, via `PortTypeCompat.IsCompatible`. Rules: `typeof(object)` port feeds any parameter; `null` or `typeof(object)` `ConnectableType` accepts any port; `double` parameter accepts `int` port (widening); otherwise `ConnectableType.IsAssignableFrom(portDataType)`. *(implemented)*

## Serialization

| Artifact | Contains | Used for |
|---|---|---|
| Flow JSON | `IFlowDef` only | Headless production execution, version control, export |
| Project file | `IFlowDef` + `IFlowLayout` | Saving and restoring the full desktop session |

`IFlowEx` is always reconstructed at runtime — it is never serialized.

## Key Design Rules

- `IFlowDef` is the **serializable core** — simple, stable, versionable. No OpenCV types, no runtime state.
- `IFlowEx` owns all **heavy runtime data** (images, contours, keypoints). Results are keyed by operator ID string; `IFlowDef` enforces ID uniqueness.
- `IFlowLayout` has **no execution dependency** — `IFlowEx` never reads it.
- `IOperatorType.ParameterSchema` describes parameter **structure and constraints**. `IOperator.Parameters` holds the **current values** for this instance.
