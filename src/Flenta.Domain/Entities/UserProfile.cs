using Flenta.Domain.Exceptions;
using Flenta.Domain.ValueObjects;

namespace Flenta.Domain.Entities;

public sealed class UserProfile : Entity
{
    public UserProfile(Guid id, EmailAddress? email, string displayName, bool emailConfirmed, bool isAdmin = false, bool mfaEnabled = false, bool mfaVerified = false,
        string? phone = null, bool phoneConfirmed = false, string? contactPhone = null, string? fullName = null, DateOnly? dateOfBirth = null, DateTimeOffset? oneTimeCodeAt = null) : base(id)
    {
        Email = email;
        EmailConfirmed = email != null && emailConfirmed;
        Phone = phone;
        PhoneConfirmed = phone != null && phoneConfirmed;
        ContactPhone = contactPhone;
        IsAdmin = isAdmin; MfaEnabled = mfaEnabled; MfaVerified = mfaVerified;
        Rename(displayName);
        FullName = fullName;
        DateOfBirth = dateOfBirth;
        OneTimeCodeAt = oneTimeCodeAt;
    }

    public string? Phone { get; }
    public bool PhoneConfirmed { get; }
    public string? ContactPhone { get; }
    public bool IdentityConfirmed => EmailConfirmed || (Email == null && PhoneConfirmed);
    public EmailAddress? Email { get; }
    public bool EmailConfirmed { get; }
    public bool IsAdmin { get; }
    public bool MfaEnabled { get; }
    public bool MfaVerified { get; }
    public string DisplayName { get; private set; } = string.Empty;

    public string? FullName { get; }
    public DateOnly? DateOfBirth { get; }
    /// <summary>When this session was opened with an emailed, SMS or bot code instead of a password.</summary>
    public DateTimeOffset? OneTimeCodeAt { get; }

    public void Rename(string? displayName)
    {
        DisplayName = NormalizeDisplayName(displayName);
    }

    public static string NormalizeDisplayName(string? displayName)
    {
        var name = displayName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 100 || name.Any(char.IsControl))
        {
            throw new DomainValidationException("profile.invalid_name", "Display name must contain 1–100 characters without control characters.");
        }

        return name;
    }
}
