using System;
using System.Net.WebSockets;
using RustPlusDesk.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RustPlusDesktop.Tests;

[TestClass]
public class RustPlusConnectionPolicyTests
{
    [TestMethod]
    public void FindAppScript_ReadsTheMainScript()
    {
        const string html = "<script defer=\"defer\" src=\"/static/runtime.69a587956049c83c3568.js\"></script>"
            + "<script defer=\"defer\" src=\"/static/app.3815b061712ed99376ea.js\"></script>";

        Assert.AreEqual("/static/app.3815b061712ed99376ea.js", RustPlusProtocol.FindAppScript(html));
        Assert.IsNull(RustPlusProtocol.FindAppScript("<html></html>"));
    }

    [TestMethod]
    public void FindBuildTime_GivesTheProtocolVersion()
    {
        const string js = "var a={x:1};const Ka=\"2026-12-05T03:50:56.035Z\";function i(){return Date.parse(Ka)}";

        var built = RustPlusProtocol.FindBuildTime(js);

        Assert.AreEqual(RustPlusProtocol.FallbackVersion, built!.Value.ToUnixTimeMilliseconds());
        Assert.IsNull(RustPlusProtocol.FindBuildTime("no dates here"));
    }

    [TestMethod]
    public void LoginLock_OnlyA423LocksAndAValidCheckClears()
    {
        RustPlusLoginLock.Clear();
        Assert.IsFalse(RustPlusLoginLock.Observe("Response status code does not indicate success: 401 (Unauthorized)."));
        Assert.IsFalse(RustPlusLoginLock.IsLocked);

        Assert.IsTrue(RustPlusLoginLock.Observe("Facepunch returned HTTP 423 (Locked)."));
        Assert.IsTrue(RustPlusLoginLock.IsLocked);

        RustPlusLoginLock.Clear();
        Assert.IsFalse(RustPlusLoginLock.IsLocked);
    }

    [TestMethod]
    public void AbandonedRustPlusRequests_AreNotCrashes()
    {
        Assert.IsTrue(CrashReporter.IsAbandonedRustPlusRequest(new TimeoutException("The Rust+ request (Seq 7) timed out after 30s.")));
        Assert.IsTrue(CrashReporter.IsAbandonedRustPlusRequest(new WebSocketException(WebSocketError.ConnectionClosedPrematurely)));
        Assert.IsFalse(CrashReporter.IsAbandonedRustPlusRequest(new TimeoutException("Something else timed out.")));
        Assert.IsFalse(CrashReporter.IsAbandonedRustPlusRequest(new NullReferenceException()));
    }
}
