namespace Pos.App;

// The Windows Kestrel waiter/self-order HTTP host is not a POS multi-device API,
// nor is Microsoft.AspNetCore.App available as an Android runtime pack. Do not
// expose HTTP or issue pairing URLs from Android before a supported HTTPS host exists.
public sealed class SelfOrderLanHost : Pos.Core.ISelfOrderLanHost
{
    public Task<Pos.Core.SelfOrderLanHostStatus> StatusAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new Pos.Core.SelfOrderLanHostStatus(Enabled, WaiterEnabled, IsRunning, StartError, PublicBaseUrl, WaiterBaseUrl));
    public bool Enabled => false;
    public bool WaiterEnabled => false;
    public bool IsRunning => false;
    public string StartError => "Máy chủ LAN trên Android chưa được hỗ trợ.";
    public int Port => 0;
    public string PublicBaseUrl => "";
    public string WaiterBaseUrl => "";
    public string WaiterPairUrl(string code) => "";
    public Task ReloadSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
