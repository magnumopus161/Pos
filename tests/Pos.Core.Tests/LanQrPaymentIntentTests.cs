using Pos.Core;

namespace Pos.Core.Tests;

public sealed class LanQrPaymentIntentTests
{
    private const string Endpoint = "https://192.168.1.10:8443";
    private static readonly string Pin = new('A', 64);

    [Fact]
    public void Exact_intent_roundtrips_and_wrong_server_never_restores()
    {
        var command = new LanCreateQrPaymentCommand(Guid.NewGuid(), "bill", 2);
        var json = LanQrPaymentIntentCodec.Encode(command, Endpoint, Pin);
        Assert.Equal(command, LanQrPaymentIntentCodec.Decode(json, Endpoint, Pin.ToLowerInvariant()).Command);
        Assert.Equal(LanQrPaymentIntentLoadStatus.ServerMismatch,
            LanQrPaymentIntentCodec.Decode(json, "https://192.168.1.11:8443", Pin).Status);
        Assert.Equal(LanQrPaymentIntentLoadStatus.ServerMismatch,
            LanQrPaymentIntentCodec.Decode(json, Endpoint, new string('B', 64)).Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    public void Corrupt_storage_blocks_instead_of_appearing_empty(string json)
        => Assert.Equal(LanQrPaymentIntentLoadStatus.Invalid,
            LanQrPaymentIntentCodec.Decode(json, Endpoint, Pin).Status);

    [Fact]
    public void Version_and_size_are_bounded_and_missing_is_distinct()
    {
        var json = LanQrPaymentIntentCodec.Encode(new(Guid.NewGuid(), "bill", 2), Endpoint, Pin);
        Assert.Equal(LanQrPaymentIntentLoadStatus.Invalid,
            LanQrPaymentIntentCodec.Decode(json.Replace("\"Version\":1", "\"Version\":2"), Endpoint, Pin).Status);
        Assert.Equal(LanQrPaymentIntentLoadStatus.Invalid,
            LanQrPaymentIntentCodec.Decode(new string('x', 4097), Endpoint, Pin).Status);
        Assert.Equal(LanQrPaymentIntentLoadStatus.None, LanQrPaymentIntentCodec.Decode(null, Endpoint, Pin).Status);
        Assert.Throws<ArgumentException>(() => LanQrPaymentIntentCodec.Encode(new(Guid.Empty, "bill", 2), Endpoint, Pin));
    }
}
