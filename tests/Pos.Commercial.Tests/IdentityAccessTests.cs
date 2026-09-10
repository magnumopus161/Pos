using Pos.Commercial.Contracts;
using Pos.Commercial.Modules.IdentityAccess;
using Pos.Commercial.Modules.Platform;

namespace Pos.Commercial.Tests;

public sealed class IdentityAccessTests
{
    [Fact]
    public async Task Verified_identity_links_idempotently()
    {
        var store = new MemoryStore();
        var handler = new RegisterVerifiedIdentityHandler(store);
        var command = new RegisterVerifiedIdentityCommand("https://issuer.example", "subject-1", "Owner@Example.vn", true, CorrelationId.New());

        var first = await handler.HandleAsync(command);
        var retry = await handler.HandleAsync(command);

        Assert.True(first.Created);
        Assert.False(retry.Created);
        Assert.Equal(first.AccountId, retry.AccountId);
        Assert.Single(store.Links);
    }

    [Fact]
    public async Task Unverified_email_has_no_store_effect()
    {
        var store = new MemoryStore();
        var handler = new RegisterVerifiedIdentityHandler(store);
        await Assert.ThrowsAsync<EmailVerificationRequiredException>(() => handler.HandleAsync(
            new("https://issuer.example", "subject", "person@example.vn", false, CorrelationId.New())));
        Assert.Empty(store.Links);
    }

    [Theory]
    [InlineData("/fit/abc?step=2", true, "/fit/abc?step=2")]
    [InlineData("/offers/42", true, "/offers/42")]
    [InlineData("https://evil.example", false, "/portal")]
    [InlineData("//evil.example", false, "/portal")]
    [InlineData("/admin", false, "/portal")]
    public void Return_intents_are_allowlisted(string candidate, bool expected, string destination)
    {
        Assert.Equal(expected, SafeReturnIntent.TryNormalize(candidate, out var actual));
        Assert.Equal(destination, actual);
    }

    [Fact]
    public void Oversized_return_intent_is_rejected()
    {
        Assert.False(SafeReturnIntent.TryNormalize("/fit/" + new string('a', SafeReturnIntent.MaxLength), out var actual));
        Assert.Equal(SafeReturnIntent.DefaultPath, actual);
    }

    [Fact]
    public void Failure_classification_never_contains_exception_or_identity_values()
    {
        var secretBearingFailure = new Exception("code=secret&email=person@example.vn");
        var category = IdentityFailureClassifier.Classify(secretBearingFailure);
        Assert.Equal("ProviderUnavailable", category.ToString());
        Assert.DoesNotContain("secret", category.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("person", category.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class MemoryStore : IIdentityAccessStore
    {
        public Dictionary<(string Issuer, string Subject), AccountId> Links { get; } = [];

        public Task<RegisterVerifiedIdentityResult> LinkVerifiedIdentityAsync(string issuer, string subject,
            string normalizedEmail, string displayEmail, CorrelationId correlationId, CancellationToken cancellationToken = default)
        {
            if (Links.TryGetValue((issuer, subject), out var existing))
                return Task.FromResult(new RegisterVerifiedIdentityResult(existing, false));
            var id = AccountId.New();
            Links[(issuer, subject)] = id;
            return Task.FromResult(new RegisterVerifiedIdentityResult(id, true));
        }
    }
}
