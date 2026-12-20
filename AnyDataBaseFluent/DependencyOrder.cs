namespace AnyDataBaseFluent;

internal static class DependencyOrder
{
    // Kahn's algorithm with declaration order as the tie breaker. Self references
    // need no ordering. References outside this script remain external dependencies.
    internal static IReadOnlyList<TableBase> Sort(List<TableBase> tables, Dictionary<string, int> names,
        string? schema, CancellationToken token)
    {
        List<int>?[]? dependents = null;
        int[]? degree = null;
        for (int i = 0; i < tables.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var table = tables[i];
            if (!table.HasReferences)
                continue;
            foreach (var reference in table.References(schema))
            {
                string target = reference.Target(table.EffectiveSchema(schema));
                if (!names.TryGetValue(target, out int parent))
                    continue;
                if (tables[parent].QualifiedName(schema) != target || !tables[parent].HasCandidateKey(reference.Columns))
                    throw new InvalidOperationException("A foreign key must reference a matching primary or unique key.");
                if (parent == i)
                    continue;
                dependents ??= new List<int>?[tables.Count];
                degree ??= new int[tables.Count];
                (dependents[parent] ??= []).Add(i);
                degree[i]++;
            }
        }

        if (degree is null)
            return tables;

        var ready = new PriorityQueue<int, int>();
        for (int i = 0; i < degree.Length; i++)
            if (degree[i] == 0)
                ready.Enqueue(i, i);

        var result = new List<TableBase>(tables.Count);
        while (ready.TryDequeue(out int i, out _))
        {
            token.ThrowIfCancellationRequested();
            result.Add(tables[i]);
            if (dependents![i] is not { } children)
                continue;
            foreach (int child in children)
                if (--degree[child] == 0)
                    ready.Enqueue(child, child);
        }
        if (result.Count != tables.Count)
            throw new InvalidOperationException("Circular foreign key dependencies require a separate migration.");
        return result;
    }
}
