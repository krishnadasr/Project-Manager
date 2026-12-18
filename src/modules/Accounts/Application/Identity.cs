using System.Security.Claims;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orgs.Application;
using Platform;

namespace Accounts.Application;

/// <summary>Adds the display name and the org claim (last-used org if still a member, else the first).</summary>
internal sealed class OrgClaimsFactory(
    UserManager<AppUser> users, IOptions<IdentityOptions> options, IOrgsApi orgs)
    : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    /// <summary>Builds the cookie claims: Identity's own plus display name and org.</summary>
    /// <param name="user">The user signing in.</param>
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim("name", user.DisplayName));
        if (await orgs.GetDefaultOrgIdAsync(user.Id, user.LastOrgId) is { } orgId)
        {
            identity.AddClaim(new Claim(TenantContext.OrgClaim, orgId.ToString()));
        }

        return identity;
    }
}

/// <summary>Password-reset tokens live 30 minutes (canvas copy); other tokens keep the 24 h default.</summary>
internal sealed class ResetTokenProvider(
    IDataProtectionProvider protection, IOptions<ResetTokenOptions> options, ILogger<DataProtectorTokenProvider<AppUser>> log)
    : DataProtectorTokenProvider<AppUser>(protection, options, log)
{
    /// <summary>Name of the 30-minute password-reset token provider.</summary>
    public const string ProviderName = "Reset";
}

internal sealed class ResetTokenOptions : DataProtectionTokenProviderOptions
{
    /// <summary>Sets the provider name and the 30-minute lifespan.</summary>
    public ResetTokenOptions()
    {
        Name = ResetTokenProvider.ProviderName;
        TokenLifespan = TimeSpan.FromMinutes(30);
    }
}
