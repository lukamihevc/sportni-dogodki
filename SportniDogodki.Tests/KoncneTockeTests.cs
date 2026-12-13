using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static SportniDogodki.Tests.PrijavaEkipeTests;

namespace SportniDogodki.Tests;

/// <summary>Registracija endpointov UZ-23 do UZ-30 in preverjanje skozi HTTP pipeline.</summary>
[TestClass]
public class KoncneTockeTests : TestnaOsnova
{
    [TestMethod]
    public void Test_MapEndpointi()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(new Baza("Data Source=:memory:"));
        var app = builder.Build();

        Assert.AreSame(app, app.MapPregledPrijav());
        Assert.AreSame(app, app.MapOdlocitevPrijave());
        Assert.AreSame(app, app.MapRokPrijav());
        Assert.AreSame(app, app.MapSistemTekmovanja());
        Assert.AreSame(app, app.MapRazpored());
        Assert.AreSame(app, app.MapUrejanjeTekme());
        Assert.AreSame(app, app.MapTekme());

        var poti = ((IEndpointRouteBuilder)app)
            .DataSources.SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText)
            .ToList();
        CollectionAssert.IsSubsetOf(
            new[]
            {
                "/api/tekmovanja/{tekmovanjeId:long}/prijave",
                "/api/tekmovanja/{tekmovanjeId:long}/prijave/{prijavaId:long}/odlocitev",
                "/api/tekmovanja/{tekmovanjeId:long}/rok-prijav",
                "/api/tekmovanja/{tekmovanjeId:long}/sistem",
                "/api/tekmovanja/{tekmovanjeId:long}/razpored",
                "/api/tekme/{tekmaId:long}",
                "/api/ekipe/{ekipaId:long}/tekme",
            },
            poti
        );
    }

    [TestMethod]
    public async Task Test_Http_PodrobnostiTekmeDostopneBrezPrijave()
    {
        var (_, tekmovanje) = await TekmovanjeAsync();
        var ekipe = await PotrjeneEkipeAsync(tekmovanje, 2);
        var tekma = await TekmaAsync(tekmovanje, ekipe[0], ekipe[1], DateTimeOffset.UtcNow.AddDays(2));

        await using var factory = UstvariAplikacijo(_pot);
        using var client = factory.CreateClient(); // brez prijave

        var odgovor = await client.GetAsync($"/api/tekme/{tekma}");
        Assert.AreEqual(HttpStatusCode.OK, odgovor.StatusCode);
        var telo = await odgovor.Content.ReadFromJsonAsync<TekmaOdgovor>();
        Assert.AreEqual(ekipe[0], telo!.Domaca!.Id);
        Assert.IsNull(telo.Lokacija);

        var razpored = await client.GetAsync($"/api/tekmovanja/{tekmovanje}/razpored");
        Assert.AreEqual(HttpStatusCode.OK, razpored.StatusCode);
    }

    [TestMethod]
    public async Task Test_Http_OrganizatorPotrdiInUstvariRazpored()
    {
        await using var factory = UstvariAplikacijo(_pot);
        var (client, organizator) = await PrijavljenClientAsync(factory, _baza, "organizator");
        using var _c = client;
        var tekmovanje = await DodajTekmovanjeAsync(_baza, organizatorId: organizator);
        var prva = await PrijavljenaEkipaAsync(tekmovanje);
        await PrijavljenaEkipaAsync(tekmovanje, PrijavaEkipe.StatusPotrjeno);

        var odlocitev = await client.PutAsJsonAsync(
            $"/api/tekmovanja/{tekmovanje}/prijave/{prva.Prijava}/odlocitev",
            new OdlocitevZahteva("potrdi", null)
        );
        Assert.AreEqual(HttpStatusCode.OK, odlocitev.StatusCode);

        var pregled = await client.GetFromJsonAsync<PregledPrijavOdgovor>(
            $"/api/tekmovanja/{tekmovanje}/prijave"
        );
        Assert.AreEqual("2/8", pregled!.Zasedenost);

        var razpored = await client.PostAsync($"/api/tekmovanja/{tekmovanje}/razpored", null);
        Assert.AreEqual(HttpStatusCode.Created, razpored.StatusCode);
    }

    [TestMethod]
    public async Task Test_Http_TekmovalecNeMoreUrejatiTekmovanja_Vrne403()
    {
        var (_, tekmovanje) = await TekmovanjeAsync();
        await using var factory = UstvariAplikacijo(_pot);
        var (client, _) = await PrijavljenClientAsync(factory, _baza, "tekmovalec");
        using var _c = client;

        var odgovor = await client.PutAsJsonAsync(
            $"/api/tekmovanja/{tekmovanje}/sistem",
            new SistemZahteva("izlocanje")
        );

        Assert.AreEqual(HttpStatusCode.Forbidden, odgovor.StatusCode);
    }

    [TestMethod]
    public async Task Test_Http_PrihajajoceTekmeBrezPrijave_Vrne401()
    {
        await using var factory = UstvariAplikacijo(_pot);
        using var client = factory.CreateClient();

        var odgovor = await client.GetAsync("/api/ekipe/1/tekme");

        Assert.AreEqual(HttpStatusCode.Unauthorized, odgovor.StatusCode);
    }
}
