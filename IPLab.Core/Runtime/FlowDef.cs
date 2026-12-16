using System.Collections.ObjectModel;
using IPLab.Core.Interfaces;
using IPLab.Core.Models;

namespace IPLab.Core.Runtime;

/// <summary>Mutable, WPF-observable collection of operators forming a processing pipeline.</summary>
public class FlowDef : IFlowDef
{
    private readonly ObservableCollection<IOperator> _operators;
    private readonly ReadOnlyObservableCollection<IOperator> _readOnlyOperators;

    /// <summary>Initializes a new <see cref="FlowDef"/>, optionally pre-populated with operators.</summary>
    /// <param name="operators">The operators in the flow.</param>
    /// <param name="baseDirectory">The folder relative file paths resolve against; see <see cref="BaseDirectory"/>.</param>
    public FlowDef(IEnumerable<IOperator>? operators = null, string? baseDirectory = null)
    {
        _operators = new ObservableCollection<IOperator>(operators ?? []);
        _readOnlyOperators = new ReadOnlyObservableCollection<IOperator>(_operators);
        BaseDirectory = baseDirectory;
    }

    /// <inheritdoc/>
    public string? BaseDirectory { get; }

    // IReadOnlyList<T> for the interface contract; the runtime type is
    // ReadOnlyObservableCollection so WPF bindings still receive CollectionChanged events.
    /// <inheritdoc/>
    public IReadOnlyList<IOperator> Operators => _readOnlyOperators;

    /// <inheritdoc/>
    public void AddOperator(IOperator op) => _operators.Add(op);

    /// <inheritdoc/>
    public void RemoveOperator(string operatorId)
    {
        var op = _operators.FirstOrDefault(o => o.Id == operatorId);
        if (op is not null) _operators.Remove(op);
    }

    /// <inheritdoc/>
    public ValidationResult Validate()
    {
        var errors = new List<string>();
        var ids = new HashSet<string>();

        foreach (var op in Operators)
            if (!ids.Add(op.Id))
                errors.Add($"Duplicate operator ID: {op.Id}");

        foreach (var op in Operators)
            foreach (var dep in op.Dependencies)
                if (!ids.Contains(dep.OperatorId))
                    errors.Add($"Operator '{op.Id}' references unknown dependency '{dep.OperatorId}'.");

        foreach (var op in Operators)
        {
            var declaredDeps = op.Dependencies.Select(d => d.OperatorId).ToHashSet();
            foreach (var pv in op.Parameters)
                if (pv.Source is { } src && !declaredDeps.Contains(src.OperatorId))
                    errors.Add($"Operator '{op.Id}' wires parameter '{pv.Name}' from '{src.OperatorId}' but that operator is not listed in its dependencies.");
        }

        // Check that wired port names exist and their types are compatible.
        var opById = Operators.ToDictionary(o => o.Id);
        foreach (var op in Operators)
        {
            foreach (var pv in op.Parameters)
            {
                if (pv.Source is not { } src) continue;
                if (!opById.TryGetValue(src.OperatorId, out var srcOp)) continue;

                var portDesc = srcOp.Type.OutputPorts.FirstOrDefault(p => p.Name == src.Port);
                if (portDesc is null)
                {
                    errors.Add($"Operator '{op.Id}' wires parameter '{pv.Name}' from port '{src.Port}' on '{src.OperatorId}', but that port does not exist.");
                    continue;
                }

                var paramDesc = op.Type.ParameterSchema.FirstOrDefault(p => p.Name == pv.Name);
                if (paramDesc is not null && !PortTypeCompat.IsCompatible(paramDesc.ConnectableType, portDesc.DataType))
                    errors.Add($"Operator '{op.Id}': parameter '{pv.Name}' ({paramDesc.Type}) is not compatible with port '{src.Port}' on '{src.OperatorId}' ({portDesc.DataType.Name}).");
            }
        }

        ValidateLoopEndPairs(opById, errors);

        if (HasCycle())
            errors.Add("Flow contains circular dependencies.");

        return errors.Count == 0 ? ValidationResult.Ok() : ValidationResult.Fail([.. errors]);
    }

    private void ValidateLoopEndPairs(
        IReadOnlyDictionary<string, IOperator> opById,
        List<string> errors)
    {
        foreach (var loopEnd in Operators.Where(o => o.Type.TypeName == "LoopEnd"))
        {
            var indexParam = loopEnd.Parameters.FirstOrDefault(p => p.Name == "Index");
            if (indexParam?.Source is not { } source)
            {
                errors.Add($"LoopEnd operator '{loopEnd.Id}' must wire its Index parameter from a LoopStart Index output.");
                continue;
            }

            if (!opById.TryGetValue(source.OperatorId, out var sourceOp))
                continue;

            if (sourceOp.Type.TypeName != "LoopStart" || source.Port != "Index")
                errors.Add($"LoopEnd operator '{loopEnd.Id}' must wire its Index parameter from a LoopStart Index output.");
        }
    }

    private bool HasCycle()
    {
        var inDegree = Operators.ToDictionary(o => o.Id, _ => 0);
        var graph = Operators.ToDictionary(o => o.Id, _ => new List<string>());

        foreach (var op in Operators)
            foreach (var dep in op.Dependencies)
                if (graph.ContainsKey(dep.OperatorId))
                {
                    graph[dep.OperatorId].Add(op.Id);
                    inDegree[op.Id]++;
                }

        var queue = new Queue<string>(inDegree.Where(kv => kv.Value == 0).Select(kv => kv.Key));
        int processed = 0;

        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            processed++;
            foreach (var next in graph[id])
                if (--inDegree[next] == 0)
                    queue.Enqueue(next);
        }

        return processed != Operators.Count;
    }
}
