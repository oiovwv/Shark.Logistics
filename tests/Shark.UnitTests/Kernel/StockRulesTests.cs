using Shark.SharedKernel.Errors;
using Shark.Wms.Domain.Stock;
using Xunit;

namespace Shark.UnitTests.Kernel;

public class StockRulesTests
{
    private static StockSnapshot Snapshot(decimal onHand, decimal allocated = 0, decimal locked = 0) => new()
    {
        OnHand = onHand,
        Allocated = allocated,
        Locked = locked,
        InTransit = 0
    };

    [Fact]
    public void Available_IsDerivedAndNeverPersisted()
    {
        Assert.Equal(70m, StockRules.Available(Snapshot(100m, 20m, 10m)));
        Assert.Equal(0m, StockRules.Available(Snapshot(30m, 20m, 10m)));
        Assert.Equal(-15m, StockRules.Available(Snapshot(10m, 20m, 5m)));

        // The projection has no Available property by design.
        Assert.Null(typeof(StockSnapshot).GetProperty("Available"));
    }

    [Fact]
    public void EnsureAvailable_RejectsShortagesWithStableCode()
    {
        var snapshot = Snapshot(100m, 20m, 10m);
        StockRules.EnsureAvailable(snapshot, 70m);

        var ex = Assert.Throws<AppException>(() => StockRules.EnsureAvailable(snapshot, 71m));
        Assert.Equal(ErrorCodes.InsufficientStock, ex.Code);
        Assert.Equal(422, ex.HttpStatus);
    }

    [Fact]
    public void EnsureAvailable_RejectsNonPositiveRequests()
    {
        var ex = Assert.Throws<AppException>(() => StockRules.EnsureAvailable(Snapshot(10m), 0m));
        Assert.Equal(ErrorCodes.InvalidRequest, ex.Code);
    }

    [Fact]
    public void EnsureNoNegativeOnHand_BlocksOversell()
    {
        StockRules.EnsureNoNegativeOnHand(0m);
        var ex = Assert.Throws<AppException>(() => StockRules.EnsureNoNegativeOnHand(-0.0001m));
        Assert.Equal(ErrorCodes.InsufficientStock, ex.Code);
    }

    [Fact]
    public void StockDimension_NullBatchBecomesEmptyStringForUniqueIndex()
    {
        var dimension = StockDimension.Of(1, 2, 3, null, 4);

        Assert.Equal(string.Empty, dimension.BatchNo);
        Assert.Equal("1:2:3::4", dimension.Key);
        Assert.Equal(dimension, new StockDimension(1, 2, 3, string.Empty, 4));
    }

    [Fact]
    public void BuildIdempotencyKey_IncludesDocumentVersion()
    {
        var key1 = StockRules.BuildIdempotencyKey("RECEIPT", "RCV001", 2, "Putaway", 1);
        var key2 = StockRules.BuildIdempotencyKey("RECEIPT", "RCV001", 2, "Putaway", 2);

        Assert.Equal("RECEIPT:RCV001:2:Putaway:1", key1);
        Assert.NotEqual(key1, key2);
    }
}
