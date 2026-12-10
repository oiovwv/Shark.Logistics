using Shark.SharedKernel.Errors;

namespace Shark.SharedKernel.StateMachine;

/// <summary>
/// Explicit state machine (docs 3.1 rule 5 / 3.8). Status fields must never be assigned directly;
/// every transition goes through Ensure and is logged to wms_document_status_log.
/// Enum member names are the public string codes (docs 2.4); APIs never return numeric states.
/// </summary>
public sealed class StateMachine<TState> where TState : struct, Enum
{
    private readonly Dictionary<TState, HashSet<TState>> _transitions = new();

    public StateMachine<TState> Allow(TState from, params TState[] to)
    {
        if (!_transitions.TryGetValue(from, out var set))
        {
            set = new HashSet<TState>();
            _transitions[from] = set;
        }

        foreach (var target in to)
        {
            set.Add(target);
        }

        return this;
    }

    public bool CanTransition(TState from, TState to) =>
        _transitions.TryGetValue(from, out var set) && set.Contains(to);

    public IReadOnlyCollection<TState> NextStates(TState from) =>
        _transitions.TryGetValue(from, out var set) ? set.ToArray() : Array.Empty<TState>();

    public void Ensure(TState from, TState to, string documentNo)
    {
        if (!CanTransition(from, to))
        {
            throw AppException.InvalidState(
                $"Document {documentNo} cannot move from {from} to {to}. Allowed: [{string.Join(", ", NextStates(from))}].");
        }
    }
}

public static class StatusNames
{
    public static string ToCode<TState>(TState state) where TState : struct, Enum =>
        Enum.GetName(state) ?? throw new ArgumentOutOfRangeException(nameof(state));

    public static TState FromCode<TState>(string code) where TState : struct, Enum
    {
        // Enum.TryParse accepts numeric strings ("3") and flags combinations, which would leak
        // numeric states through the API. Only exact, case-sensitive member names are valid.
        if (string.IsNullOrWhiteSpace(code) ||
            !Enum.GetNames<TState>().Contains(code, StringComparer.Ordinal))
        {
            throw AppException.BadRequest($"Unknown status code '{code}' for {typeof(TState).Name}.");
        }

        return Enum.Parse<TState>(code);
    }
}
