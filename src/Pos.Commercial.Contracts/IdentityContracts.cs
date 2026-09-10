namespace Pos.Commercial.Contracts;

public readonly record struct AccountId(Guid Value)
{
    public static AccountId New() => new(Guid.CreateVersion7());
    public override string ToString() => Value.ToString("D");
}

public readonly record struct CorrelationId(string Value)
{
    public static CorrelationId New() => new(Guid.CreateVersion7().ToString("N"));
    public override string ToString() => Value;
}

public sealed record CommercialProblem(
    string Type,
    string Code,
    string Title,
    string SafeDetail,
    string CorrelationId,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null);

public static class CommercialProblemCodes
{
    public const string RegistrationInvalid = "identity.registration.invalid";
    public const string EmailVerificationRequired = "identity.email.verification_required";
    public const string ProviderUnavailable = "identity.provider.unavailable";
}
