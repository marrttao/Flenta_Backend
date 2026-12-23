using System.Text.RegularExpressions;
using Flenta.Domain.Exceptions;

namespace Flenta.Domain.Entities;

public sealed class KycPersonalDetails : Entity
{
    private KycPersonalDetails() : base(Guid.NewGuid()) { }

    public KycPersonalDetails(Guid ownerId, string fullName, string taxNumber,
        string documentType, string documentNumber, DateOnly dateOfIssue,
        string issuingAuthority, DateTimeOffset now) : base(Guid.NewGuid())
    {
        if (ownerId == Guid.Empty) throw new DomainValidationException("kyc.personal_details.invalid_owner", "Owner is required.");
        OwnerId = ownerId;
        CreatedAt = now;
        Apply(fullName, taxNumber, documentType, documentNumber, dateOfIssue, issuingAuthority, now);
    }

    public Guid OwnerId { get; private set; }
    public string FullName { get; private set; } = "";
    public string TaxNumber { get; private set; } = "";
    public string DocumentType { get; private set; } = "";
    public string DocumentNumber { get; private set; } = "";
    public DateOnly DateOfIssue { get; private set; }
    public string IssuingAuthority { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void Update(string fullName, string taxNumber, string documentType,
        string documentNumber, DateOnly dateOfIssue, string issuingAuthority, DateTimeOffset now)
        => Apply(fullName, taxNumber, documentType, documentNumber, dateOfIssue, issuingAuthority, now);

    private void Apply(string fullName, string taxNumber, string documentType,
        string documentNumber, DateOnly dateOfIssue, string issuingAuthority, DateTimeOffset now)
    {
        var name = fullName?.Trim() ?? "";
        if (name.Length is < 2 or > 100 || name.Any(char.IsControl)
            || !Regex.IsMatch(name, @"\A\p{L}+(?:[ '-]\p{L}+)*\z", RegexOptions.CultureInvariant))
            throw new DomainValidationException("kyc.personal_details.invalid_full_name", "Full name is invalid.");

        var tax = taxNumber?.Trim() ?? "";
        if (tax.Length != 10 || !tax.All(char.IsAsciiDigit))
            throw new DomainValidationException("kyc.personal_details.invalid_tax_number", "Tax number must be 10 digits.");

        var type = documentType?.Trim() ?? "";
        if (type is not ("id_card" or "passport"))
            throw new DomainValidationException("kyc.personal_details.invalid_document_type", "Document type is invalid.");

        var number = documentNumber?.Trim() ?? "";
        if (type == "id_card" && !Regex.IsMatch(number, @"\A\d{9}\z"))
            throw new DomainValidationException("kyc.personal_details.invalid_document_number", "ID card number must be 9 digits.");
        if (type == "passport" && !Regex.IsMatch(number.ToUpperInvariant(), @"\A[АБВГҐДЕЄЖЗИІЇЙКЛМНОПРСТУФХЦЧШЩЬЮЯ]{2}\s?\d{6}\z"))
            throw new DomainValidationException("kyc.personal_details.invalid_document_number", "Passport number is invalid.");

        if (dateOfIssue < new DateOnly(1950, 1, 1) || dateOfIssue > DateOnly.FromDateTime(now.UtcDateTime))
            throw new DomainValidationException("kyc.personal_details.invalid_date_of_issue", "Date of issue is out of range.");

        var authority = issuingAuthority?.Trim() ?? "";
        if (type == "id_card")
        {
            if (!Regex.IsMatch(authority, @"\A\d{4}\z"))
                throw new DomainValidationException("kyc.personal_details.invalid_issuing_authority", "Issuing authority must be 4 digits.");
        }
        else
        {
            if (authority.Length is < 2 or > 200
                || !Regex.IsMatch(authority, @"\A[\p{L}\d\s'\-\.№(),/]+\z")
                || !Regex.IsMatch(authority, @"\p{L}"))
                throw new DomainValidationException("kyc.personal_details.invalid_issuing_authority", "Issuing authority is invalid.");
        }

        FullName = name; TaxNumber = tax; DocumentType = type; DocumentNumber = number;
        DateOfIssue = dateOfIssue; IssuingAuthority = authority; UpdatedAt = now;
    }
}