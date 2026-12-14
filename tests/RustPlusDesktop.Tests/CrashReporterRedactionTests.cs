using Microsoft.VisualStudio.TestTools.UnitTesting;
using RustPlusDesk.Services;

namespace RustPlusDesktop.Tests;

[TestClass]
public class CrashReporterRedactionTests
{
    private const string CompanionToken =
        "eyJzdGVhbUlkIjoiNzY1NjExOTgwMDAwMDAwMDAiLCJzaWQiOiJhYmMiLCJmbG93IjoidGhpcmRfcGFydHkifQ==" +
        ".EcsEPfTz1cXKgQUIsHDFgSa9hlo+08ZxdgJ5wxV85XRKUBBKtNFyZMDpg7x/4JDgJdDqPWeavMth+e8UhTXiAg==";

    [TestMethod]
    public void CompanionLoginMessage_LosesTheToken()
    {
        var line = "[fcm-native] WebView2 message received: {\"SteamId\":\"76561198000000000\",\"Token\":\"" + CompanionToken + "\"}";
        var redacted = CrashReporter.RedactSecrets(line);

        Assert.IsFalse(redacted.Contains("EcsEPfTz"), redacted);
        Assert.IsFalse(redacted.Contains("eyJzdGVhbUlk"), redacted);
        Assert.IsTrue(redacted.Contains("76561198000000000"), "the Steam ID is not a secret and stays readable");
    }

    [TestMethod]
    public void BearerHeaderAndCodeField_AreMasked()
    {
        Assert.AreEqual("Authorization: Bearer [redacted]",
            CrashReporter.RedactSecrets("Authorization: Bearer abcdefghijklmnop1234567890"));
        Assert.AreEqual("code=[redacted]",
            CrashReporter.RedactSecrets("code=AbCdEfGhIjKlMnOpQrSt"));
    }

    [TestMethod]
    public void OrdinaryLogLines_StayUntouched()
    {
        const string line = "[fcm-native] Successfully authenticated: SteamId=76561198000000000, Token len=277";
        Assert.AreEqual(line, CrashReporter.RedactSecrets(line));
        Assert.AreEqual("State #14445254: OFF (SmartAlarm)", CrashReporter.RedactSecrets("State #14445254: OFF (SmartAlarm)"));
    }
}
