using System.Text.Json;

if (args.Length == 0)
{
    PrintUsage();
    return;
}

var modelPath = ResolvePath(args[0]);
if (!File.Exists(modelPath))
{
    Console.WriteLine($"Model file not found: {args[0]}");
    PrintUsage();
    return;
}

if (!modelPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
{
    Console.WriteLine($"Expected FSM model JSON file, but got: {Path.GetFileName(modelPath)}");
    PrintUsage();
    return;
}

var eventsPath = args.Length > 1 ? ResolvePath(args[1]) : TryFindScenarioPath(modelPath);
if (args.Length > 1 && !File.Exists(eventsPath!))
{
    Console.WriteLine($"Events file not found: {args[1]}");
    PrintUsage();
    return;
}

Console.WriteLine($"Model: {Path.GetFileName(modelPath)}");
var model = FsmModel.Load(modelPath);
var errors = new List<string>();
errors.AddRange(CheckReferenceValidity(model));
errors.AddRange(CheckDeterminism(model));
errors.AddRange(CheckReachability(model));

if (errors.Count > 0)
{
    Console.WriteLine("Validation FAILED:");
    foreach (var error in errors)
        Console.WriteLine($" - {error}");
    return;
}

Console.WriteLine("Validation OK: model passed semantic checks.");

if (eventsPath is null)
{
    Console.WriteLine("No events_*.json scenario found.");
    return;
}

var scenario = EventScenario.Load(eventsPath);
var runtime = new FsmRuntime(model);

Console.WriteLine($"Scenario: {scenario.ScenarioId}");
Console.WriteLine($"Start state: {runtime.CurrentState}");

try
{
    foreach (var @event in scenario.Events)
        runtime.Apply(@event);

    Console.WriteLine($"Final state: {runtime.CurrentState}");
}
catch (Exception ex)
{
    Console.WriteLine($"Fail-fast error: {ex.Message}");
}

static string ResolvePath(string path)
{
    if (Path.IsPathRooted(path))
        return path;

    var currentDirectoryPath = Path.GetFullPath(path);
    if (File.Exists(currentDirectoryPath))
        return currentDirectoryPath;

    return Path.Combine(AppContext.BaseDirectory, path);
}

static void PrintUsage()
{
    Console.WriteLine("Usage:");
    Console.WriteLine("  dotnet run -- <fsm-model.json> [events-file.json]");
    Console.WriteLine();
    Console.WriteLine("Examples from task5 directory:");
    Console.WriteLine("  dotnet run -- warehouse_robot_fsm.json events_warehouse_robot.json");
    Console.WriteLine("  dotnet run -- support_ticket_fsm.json events_support_ticket.json");
    Console.WriteLine("  dotnet run -- payment_retry_fsm.json events_payment_retry.json");
}

static string? TryFindScenarioPath(string modelPath)
{
    var directory = Path.GetDirectoryName(modelPath) ?? AppContext.BaseDirectory;
    var modelName = Path.GetFileNameWithoutExtension(modelPath);
    var suffix = modelName.EndsWith("_fsm", StringComparison.Ordinal)
        ? modelName[..^4]
        : modelName;
    var candidate = Path.Combine(directory, $"events_{suffix}.json");

    return File.Exists(candidate) ? candidate : null;
}

static IEnumerable<string> CheckReferenceValidity(FsmModel model)
{
    var states = model.States.ToHashSet(StringComparer.Ordinal);
    var events = model.Events.ToHashSet(StringComparer.Ordinal);

    if (!states.Contains(model.Initial))
        yield return $"[ref] initial state '{model.Initial}' not found in states";

    if (model.UnknownPolicy == "error-state")
    {
        if (string.IsNullOrWhiteSpace(model.ErrorState))
            yield return "[ref] unknownPolicy 'error-state' requires errorState";
        else if (!states.Contains(model.ErrorState))
            yield return $"[ref] errorState '{model.ErrorState}' not found in states";
    }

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
        yield break;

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

sealed class FsmRuntime
{
    private readonly FsmModel _model;
    private readonly Dictionary<(string From, string Event), string> _table;

    public string CurrentState { get; private set; }

    public FsmRuntime(FsmModel model)
    {
        _model = model;
        _table = model.Transitions.ToDictionary(t => (t.From, t.Event), t => t.To);
        CurrentState = model.Initial;
    }

    public void Apply(string @event)
    {
        if (_table.TryGetValue((CurrentState, @event), out var next))
        {
            Console.WriteLine($"Event '{@event}': {CurrentState} -> {next}");
            CurrentState = next;
            return;
        }

        switch (_model.UnknownPolicy)
        {
            case "fail-fast":
                throw new InvalidOperationException(
                    $"Unknown transition for state='{CurrentState}', event='{@event}'."
                );
            case "self-loop":
                Console.WriteLine($"Event '{@event}': self-loop at {CurrentState}");
                return;
            case "error-state":
                CurrentState = _model.ErrorState
                    ?? throw new InvalidOperationException("error-state policy requires errorState.");
                Console.WriteLine($"Event '{@event}': forced transition to {CurrentState}");
                return;
            default:
                throw new InvalidOperationException($"Unsupported policy '{_model.UnknownPolicy}'.");
        }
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
    public string? ErrorState { get; init; }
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

sealed class EventScenario
{
    public required string ScenarioId { get; init; }
    public required string[] Events { get; init; }

    public static EventScenario Load(string path)
    {
        var json = File.ReadAllText(path);
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
        return JsonSerializer.Deserialize<EventScenario>(json, options)
               ?? throw new InvalidOperationException("Event scenario cannot be parsed.");
    }
}
