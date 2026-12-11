using Pos.Core;

namespace Pos.Uno.Services;

internal sealed partial class ConfiguredLanClient
{
    public Task<LanSessionQrResult?> RefreshSessionQrAsync(LanSessionQrStatusCommand command,
        CancellationToken cancellationToken = default) => Delegate<LanSessionQrResult?>(null,
            client => client.RefreshSessionQrAsync(command, cancellationToken), cancellationToken);
    public Task<LanSessionQrResult?> FindSessionQrStatusAsync(LanSessionQrStatusCommand command,
        CancellationToken cancellationToken = default) => Delegate<LanSessionQrResult?>(null,
            client => client.FindSessionQrStatusAsync(command, cancellationToken), cancellationToken);
}
