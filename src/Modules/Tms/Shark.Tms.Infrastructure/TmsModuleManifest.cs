namespace Shark.Tms.Infrastructure;

/// <summary>
/// Tms module marker. Contract source: docs/3pl-wms-landing-design-v1.md section 4.
/// Phase 1 deliberately ships no Tms implementation (docs 5.6); this project exists so the
/// module boundary and dependency direction are enforced from day one.
/// </summary>
public static class TmsModuleManifest
{
    public const string ModuleCode = "TMS";
    public const string ContractVersion = "1.0";
    public const string Responsibility = "Transport orders, dispatch, carriers, tracking, POD, freight";
    public const string OutOfScope = "Warehouse operations";
}
