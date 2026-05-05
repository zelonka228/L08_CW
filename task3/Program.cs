using System.Text.Json;

var modelPath = Path.Combine(AppContext.BaseDirectory, "content_moderation_fsm.json");
var model = FsmModel.Load(modelPath);
var runtime = new FsmRuntime(model);

Console.WriteLine("Scenario 1: Normal flow to Published");
runtime.Reset();
runtime.ApplyMany("Submit", "StartReview", "Approve", "Publish");
Console.WriteLine($"Final state: {runtime.CurrentState}");
Console.WriteLine();

Console.WriteLine("Scenario 2: Reject -> Revise -> back to Review");
runtime.Reset();
runtime.ApplyMany("Submit", "StartReview", "Reject", "Revise", "Approve", "Publish");
Console.WriteLine($"Final state: {runtime.CurrentState}");
Console.WriteLine();

Console.WriteLine("Scenario 3: Unknown event (fail-fast)");
runtime.Reset();
try
{
    runtime.ApplyMany("Submit", "UnknownEvent");
}
catch (Exception ex)
{
    Console.WriteLine($"Caught error: {ex.Message}");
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

    public void Reset() => CurrentState = _model.Initial;

    public void ApplyMany(params string[] events)
    {
        Console.WriteLine($"Start state: {CurrentState}");
        foreach (var @event in events)
            Apply(@event);
    }

    private void Apply(string @event)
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
                CurrentState = "Error";
                Console.WriteLine($"Event '{@event}': forced transition to Error");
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
