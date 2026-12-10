using Microsoft.AspNetCore.DataProtection;
using Shark.Platform.Application.Abstractions;

namespace Shark.Platform.Infrastructure.Security;

/// <summary>
/// ASP.NET Data Protection based encryption for tenant connection strings (docs 1.3.2 hard rule 3).
/// Swap this implementation for KMS in production; keys are rotated by the platform operator.
/// </summary>
public sealed class ConnectionStringProtector : IConnectionStringProtector
{
    private readonly IDataProtector _protector;

    public ConnectionStringProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("Shark.TenantDb.ConnectionString.v1");
    }

    public string Protect(string plain) => _protector.Protect(plain);

    public string Unprotect(string cipher) => _protector.Unprotect(cipher);
}
