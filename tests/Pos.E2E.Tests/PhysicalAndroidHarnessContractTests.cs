using NUnit.Framework;

namespace Pos.E2E.Tests;

/// <summary>Fast preflight safety contracts: no adb, device, browser or native process is launched.</summary>
[TestFixture]
[Category("AndroidHarnessContract")]
public sealed class PhysicalAndroidHarnessContractTests
{
    [TestCase("com.beansandbills.pos")]
    [TestCase("com.beansandbills.pos.navuat")]
    [TestCase("com.beansandbills.pos.lane2e.other")]
    [TestCase("comXbeansandbillsXposXlane2e")]
    public void Wrong_APK_identity_is_refused_even_when_debuggable(string id) =>
        Assert.Throws<InvalidOperationException>(() => PhysicalAndroidApp.ValidateApkBadging(
            $"package: name='{id}' versionCode='1'\napplication-debuggable\n"));

    [Test]
    public void Dedicated_Release_APK_is_refused() => Assert.Throws<InvalidOperationException>(() =>
        PhysicalAndroidApp.ValidateApkBadging("package: name='com.beansandbills.pos.lane2e' versionCode='1'\n"));

    [Test]
    public void Debug_text_inside_another_field_cannot_bypass_guard() => Assert.Throws<InvalidOperationException>(() =>
        PhysicalAndroidApp.ValidateApkBadging("package: name='com.beansandbills.pos.lane2e'\napplication-label:'application-debuggable'\n"));

    [TestCase("\n")]
    [TestCase("\r\n")]
    public void Exact_dedicated_Debug_identity_is_accepted(string newline) => Assert.DoesNotThrow(() =>
        PhysicalAndroidApp.ValidateApkBadging("package: name='com.beansandbills.pos.lane2e' versionCode='1'" + newline + "application-debuggable" + newline));
}
