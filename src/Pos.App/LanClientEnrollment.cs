namespace Pos.App;

public interface ILanClientEnrollment
{
    Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default);
    Task<(bool Success, string? Error)> ConfigureAsync(string endpoint, string certificateSha256,
        CancellationToken cancellationToken = default);
}
