using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Domain;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class ArMenuTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>A one-triangle model, sizeM metres across, as a binary glTF.</summary>
    public static byte[] Model(double sizeM = 0.25)
    {
        var bin = new byte[36];
        float[] pts = [0, 0, 0, (float)sizeM, 0, 0, 0, 0.05f, (float)sizeM];
        Buffer.BlockCopy(pts, 0, bin, 0, 36);
        var json = JsonSerializer.Serialize(new
        {
            asset = new { version = "2.0" },
            buffers = new[] { new { byteLength = 36 } },
            bufferViews = new[] { new { buffer = 0, byteLength = 36 } },
            accessors = new[] { new { bufferView = 0, componentType = 5126, count = 3, type = "VEC3", min = new[] { 0, 0, 0 }, max = new[] { sizeM, 0.05, sizeM } } },
            meshes = new[] { new { primitives = new[] { new { attributes = new { POSITION = 0 } } } } },
            nodes = new[] { new { mesh = 0 } }, scenes = new[] { new { nodes = new[] { 0 } } }, scene = 0,
        });
        var j = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(12 + 8 + j.Length + 8 + bin.Length));
        w.Write((uint)j.Length); w.Write(0x4E4F534Au); w.Write(j);
        w.Write((uint)bin.Length); w.Write(0x004E4942u); w.Write(bin);
        return ms.ToArray();
    }

    [Fact]
    public void Reads_the_size_and_refuses_files_that_are_not_models()
    {
        var (info, error) = Glb.Read(Model(0.25));
        Assert.Null(error);
        Assert.Equal(25, info!.SizeCm);
        Assert.Empty(info.Warnings);
        Assert.Contains(Glb.Read(Model(25)).Info!.Warnings, w => w.Contains("bigger than a plate"));
        Assert.StartsWith("Upload a .glb file", Glb.Read(Encoding.UTF8.GetBytes("this is not a 3d model at all")).Error);
    }

    [Fact]
    public async Task Head_office_turns_a_dish_into_an_AR_dish_customers_can_open()
    {
        var hq = await factory.As("hq");
        var dish = (await hq.GetFromJsonAsync<List<ArDto>>("/api/menu/ar", Json))!.First();
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync($"/api/menu/{dish.MenuItemId}/ar", new { enabled = true }, Json)).StatusCode); // no model yet

        async Task<HttpResponseMessage> Upload(HttpClient c, byte[] bytes)
        {
            using var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", "dish.glb" } };
            return await c.PostAsync($"/api/menu/{dish.MenuItemId}/ar/model", form);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await Upload(await factory.As("thamel.manager"), Model())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(hq, Encoding.UTF8.GetBytes("not a model, just some text here"))).StatusCode);
        var up = (await (await Upload(hq, Model())).Content.ReadFromJsonAsync<ArUpload>(Json))!;
        Assert.Equal(25, up.Ar.SizeCm);
        var saved = (await (await hq.PutAsJsonAsync($"/api/menu/{dish.MenuItemId}/ar",
            new { enabled = true, aroma = "Ghee, cumin and toasted millet", taste = "Earthy and buttery", spice = 1, portion = "Serves one" }, Json)).Content.ReadFromJsonAsync<ArDto>(Json))!;
        Assert.True(saved.Enabled);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync($"/api/menu/{dish.MenuItemId}/ar", new { enabled = true, spice = 7 }, Json)).StatusCode);

        var anon = factory.CreateClient();
        var outlets = (await anon.GetFromJsonAsync<List<ShopOutletSummary>>("/api/shop/outlets", Json))!;
        var shop = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{outlets[0].Id}", Json))!;
        var item = shop.Menu.Single(m => m.Id == dish.MenuItemId);
        Assert.Equal("Ghee, cumin and toasted millet", item.Ar!.Aroma);
        var file = await anon.GetAsync(item.Ar.ModelUrl);
        Assert.Equal("model/gltf-binary", file.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Model(), await file.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/api/shop/ar/..%2Fappsettings.json")).StatusCode);

        // A new model replaces the old file; removing it takes the dish out of AR.
        var second = (await (await Upload(hq, Model(0.3))).Content.ReadFromJsonAsync<ArUpload>(Json))!;
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync(item.Ar.ModelUrl)).StatusCode);
        Assert.Equal(30, second.Ar.SizeCm);
        (await hq.DeleteAsync($"/api/menu/{dish.MenuItemId}/ar/model")).EnsureSuccessStatusCode();
        shop = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{outlets[0].Id}", Json))!;
        Assert.Null(shop.Menu.Single(m => m.Id == dish.MenuItemId).Ar);
    }
}
