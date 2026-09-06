using NUnit.Framework;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Windows;

namespace Pos.E2E.Tests;

[TestFixture]
[NonParallelizable]
public sealed class PosDesktopFlows
{
    private WindowsDriver? _app;
    private string _dataDirectory = string.Empty;
    private int _stepDelay;

    [SetUp]
    public void StartApplication()
    {
        if (Environment.GetEnvironmentVariable("POS_RUN_E2E") != "1")
            Assert.Ignore("Set POS_RUN_E2E=1 and start Appium/WinAppDriver to run visible desktop tests.");

        _stepDelay = int.TryParse(Environment.GetEnvironmentVariable("POS_E2E_STEP_DELAY_MS"), out var delay)
            ? Math.Max(0, delay)
            : 500;
        _dataDirectory = Path.Combine(Path.GetTempPath(), "pos-e2e", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dataDirectory);

        var appPath = Environment.GetEnvironmentVariable("POS_E2E_APP_PATH") ?? DefaultAppPath();
        if (!File.Exists(appPath)) Assert.Fail($"Không tìm thấy ứng dụng tại {appPath}. Hãy build Pos.App trước.");

        var options = new AppiumOptions
        {
            AutomationName = "Windows",
            PlatformName = "Windows"
        };
        options.App = appPath;
        options.AddAdditionalAppiumOption("appArguments", $"--e2e-data=\"{_dataDirectory}\"");
        options.AddAdditionalAppiumOption("appWorkingDir", Path.GetDirectoryName(appPath)!);
        options.AddAdditionalAppiumOption("createSessionTimeout", 60_000);
        options.AddAdditionalAppiumOption("wadUrl", Environment.GetEnvironmentVariable("POS_WAD_URL") ?? "http://127.0.0.1:4724");

        var server = new Uri(Environment.GetEnvironmentVariable("POS_APPIUM_URL") ?? "http://127.0.0.1:4723");
        _app = new WindowsDriver(server, options, TimeSpan.FromMinutes(2));
        Thread.Sleep(int.TryParse(Environment.GetEnvironmentVariable("POS_E2E_STARTUP_DELAY_MS"), out var startupDelay) ? Math.Max(0, startupDelay) : 4_000);
        _app.Manage().Timeouts().ImplicitWait = TimeSpan.FromMilliseconds(250);
    }

