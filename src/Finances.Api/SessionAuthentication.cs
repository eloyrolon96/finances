using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Finances.Api;

/// <summary>The token of a session: 32 random bytes. The database only stores its hash.</summary>
internal static class SessionToken
{
    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    // A plain hash is enough: unlike a password, the token cannot be guessed.
    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}

/// <summary>Recognizes the session from <c>Authorization: Bearer</c>.</summary>
internal sealed class SessionAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logs,
    UrlEncoder encoder,
    FinancesDbContext db,
    TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logs, encoder)
{
    public const string SchemeName = "Bearer";

    private const string Prefix = SchemeName + " ";
    private const string SessionClaim = "session";

    public static Guid UserId(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public static Guid SessionId(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue(SessionClaim)!);

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var hash = SessionToken.Hash(header[Prefix.Length..].Trim());
        var session = await db.Sessions.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.TokenHash == hash, Context.RequestAborted);

        var now = clock.GetUtcNow();
        if (session is null || !session.IsActive(now))
        {
            return AuthenticateResult.Fail("The session does not exist or has expired.");
        }

        if (session.ShouldRecordUse(now))
        {
            await db.Sessions.Where(used => used.Id == session.Id)
                .ExecuteUpdateAsync(changes => changes.SetProperty(used => used.LastUsedAt, now), Context.RequestAborted);
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, session.UserId.ToString()), new Claim(SessionClaim, session.Id.ToString())],
            Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = SchemeName;
        return base.HandleChallengeAsync(properties);
    }
}
