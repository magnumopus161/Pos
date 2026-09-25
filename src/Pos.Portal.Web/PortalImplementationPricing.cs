using Microsoft.Extensions.Configuration;

namespace Pos.Portal.Web;

public sealed record PortalImplementationPackage(
    string Code,
    string Name,
    int PriceVnd,
    string Summary,
    IReadOnlyList<string> Includes,
    bool Featured = false);

/// <summary>
/// One-time onboarding/service prices shown beside the subscription schedule. These are not licences
/// and do not affect signed entitlement amounts.
/// </summary>
public sealed class PortalImplementationPriceSchedule
{
    public const string ConfigurationPath = "Portal:ImplementationPackages";

    static readonly IReadOnlyList<PortalImplementationPackage> Defaults =
    [
        new("starter", "Khởi động", 990_000, "Lite 1 năm cho quán tự cài, tự nhập menu.",
            ["Lite 1 năm", "Tài liệu cài đặt", "Hỗ trợ chat giờ hành chính"]),
        new("remote-ready", "Cài sẵn", 1_490_000, "Lite 1 năm kèm cài từ xa và cấu hình cơ bản.",
            ["Lite 1 năm", "Cài từ xa", "Máy in/PayOS cơ bản"], Featured: true),
        new("operate", "Vận hành", 1_990_000, "Standard 1 năm cho quán có bàn và nhân viên.",
            ["Standard 1 năm", "Cài từ xa", "Nhập menu cơ bản"]),
        new("professional", "Chuyên nghiệp", 2_990_000, "Pro 1 năm kèm setup đầy đủ và đào tạo online.",
            ["Pro 1 năm", "Setup đầy đủ", "Đào tạo online 60 phút"]),
    ];

    public IReadOnlyList<PortalImplementationPackage> Packages { get; }

    public PortalImplementationPriceSchedule() : this(Defaults) { }

    public PortalImplementationPriceSchedule(IConfiguration configuration)
        : this(Load(configuration.GetSection(ConfigurationPath))) { }

    internal PortalImplementationPriceSchedule(IReadOnlyList<PortalImplementationPackage> packages)
    {
        Packages = packages;
    }

    static IReadOnlyList<PortalImplementationPackage> Load(IConfigurationSection section)
    {
        if (!section.GetChildren().Any()) return Defaults;

        var byCode = Defaults.ToDictionary(package => package.Code, StringComparer.OrdinalIgnoreCase);
        var result = new List<PortalImplementationPackage>();
        foreach (var package in section.GetChildren())
        {
            if (!byCode.TryGetValue(package.Key, out var fallback)
                || !int.TryParse(package["Price"], out var price)
                || price < 0 || price > 50_000_000)
                throw new InvalidOperationException($"Invalid {ConfigurationPath}:{package.Key}; set a known package code and a non-negative VND Price.");

            result.Add(fallback with { PriceVnd = price });
        }

        if (result.Count != Defaults.Count)
            throw new InvalidOperationException($"{ConfigurationPath} must define all four packages or be omitted to use defaults.");

        return result;
    }
}
