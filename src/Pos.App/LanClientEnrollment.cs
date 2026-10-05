namespace Pos.App;

/// <summary>Explicit, guarded request to forget the paired server so the Client can pair again.</summary>
public interface ILanClientEnrollmentReset
{
    Task<(bool Success, string? Error)> ResetAsync(CancellationToken cancellationToken = default);
}

public interface ILanClientEnrollment
{
    Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default);
    Task<(bool Success, string? Error)> ConfigureAsync(string endpoint, string certificateSha256,
        CancellationToken cancellationToken = default);
}
