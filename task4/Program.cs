using System.Text.Json;

var files = args.Length > 0
    ? args
    : new[] { "exam_session_broken.json", "exam_session_fixed.json" };

foreach (var file in files)
{
    var modelPath = Path.IsPathRooted(file)
        ? file
        : Path.Combine(AppContext.BaseDirectory, file);

    Console.WriteLine($"Model: {Path.GetFileName(modelPath)}");
    var model = FsmModel.Load(modelPath);
    var errors = new List<string>();

    errors.AddRange(CheckReferenceValidity(model));
    errors.AddRange(CheckDeterminism(model));
    errors.AddRange(CheckReachability(model));

    if (errors.Count == 0)
    {
        Console.WriteLine("Validation OK: model passed semantic checks.");
    }
    else
    {
        Console.WriteLine("Validation FAILED:");
        foreach (var error in errors)
            Console.WriteLine($" - {error}");
    }

    Console.WriteLine();
}

static IEnumerable<string> CheckReferenceValidity(FsmModel model)
{
    var states = model.States.ToHashSet(StringComparer.Ordinal);
    var events = model.Events.ToHashSet(StringComparer.Ordinal);

    for (var i = 0; i < model.Transitions.Length; i++)
    {
        var t = model.Transitions[i];
        if (!states.Contains(t.From))
            yield return $"[ref] transition #{i + 1}: unknown from-state '{t.From}'";
        if (!states.Contains(t.To))
            yield return $"[ref] transition #{i + 1}: unknown to-state '{t.To}'";
        if (!events.Contains(t.Event))
            yield return $"[ref] transition #{i + 1}: unknown event '{t.Event}'";
    }
}

static IEnumerable<string> CheckDeterminism(FsmModel model)
{
    var seen = new Dictionary<(string State, string Event), string>();

    for (var i = 0; i < model.Transitions.Length; i++)
    {
        var t = model.Transitions[i];
        var key = (t.From, t.Event);

        if (seen.TryGetValue(key, out var target) && target != t.To)
            yield return $"[det] transition #{i + 1}: conflict for ({t.From},{t.Event}), targets '{target}' and '{t.To}'";
        else
            seen[key] = t.To;
    }
}

static IEnumerable<string> CheckReachability(FsmModel model)
{
    var states = model.States.ToHashSet(StringComparer.Ordinal);
    if (!states.Contains(model.Initial))
    {
        yield return $"[reach] initial state '{model.Initial}' not found in states";
        yield break;
    }

    var adjacency = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    foreach (var state in model.States)
        adjacency[state] = new List<string>();
    foreach (var t in model.Transitions)
    {
        if (adjacency.ContainsKey(t.From))
            adjacency[t.From].Add(t.To);
    }

    var visited = new HashSet<string>(StringComparer.Ordinal);
    var queue = new Queue<string>();
    queue.Enqueue(model.Initial);

    while (queue.Count > 0)
    {
        var current = queue.Dequeue();
        if (!visited.Add(current))
            continue;

        foreach (var next in adjacency[current])
        {
            if (states.Contains(next) && !visited.Contains(next))
                queue.Enqueue(next);
        }
    }

    foreach (var state in model.States.OrderBy(s => s, StringComparer.Ordinal))
    {
        if (!visited.Contains(state))
            yield return $"[reach] unreachable state: {state}";
    }
}

sealed class FsmModel
{
    public required string MachineId { get; init; }
    public required string Version { get; init; }
    public required string[] States { get; init; }
    public required string[] Events { get; init; }
    public required string Initial { get; init; }
    public required string UnknownPolicy { get; init; }
    public required Transition[] Transitions { get; init; }

    public static FsmModel Load(string path)
    {
        var json = File.ReadAllText(path);
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
        return JsonSerializer.Deserialize<FsmModel>(json, options)
               ?? throw new InvalidOperationException("FSM model cannot be parsed.");
    }
}

sealed class Transition
{
    public required string From { get; init; }
    public required string Event { get; init; }
    public required string To { get; init; }
}
