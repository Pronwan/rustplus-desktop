using Microsoft.VisualStudio.TestTools.UnitTesting;
using RustPlusDesk.Services.Cloud;

namespace RustPlusDesktop.Tests;

[TestClass]
public sealed class SiteNoticeTests
{
    private const string Feed = """
        {"data":{"id":"facepunch_block_2026_12","level":"critical","link_url":"https://discord.gg/x",
          "copy":{"en":{"title":"Blocked","body":"Use the offline tools.","link":"Discord"},
                  "de":{"title":"Gesperrt","body":"Nutzt die Offline-Tools.","link":""}}}}
        """;

    [TestMethod]
    public void ReadsTheNotice()
    {
        var n = SiteNotice.Parse(Feed);

        Assert.IsNotNull(n);
        Assert.AreEqual("facepunch_block_2026_12", n.Id);
        Assert.AreEqual("critical", n.Level);
        Assert.AreEqual("https://discord.gg/x", n.LinkUrl);
        Assert.AreEqual("Gesperrt", n.Copies["de"].Title);
    }

    [TestMethod]
    public void ShowsNothingWithoutANotice()
    {
        Assert.IsNull(SiteNotice.Parse("{\"data\":null}"));
        Assert.IsNull(SiteNotice.Parse("not json"));
        // English is the fallback every client relies on.
        Assert.IsNull(SiteNotice.Parse("{\"data\":{\"id\":\"x\",\"copy\":{\"de\":{\"title\":\"a\",\"body\":\"b\"}}}}"));
    }

    [TestMethod]
    public void DropsLinksThatAreNotWebLinks()
    {
        var n = SiteNotice.Parse(Feed.Replace("https://discord.gg/x", "file:///C:/Windows/System32/calc.exe"));

        Assert.IsNotNull(n);
        Assert.IsNull(n.LinkUrl);
    }

    [TestMethod]
    public void UnknownLevelReadsAsWarning()
    {
        Assert.AreEqual("warning", SiteNotice.Parse(Feed.Replace("critical", "panic"))!.Level);
    }
}
