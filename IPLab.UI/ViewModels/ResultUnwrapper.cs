namespace IPLab.UI.ViewModels;

internal static class ResultUnwrapper
{
    /// <summary>Finds the value of type T in a raw executor result blob (direct value, port dictionary, or LoopEnd accumulator).</summary>
    internal static T? Unwrap<T>(object? result) where T : class
    {
        if (result is T direct)
            return direct;

        if (result is IReadOnlyDictionary<string, object?> dict)
        {
            // LoopEnd: every port (Out1–Out4) is an accumulator, and the matches from all of them are
            // drawn together. Any other operator: the first port holding a T is used.
            if (typeof(T).IsArray && dict.Values.Any(IsAccumulator))
                return Concat<T>(dict.Values.Where(IsAccumulator).Select(Unwrap<T>));

            foreach (var val in dict.Values)
            {
                var found = Unwrap<T>(val);
                if (found is not null) return found;
            }
            return null;
        }

        // LoopEnd accumulator: object?[] where each slot holds one iteration's value. Each slot is read as
        // that value would be read on its own, and the results are concatenated: a slot that is an array of
        // T's element type is flattened, and a slot that is a single non-array element is collected. An array
        // slot is never taken as one element: a Point2f[] iteration value gives crosses, as it does on the
        // operator that produced it, not a Point2f[][] contour. Contours come only from Point2f[][] or
        // Point[][] values.
        if (IsAccumulator(result) && typeof(T).IsArray)
        {
            var elementType = typeof(T).GetElementType()!;
            var items = new List<object?>();
            foreach (var slot in (object?[])result!)
            {
                if (slot is null) continue;
                if (slot is Array arr)
                {
                    if (elementType.IsAssignableFrom(arr.GetType().GetElementType()))
                        items.AddRange(arr.Cast<object?>().Where(v => v is not null));
                }
                else if (elementType.IsInstanceOfType(slot))
                    items.Add(slot);
            }
            return ToArray<T>(elementType, items);
        }

        return null;
    }

    /// <summary>Finds the first value of struct type T in a raw executor result blob.</summary>
    internal static T? UnwrapStruct<T>(object? result) where T : struct
    {
        if (result is T direct) return direct;
        if (result is IReadOnlyDictionary<string, object?> dict)
            return dict.Values.OfType<T>().Cast<T?>().FirstOrDefault();
        if (result is object?[] acc)
            return acc.OfType<T>().Cast<T?>().FirstOrDefault();
        return null;
    }

    /// <summary>Returns the raw value for a named output port from a result port dictionary.</summary>
    internal static object? GetPortValue(IReadOnlyDictionary<string, object?>? result, string portName)
        => result?.GetValueOrDefault(portName);

    // A LoopEnd port holds exactly object?[] (FlowEx creates it so). Checked by exact type: through array
    // covariance `is object?[]` also matches string[] or Point2f[][], which are ordinary operator outputs.
    private static bool IsAccumulator(object? value) => value?.GetType() == typeof(object[]);

    private static T? Concat<T>(IEnumerable<T?> parts) where T : class
    {
        var elementType = typeof(T).GetElementType()!;
        var items = parts.OfType<Array>().SelectMany(a => a.Cast<object?>()).ToList();
        return ToArray<T>(elementType, items);
    }

    private static T? ToArray<T>(Type elementType, List<object?> items) where T : class
    {
        if (items.Count == 0) return null;
        var merged = Array.CreateInstance(elementType, items.Count);
        for (int i = 0; i < items.Count; i++)
            merged.SetValue(items[i], i);
        return (T)(object)merged;
    }
}
