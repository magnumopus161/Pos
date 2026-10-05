namespace Pos.Core;

/// <summary>
/// Order-code boundary shared by every role. The authoritative deployment issues the code; a LAN
/// client must never mint one locally, because only the server can make it unique and durable.
/// </summary>
public interface ISalesOrderCodeIssuer
{
    Task<string> NextCodeAsync();
}

/// <summary>Authoritative local issuer: the server's own order store.</summary>
public sealed class OrderStoreCodeIssuer(IOrderStore orders) : ISalesOrderCodeIssuer
{
    public Task<string> NextCodeAsync() => orders.NextCodeAsync();
}

/// <summary>LAN client issuer. No local code exists until the server commits a bill or payment session.</summary>
public sealed class LanClientOrderCodeIssuer : ISalesOrderCodeIssuer
{
    public Task<string> NextCodeAsync() => throw new NotSupportedException(
        "Mã đơn do máy chủ cấp khi lưu bill hoặc tạo phiên thanh toán; máy trạm không tự tạo mã.");
}
