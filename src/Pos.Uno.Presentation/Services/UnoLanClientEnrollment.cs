using System.Text.Json;
using Pos.Core;

namespace Pos.Uno.Services;

public sealed record UnoLanEnrollmentRecord(
    string Endpoint,
    string CertificateSha256,
    DateTimeOffset EnrolledAt);

public interface IUnoLanClientEnrollment
{
    Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default);
    Task<UnoLanEnrollmentRecord?> GetEnrollmentAsync(CancellationToken cancellationToken = default);
    Task<(bool Success, string? Error)> ConfigureAsync(string endpoint, string certificateSha256, CancellationToken cancellationToken = default);
    Task<(bool Success, string? Error)> ResetAsync(CancellationToken cancellationToken = default);
}

public sealed class UnoLanClientEnrollment : IUnoLanClientEnrollment
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public UnoLanClientEnrollment(IPosAppEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        Directory.CreateDirectory(environment.AppDataDirectory);
        _filePath = Path.Combine(environment.AppDataDirectory, "lan-client-enrollment.json");
    }

    public async Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default)
        => await GetEnrollmentAsync(cancellationToken).ConfigureAwait(false) is not null;

    public async Task<UnoLanEnrollmentRecord?> GetEnrollmentAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_filePath))
                return null;
            var json = await File.ReadAllTextAsync(_filePath, cancellationToken).ConfigureAwait(false);
            var record = JsonSerializer.Deserialize<UnoLanEnrollmentRecord>(json, Json);
            if (record is null
                || !LanDiscovery.TryValidateEndpoint(record.Endpoint, UnoLanNetworkPolicy.IsPrivateOrLoopback, out _)
                || string.IsNullOrWhiteSpace(record.CertificateSha256))
                return null;
            return record;
        }
        catch
        {
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Success, string? Error)> ConfigureAsync(
        string endpoint,
        string certificateSha256,
        CancellationToken cancellationToken = default)
    {
        var normalizedEndpoint = endpoint?.Trim() ?? string.Empty;
        if (!LanDiscovery.TryValidateEndpoint(normalizedEndpoint, UnoLanNetworkPolicy.IsPrivateOrLoopback, out var uri))
            return (false, "Địa chỉ máy chủ phải là HTTPS IPv4 nội bộ hợp lệ.");

        var normalizedPin = certificateSha256?.Trim() ?? string.Empty;
        if (normalizedPin.Length < 32)
            return (false, "Thiếu dấu vân tay chứng chỉ TLS hợp lệ.");

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var record = new UnoLanEnrollmentRecord(uri!.AbsoluteUri, normalizedPin, DateTimeOffset.UtcNow);
            var tempPath = _filePath + ".tmp";
            var json = JsonSerializer.Serialize(record, Json);
            await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, _filePath, overwrite: true);
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Success, string? Error)> ResetAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (File.Exists(_filePath))
                File.Delete(_filePath);
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
        finally
        {
            _gate.Release();
        }
    }
}
