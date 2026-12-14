using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Franchise.Api.Modules.Platform;

namespace Franchise.Api.Tests;

[Collection("db")]
public class ThemeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];

    [Fact]
    public async Task Head_office_sets_the_brand_theme_and_every_app_can_read_it()
    {
        var anon = factory.CreateClient();
        var hq = await factory.As("hq");
        var manager = await factory.As("thamel.manager");

        var start = (await anon.GetFromJsonAsync<ThemeDto>("/api/theme", Json))!;
        Assert.Equal("#f2621c", start.Primary);
        Assert.Equal("system", start.Mode);
        Assert.Null(start.LogoUrl);

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync("/api/theme", new { primary = "#1f8a4c", accent = "#f2621c", mode = "light" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PutAsJsonAsync("/api/theme", new { primary = "#1f8a4c", accent = "#f2621c", mode = "light" }, Json)).StatusCode);
        // Not a colour, an unknown mode, and a main colour white text can't be read on.
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync("/api/theme", new { primary = "orange", accent = "#f2621c", mode = "light" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync("/api/theme", new { primary = "#1f8a4c", accent = "#f2621c", mode = "sepia" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync("/api/theme", new { primary = "#ffe066", accent = "#f2621c", mode = "light" }, Json)).StatusCode);

        var saved = await hq.PutAsJsonAsync("/api/theme", new { primary = "#1F8A4C", accent = "#f2621c", mode = "dark" }, Json);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var now = (await anon.GetFromJsonAsync<ThemeDto>("/api/theme", Json))!;
        Assert.Equal(("#1f8a4c", "#f2621c", "dark"), (now.Primary, now.Accent, now.Mode));
        Assert.Equal("Head office", now.UpdatedBy);
        Assert.NotEqual("default", now.Version);

        // Logo: only real pictures, then it's served publicly and replaced cleanly.
        async Task<HttpResponseMessage> Upload(byte[] bytes)
        {
            using var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", "logo.png" } };
            return await hq.PostAsync("/api/theme/logo", form);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload("<svg onload=alert(1)>"u8.ToArray())).StatusCode);
        var up = (await (await Upload(Png)).Content.ReadFromJsonAsync<ThemeDto>(Json))!;
        Assert.Matches("^/api/theme/logo/brand-logo-[0-9a-f]{32}\\.png$", up.LogoUrl);
        var img = await anon.GetAsync(up.LogoUrl);
        Assert.Equal(HttpStatusCode.OK, img.StatusCode);
        Assert.Equal("image/png", img.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/api/theme/logo/..%2Fappsettings.json")).StatusCode);

        // Changing colours keeps the logo; removing the logo keeps the colours.
        var again = (await (await hq.PutAsJsonAsync("/api/theme", new { primary = "#f2621c", accent = "#22a05e", mode = "system" }, Json)).Content.ReadFromJsonAsync<ThemeDto>(Json))!;
        Assert.Equal(up.LogoUrl, again.LogoUrl);
        var gone = (await (await hq.DeleteAsync("/api/theme/logo")).Content.ReadFromJsonAsync<ThemeDto>(Json))!;
        Assert.Null(gone.LogoUrl);
        Assert.Equal("#f2621c", gone.Primary);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync(up.LogoUrl)).StatusCode);
    }

    [Theory]
    [InlineData("#ffffff", "#000000", 21.0)]
    [InlineData("#ffffff", "#f2621c", 3.2)]
    [InlineData("#ffffff", "#ffffff", 1.0)]
    public void Contrast_matches_wcag(string a, string b, double expected) => Assert.Equal(expected, Math.Round(Branding.Contrast(a, b), 1));
}
