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
    public const string ProviderName = "Reset";
}

internal sealed class ResetTokenOptions : DataProtectionTokenProviderOptions
{
    public ResetTokenOptions()
    {
        Name = ResetTokenProvider.ProviderName;
        TokenLifespan = TimeSpan.FromMinutes(30);
    }
}
