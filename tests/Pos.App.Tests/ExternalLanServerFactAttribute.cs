namespace Pos.App.Tests;

/// <summary>
/// Opt-in fact for probing an already-running LAN Server that this test process does not host —
/// for example the Android `LanServer` build reached through a device port forward. It is skipped
/// (never silently passed) when the target is not configured.
/// </summary>
public sealed class ExternalLanServerFactAttribute : FactAttribute
{
    public const string EndpointVariable = "POS_LAN_EXTERNAL_SERVER";
    public const string PinVariable = "POS_LAN_EXTERNAL_PIN";
    public const string UserVariable = "POS_LAN_EXTERNAL_USER";
    public const string PasswordVariable = "POS_LAN_EXTERNAL_PASSWORD";

    public ExternalLanServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EndpointVariable)))
            Skip = $"Set {EndpointVariable}/{PinVariable}/{UserVariable}/{PasswordVariable} to probe a running LAN Server (for example the Android LanServer build).";
    }
}
