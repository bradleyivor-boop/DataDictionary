using Bunit;
using DataDictionary.Web.Components;
using Shouldly;

namespace DataDictionary.Component.Tests;

public sealed class AccessDeniedTests : TestContext
{
    [Fact]
    public void R_SEC_02_Access_denied_page_has_a_heading_and_an_alert_message()
    {
        var cut = RenderComponent<AccessDenied>();

        cut.Find("h1").TextContent.ShouldBe("Access denied");
        cut.Find("p[role=alert]").TextContent.ShouldContain("no role");
    }

    [Fact]
    public void R_SEC_02_Access_denied_page_names_the_heading_as_the_section_label()
    {
        var cut = RenderComponent<AccessDenied>();

        var labelledBy = cut.Find("section").GetAttribute("aria-labelledby");
        cut.Find($"#{labelledBy}").TagName.ShouldBe("H1");
    }
}
