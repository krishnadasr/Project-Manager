using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Accounts.Infrastructure;

/// <summary>A data-protection key ring entry (signs auth cookies, email-verify and reset tokens).</summary>
public sealed class DataProtectionKey
{
    /// <summary>Row id.</summary>
    public int Id { get; init; }
    /// <summary>Key name chosen by the framework.</summary>
    public string? FriendlyName { get; init; }
    /// <summary>The key as XML.</summary>
    public required string Xml { get; init; }
}

/// <summary>
/// Keeps the key ring in PostgreSQL so cookies and emailed links survive restarts and work on every replica.
/// shortcut: keys are stored unencrypted (DB access = key access); wrap with a Key Vault key once the owner OKs
/// Azure.Extensions.AspNetCore.DataProtection.Keys.
/// </summary>
internal sealed class DbKeyRepository(IServiceScopeFactory scopes) : IXmlRepository
{
    /// <summary>Loads every stored key.</summary>
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        return [.. db.DataProtectionKeys.AsNoTracking().Select(k => k.Xml).ToList().Select(XElement.Parse)];
    }

    /// <summary>Saves a newly created key.</summary>
    /// <param name="element">The key as XML.</param>
    /// <param name="friendlyName">Key name chosen by the framework.</param>
    public void StoreElement(XElement element, string friendlyName)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        db.DataProtectionKeys.Add(new DataProtectionKey { FriendlyName = friendlyName, Xml = element.ToString(SaveOptions.DisableFormatting) });
        db.SaveChanges();
    }
}
