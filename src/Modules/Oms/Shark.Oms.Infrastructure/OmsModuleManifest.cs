namespace Shark.Oms.Infrastructure;

/// <summary>
/// Oms module marker. Contract source: docs/3pl-wms-landing-design-v1.md section 4.
/// Phase 1 deliberately ships no Oms implementation (docs 5.6); this project exists so the
/// module boundary and dependency direction are enforced from day one.
/// </summary>
public static class OmsModuleManifest
{
    public const string ModuleCode = "OMS";
    public const string ContractVersion = "1.0";
    public const string Responsibility = "Order intake, validation, routing, fulfilment tracking, cancellation/after-sales";
    public const string OutOfScope = "Inventory posting, transport execution";
}
