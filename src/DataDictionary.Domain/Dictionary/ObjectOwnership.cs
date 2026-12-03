using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Dictionary;

/// <summary>Header-level ownership (F-04): audited but not versioned.</summary>
public class ObjectOwnership : Entity
{
    public const int PrincipalIdMaxLength = 100;
    public const int DisplayNameMaxLength = 200;
    public const int EmailMaxLength = 256;

    private ObjectOwnership()
    {
    }

    internal ObjectOwnership(OwnerRole role, PrincipalType principalType, string? principalId, string? displayName, string? email)
    {
        if (!Enum.IsDefined(role) || !Enum.IsDefined(principalType))
        {
            throw new RuleViolationException("R-OWN-02", "Role or principal type is not one of the allowed values.");
        }

        Role = role;
        PrincipalType = principalType;
        DisplayName = Text.Optional(displayName, DisplayNameMaxLength, "R-OWN-02", "Display name");
        Email = Text.Optional(email, EmailMaxLength, "R-OWN-02", "Email");

        if (principalType == PrincipalType.External)
        {
            if (DisplayName is null || Email is null)
            {
                throw new RuleViolationException("R-OWN-02", "An external owner needs both a name and an email address.");
            }

            if (!Email.Contains('@', StringComparison.Ordinal) || Email.StartsWith('@') || Email.EndsWith('@'))
            {
                throw new RuleViolationException("R-OWN-02", "The email address is not valid.");
            }
        }
        else
        {
            PrincipalId = Text.Required(principalId, PrincipalIdMaxLength, "R-OWN-02", "Entra object id");
        }
    }

    public Guid ObjectId { get; private set; }

    public OwnerRole Role { get; private set; }

    public PrincipalType PrincipalType { get; private set; }

    /// <summary>Entra object id for users and groups; null for external people.</summary>
    public string? PrincipalId { get; private set; }

    public string? DisplayName { get; private set; }

    public string? Email { get; private set; }

    /// <summary>The identity used to spot duplicates within a role: the Entra id, or the email for external people.</summary>
    internal string IdentityKey => PrincipalType == PrincipalType.External ? $"E:{Email}" : $"{PrincipalType}:{PrincipalId}";
}
