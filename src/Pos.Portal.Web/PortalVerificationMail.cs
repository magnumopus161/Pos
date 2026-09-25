using System.Net;
using System.Net.Mail;

namespace Pos.Portal.Web;

public interface IPortalVerificationMail
{
    Task SendAsync(string email, string accountId, string token, string? planCode = null);
}

/// <summary>Never log or return the verification token. SMTP STARTTLS is mandatory.</summary>
public sealed class PortalVerificationMail(PortalOptions options) : IPortalVerificationMail
{
    public async Task SendAsync(string email, string accountId, string token, string? planCode = null)
    {
        if (!options.CanEmail) throw new InvalidOperationException("Chưa cấu hình gửi email xác minh qua TLS.");
        var plan = PortalPlanCatalog.Find(planCode)?.Code;
        var link = options.AbsoluteUrl($"/account/verify?id={Uri.EscapeDataString(accountId)}&token={Uri.EscapeDataString(token)}"
            + (plan is null ? "" : $"&plan={Uri.EscapeDataString(plan)}"));
        using var message = new MailMessage(new MailAddress(options.SmtpFrom), new MailAddress(email))
        {
            Subject = "Link đăng nhập Pos",
            Body = $"Mở liên kết này trong 15 phút rồi nhấn xác nhận để vào tài khoản Pos:\n{link}\nNếu bạn không yêu cầu, bỏ qua email này. Không chia sẻ liên kết.",
        };
        using var smtp = new SmtpClient(options.SmtpHost, options.SmtpPort)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(options.SmtpUser, options.SmtpPassword),
            DeliveryMethod = SmtpDeliveryMethod.Network,
        };
        await smtp.SendMailAsync(message);
    }
}
