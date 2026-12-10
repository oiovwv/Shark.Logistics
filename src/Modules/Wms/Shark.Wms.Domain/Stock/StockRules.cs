using Shark.SharedKernel.Errors;
using Shark.SharedKernel.Guards;

namespace Shark.Wms.Domain.Stock;

/// <summary>Docs 3.7 available = on_hand - allocated - locked; it is never persisted.</summary>
public static class StockRules
{
    public static decimal Available(StockSnapshot snapshot) =>
        snapshot.OnHand - snapshot.Allocated - snapshot.Locked;

    public static void EnsureAvailable(StockSnapshot snapshot, decimal requested)
    {
        Guard.Positive(requested, "qty");
        if (Available(snapshot) < requested)
        {
            throw AppException.InsufficientStock(
                $"Available {Available(snapshot)} is less than requested {requested} for stock {snapshot.Id}.");
        }
    }

    public static void EnsureNoNegativeOnHand(decimal onHandAfter)
    {
        if (onHandAfter < 0)
        {
            throw AppException.InsufficientStock($"Stock would become negative ({onHandAfter}).");
        }
    }

    /// <summary>Docs 3.1 rule 4: external document no + version + action, unique per write.</summary>
    public static string BuildIdempotencyKey(string docType, string docNo, int lineNo, string action, long version) =>
        $"{docType}:{docNo}:{lineNo}:{action}:{version}";
}
