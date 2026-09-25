using System.Security.Cryptography;
using System.Text.Json;
using Pos.Core;

namespace Pos.Tests;

// Test-only private-key operation. This file is linked into test projects, never Pos.Core/Pos.App.
internal static class TestSignedEnvelopeSigner
{
    internal static SignedEnvelope Sign<T>(T value, ECDsa privateKey)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(value);
        return new SignedEnvelope(Convert.ToBase64String(payload),
            Convert.ToBase64String(privateKey.SignData(payload, HashAlgorithmName.SHA256)));
    }
}
