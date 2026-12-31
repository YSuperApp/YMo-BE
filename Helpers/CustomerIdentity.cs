using System.Security.Claims;

namespace YMo_BE.Helpers;

/// <summary>Opaque, case-sensitive owner key from a validated Customer principal. Never a phone/email or client-supplied ID.</summary>
public sealed record CustomerIdentity(string Issuer, string Subject)
{
    public static bool TryRead(ClaimsPrincipal principal, out CustomerIdentity? customer)
    {
        customer = null;
        var identities = principal.Identities.Where(i => i.IsAuthenticated && (i.AuthenticationType == CustomerAuthentication.Scheme || i.AuthenticationType == CustomerHostSettings.Scheme)).ToArray();
        if (identities.Length != 1) return false;
        var identity = identities[0];
        var roles = identity.FindAll("role").Select(c => c.Value).ToArray();
        var issuers = identity.FindAll("iss").Select(c => c.Value).ToArray();
        var subjects = identity.FindAll("sub").Select(c => c.Value).ToArray();
        if (roles.Length != 1 || roles[0] != "Customer" || issuers.Length != 1 || subjects.Length != 1 ||
            !Valid(issuers[0]) || !Valid(subjects[0])) return false;
        if (identity.AuthenticationType == CustomerHostSettings.Scheme &&
            (issuers[0] != CustomerHostSettings.Issuer || !CustomerHostSettings.Subject(subjects[0]))) return false;
        customer = new(issuers[0], subjects[0]);
        return true;
    }
    public static bool Owns(ClaimsPrincipal principal, CustomerIdentity owner) => TryRead(principal, out var customer) && customer == owner;
    private static bool Valid(string value) => value.Length is > 0 and <= 256 && !string.IsNullOrWhiteSpace(value) && value == value.Trim() && !value.Any(char.IsControl);
}
