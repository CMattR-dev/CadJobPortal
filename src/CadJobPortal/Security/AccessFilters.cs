using System.Net;
using System.Security.Cryptography;
using System.Text;
using CadJobPortal.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CadJobPortal.Security;

/// <summary>
/// A random key created each time the app starts and kept only in memory. Admin requests must
/// send it and come from this machine, so admin actions (approving directly, assigning approvers,
/// clearing the queue, downloading files) can't be done from another browser on the network.
/// In the full product the desktop hub sends this key; here it's printed to the console.
/// </summary>
public class DesktopSession
{
    public const string HeaderName = "X-Desktop-Key";
    public string Key { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public bool IsValid(string? candidate) =>
        candidate != null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(candidate), Encoding.UTF8.GetBytes(Key));
}

/// <summary>Allows the request only from this machine, with the admin key.</summary>
public class DesktopOnlyAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var session = http.RequestServices.GetRequiredService<DesktopSession>();
        var remote = http.Connection.RemoteIpAddress;

        bool fromThisPc = remote != null && IPAddress.IsLoopback(remote);
        if (!fromThisPc || !session.IsValid(http.Request.Headers[DesktopSession.HeaderName]))
            context.Result = new ObjectResult(new { error = "This action is only available to the admin on this machine." }) { StatusCode = 403 };
    }
}

/// <summary>Allows the request only with a valid, unrevoked approver link token.</summary>
public class ApproverOnlyAttribute : Attribute, IAuthorizationFilter
{
    public const string HeaderName = "X-Approver-Token";
    public const string ItemKey = "Approver";

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var approver = http.RequestServices.GetRequiredService<ApproverService>()
            .FindByToken(http.Request.Headers[HeaderName]);

        if (approver == null)
        {
            context.Result = new UnauthorizedObjectResult(new { error = "This approval link is invalid or has been replaced. Ask your admin for a new one." });
            return;
        }

        http.Items[ItemKey] = approver;
    }
}
