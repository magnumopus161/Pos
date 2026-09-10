using Pos.Commercial.Contracts;

namespace Pos.Commercial.Modules.IdentityAccess;

public sealed record RegisterVerifiedIdentityCommand(
    string Issuer,
    string Subject,
    string Email,
    bool EmailVerified,
    CorrelationId CorrelationId);

public sealed record RegisterVerifiedIdentityResult(AccountId AccountId, bool Created);

public interface IIdentityAccessStore
{
    Task<RegisterVerifiedIdentityResult> LinkVerifiedIdentityAsync(
        string issuer,
        string subject,
        string normalizedEmail,
        string displayEmail,
        CorrelationId correlationId,
        CancellationToken cancellationToken = default);
}

public sealed class RegisterVerifiedIdentityHandler(IIdentityAccessStore store)
{
    public async Task<RegisterVerifiedIdentityResult> HandleAsync(
        RegisterVerifiedIdentityCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!command.EmailVerified)
            throw new EmailVerificationRequiredException();

        var issuer = NormalizeRequired(command.Issuer, 512, "issuer");
        var subject = NormalizeRequired(command.Subject, 512, "subject");
        var email = NormalizeEmail(command.Email);

        return await store.LinkVerifiedIdentityAsync(
            issuer,
            subject,
            email,
            command.Email.Trim(),
            command.CorrelationId,
            cancellationToken);
    }

    private static string NormalizeRequired(string value, int maxLength, string name)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (normalized.Length is 0 || normalized.Length > maxLength)
            throw new InvalidExternalIdentityException(name);
        return normalized;
    }

    private static string NormalizeEmail(string value)
    {
        var normalized = value?.Trim().ToUpperInvariant() ?? string.Empty;
        if (normalized.Length is < 3 or > 320 || !normalized.Contains('@'))
            throw new InvalidExternalIdentityException("email");
        return normalized;
    }
}

public sealed class EmailVerificationRequiredException : Exception;

public sealed class InvalidExternalIdentityException(string field)
    : Exception($"Invalid external identity field: {field}.");

public enum IdentityFailureCategory { VerificationRequired, InvalidResponse, ProviderUnavailable }

public static class IdentityFailureClassifier
{
    public static IdentityFailureCategory Classify(Exception? failure) => failure switch
    {
        EmailVerificationRequiredException => IdentityFailureCategory.VerificationRequired,
        InvalidExternalIdentityException => IdentityFailureCategory.InvalidResponse,
        _ => IdentityFailureCategory.ProviderUnavailable
    };
}