    [TearDown]
    public void StopApplication()
    {
        if (_app is not null && TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
        {
            var directory = Path.Combine(TestContext.CurrentContext.WorkDirectory, "screenshots");
            Directory.CreateDirectory(directory);
            _app.GetScreenshot().SaveAsFile(Path.Combine(directory, $"{TestContext.CurrentContext.Test.Name}.png"));
        }

        _app?.Quit();
        _app?.Dispose();
        if (Directory.Exists(_dataDirectory)) Directory.Delete(_dataDirectory, true);
    }

    [Test]
    public void Menu_option_group_is_available_in_product_editor()
    {
        BootstrapAdministrator();
        OpenNavigation("Quản lý món");

        ClickName("Danh mục");
        TypeById("category-name", "Trà");
        ClickName("Lưu danh mục");

        ClickName("Nhóm tùy chọn");
        TypeById("option-group-label", "Độ ngọt");
        TypeByPlaceholder("Ví dụ: L", "100%");
        ClickName("Lưu nhóm");

        ClickName("Thêm món");
        var selector = WaitForName("Chọn nhóm tùy chọn để gán");
        selector.Click();
        Assert.That(WaitForName("Độ ngọt").Displayed, Is.True,
            "Nhóm vừa tạo phải xuất hiện ngay trong dialog thêm món.");
        Pause();
    }

    [Test]
    public void Sales_card_with_long_name_wraps_and_opens_configurator()
    {
        BootstrapAdministrator();
        CreateLongNamedProduct();
        OpenNavigation("Bán hàng");

        var card = WaitForNameContaining("Trà sữa ô long kem cheese trân châu đường đen đặc biệt");
        Assert.That(card.Displayed, Is.True);
        card.Click();
        Assert.That(WaitForName("Thêm vào giỏ").Displayed, Is.True);
        Pause();
    }

    [Test]
    public void Capture_design_review_screenshots_for_main_surfaces()
    {
        if (Environment.GetEnvironmentVariable("POS_CAPTURE_UI_SCREENSHOTS") != "1")
            Assert.Ignore("Set POS_CAPTURE_UI_SCREENSHOTS=1 with POS_RUN_E2E=1 to capture the visible design-review screenshot pack.");

        WaitForId("display-name");
        SaveScreenshot("01-first-run-setup");
        TypeById("display-name", "Quản trị E2E");
        TypeById("username", "admin-e2e");
        TypeById("password", "E2e-secure-123!");
        TypeById("confirm-password", "E2e-secure-123!");
        ClickName("Tạo tài khoản quản trị");

        WaitForId("username");
        SaveScreenshot("02-login");
        TypeById("username", "admin-e2e");
        TypeById("password", "E2e-secure-123!");
        ClickName("Đăng nhập");

        WaitForId("opening-cash");
        SaveScreenshot("03-open-shift");
        ClickNameContaining("Ca sáng");
        TypeById("opening-cash", "1000000");
        ClickName("Bắt đầu ca");
        WaitForName("Bán hàng");
        SaveScreenshot("04-sales-empty");

        OpenNavigation("Đơn hàng");
        SaveScreenshot("05-orders");
        OpenNavigation("Lịch sử");
        SaveScreenshot("06-transaction-history");
        OpenNavigation("Báo cáo");
        SaveScreenshot("07-daily-revenue-report");
        OpenNavigation("Quản lý món");
        SaveScreenshot("08-menu-management");
        ClickName("Thêm món");
        SaveScreenshot("09-menu-product-editor");
        OpenNavigation("Cài đặt");
        SaveScreenshot("10-settings");
        OpenNavigation("Tài khoản");
        SaveScreenshot("11-user-management");
        OpenNavigation("Kết ca");
        SaveScreenshot("12-close-shift");
    }

    [Test]
    public void History_date_and_status_filters_do_not_overlap_and_are_clickable()
    {
        BootstrapAdministrator();
        OpenNavigation("Lịch sử");

        var date = WaitForNameContaining("Hôm nay");
        var status = WaitForName("Lọc theo trạng thái");
        Assert.That(Intersects(ElementBounds(date), ElementBounds(status)), Is.False,
            "Bộ lọc ngày và trạng thái không được đè lên nhau.");

        status.Click();
        ClickName("Đã hủy");
        ClickName("Ngày trước");
        Assert.That(WaitForName("Ngày sau").Enabled, Is.True);
        Pause();
    }

    private void BootstrapAdministrator()
    {
        TypeById("display-name", "Quản trị E2E");
        TypeById("username", "admin-e2e");
        TypeById("password", "E2e-secure-123!");
        TypeById("confirm-password", "E2e-secure-123!");
        ClickName("Tạo tài khoản quản trị");

        TypeById("username", "admin-e2e");
        TypeById("password", "E2e-secure-123!");
        ClickName("Đăng nhập");

        ClickNameContaining("Ca sáng");
        TypeById("opening-cash", "1000000");
        ClickName("Bắt đầu ca");
        WaitForName("Bán hàng");
    }

    private void CreateLongNamedProduct()
    {
        OpenNavigation("Quản lý món");
        ClickName("Danh mục");
        TypeById("category-name", "Trà");
        ClickName("Lưu danh mục");

        ClickName("Thêm món");
        TypeById("product-name", "Trà sữa ô long kem cheese trân châu đường đen đặc biệt");
        TypeById("product-price", "55000");
        ClickName("Chọn danh mục món");
        ClickName("Trà");
        ClickName("Thêm món");
    }

    private void OpenNavigation(string name)
    {
        ClickName(name);
        Pause();
    }

    private IWebElement WaitForId(string automationId) => WaitFor(() =>
        _app!.FindElements(MobileBy.AccessibilityId(automationId)).FirstOrDefault(element => element.Displayed), automationId);

    private IWebElement WaitForName(string name) => WaitFor(() =>
        _app!.FindElements(MobileBy.Name(name)).FirstOrDefault(element => element.Displayed), name);

    private IWebElement WaitForNameContaining(string text) => WaitFor(() =>
        _app!.FindElements(By.XPath($"//*[contains(@Name, {XPathLiteral(text)})]")).FirstOrDefault(element => element.Displayed), text);

    private IWebElement WaitFor(Func<IWebElement?> find, string description)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        Exception? last = null;
        while (DateTime.UtcNow < until)
        {
            try
            {
                var element = find();
                if (element is not null) return element;
            }
            catch (WebDriverException exception)
            {
                last = exception;
            }
            Thread.Sleep(150);
        }
        throw new WebDriverTimeoutException($"Không tìm thấy '{description}'.", last);
    }

    private void TypeById(string automationId, string value)
    {
        var input = WaitForId(automationId);
        input.Click();
        input.SendKeys(Keys.Control + "a");
        input.SendKeys(value);
        Pause();
    }

    private void TypeByPlaceholder(string placeholder, string value)
    {
        var input = WaitForName(placeholder);
        input.Click();
        input.SendKeys(value);
        Pause();
    }

    private void ClickName(string name)
    {
        WaitForName(name).Click();
        Pause();
    }

    private void ClickNameContaining(string name)
    {
        WaitForNameContaining(name).Click();
        Pause();
    }

    private void Pause()
    {
        if (_stepDelay > 0) Thread.Sleep(_stepDelay);
    }

    private void SaveScreenshot(string name)
    {
        var directory = Environment.GetEnvironmentVariable("POS_E2E_SCREENSHOT_DIR")
            ?? Path.Combine(TestContext.CurrentContext.WorkDirectory, "design-screenshots");
        Directory.CreateDirectory(directory);
        _app!.GetScreenshot().SaveAsFile(Path.Combine(directory, $"{name}.png"));
        TestContext.AddTestAttachment(Path.Combine(directory, $"{name}.png"), name);
        Pause();
    }

    private static System.Drawing.Rectangle ElementBounds(IWebElement element) =>
        new(element.Location, element.Size);

    private static bool Intersects(System.Drawing.Rectangle first, System.Drawing.Rectangle second) =>
        first.IntersectsWith(second);

    private static string XPathLiteral(string value) => value.Contains('"')
        ? $"concat(\"{value.Replace("\"", "\", '\"', \"")}\")"
        : $"\"{value}\"";

    private static string DefaultAppPath()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        return Path.Combine(root, "src", "Pos.App", "bin", "Debug", "net10.0-windows10.0.19041.0", "win-x64", "Pos.App.exe");
    }
}
