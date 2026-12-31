using OpenCAD2D.Share;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The links of the pages of opencad2d.com in its other languages (<c>/vi/share/stairs</c>, <c>/zh-cn/share/stairs</c>)
    /// are links to a tool.
    /// </summary>
    public class ShareViLinkTests
    {
        [Theory]
        [InlineData("https://opencad2d.com/vi/share/stairs", "stairs")]
        [InlineData("https://opencad2d.com/vi/share/stairs/", "stairs")]
        [InlineData("https://www.opencad2d.com/vi/share/stairs?tab=code#top", "stairs")]
        [InlineData("\t https://opencad2d.com/VI/Share/Stairs-2 \t", "stairs-2")]
        [InlineData("https://opencad2d.com/en/share/stairs", "stairs")]
        [InlineData("https://opencad2d.com/ko/share/stairs", "stairs")]
        [InlineData("https://opencad2d.com/zh-cn/share/stairs", "stairs")]
        [InlineData("https://www.opencad2d.com/pt-BR/share/stairs/?ref=x", "stairs")]
        public void ALinkToAPageOfAToolInAnotherLanguage_GivesItsSlug(string link, string slug)
        {
            Assert.True(ShareLink.TryGetSlug(link, ShareLink.Site, out string found));
            Assert.Equal(slug, found);
        }

        [Theory]
        [InlineData("https://opencad2d.com/vi/share")]
        [InlineData("https://opencad2d.com/vi/stairs")]
        [InlineData("https://opencad2d.com/vi/share/by/someone")]
        [InlineData("https://opencad2d.com/vi/vi/share/stairs")]
        [InlineData("https://opencad2d.com/eng/share/stairs")]
        [InlineData("https://opencad2d.com/v/share/stairs")]
        [InlineData("https://opencad2d.com/v1/share/stairs")]
        [InlineData("https://opencad2d.com/zh_cn/share/stairs")]
        [InlineData("https://opencad2d.com/zh-c/share/stairs")]
        [InlineData("https://opencad2d.com/zh-hans/share/stairs")]
        [InlineData("https://opencad2d.com/zh-cn/vi/share/stairs")]
        [InlineData("https://opencad2d.com/%C3%A9%C3%A9/share/stairs")]
        [InlineData("https://opencad2d.com/share/vi/stairs")]
        [InlineData("https://example.com/vi/share/stairs")]
        [InlineData("https://vi.opencad2d.com/share/stairs")]
        [InlineData("https://opencad2d.com.example.com/vi/share/stairs")]
        [InlineData("https://opencad2d.com@example.com/vi/share/stairs")]
        [InlineData("https://someone@opencad2d.com/vi/share/stairs")]
        [InlineData("https://opencad2d.com:8443/vi/share/stairs")]
        [InlineData("http://opencad2d.com/vi/share/stairs")]
        [InlineData("//opencad2d.com/vi/share/stairs")]
        [InlineData("https://opencad2d.com/vi//share/stairs")]
        [InlineData("https://opencad2d.com/vi%2Fshare%2Fstairs")]
        [InlineData("https://opencad2d.com/vi/share/stairs/code")]
        public void AnotherPageUnderALanguage_GivesNoSlug(string link)
        {
            Assert.False(ShareLink.TryGetSlug(link, ShareLink.Site, out string slug));
            Assert.Null(slug);
        }
    }
}
