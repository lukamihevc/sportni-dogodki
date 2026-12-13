using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SportniDogodki.Tests;

[TestClass]
public class UstvarjanjeEkipeTest
{
    private const string Pot = "/api/ekipe";
    private const string Geslo = "geslo1234";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jf2sAAAAASUVORK5CYII=";
    private const int PetMb = 5 * 1024 * 1024;
    private string _mapa = null!;
    private Baza _baza = null!;
    private WebApplicationFactory<Program> _aplikacija = null!;
    private HttpClient _odjemalec = null!;
    private CancellationToken Ct => TestContext.CancellationToken;
    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Pripravi()
    {
        _mapa = Directory.CreateTempSubdirectory("ekipa_").FullName;
        _baza = new Baza($"Data Source={Path.Combine(_mapa, "test.db")};Pooling=False;Foreign Keys=True");
        _aplikacija = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(_baza);
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
            }));
        _odjemalec = _aplikacija.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    [TestCleanup]
    public async Task Pocisti()
    {
        _odjemalec.Dispose();
        await _aplikacija.DisposeAsync();
        Directory.Delete(_mapa, recursive: true);
    }

    [TestMethod]
    public async Task VodjaUstvariEkipoZLogotipomInJoPrijaviNaTekmovanje()
    {
        var vodja = await PrijaviAsync();
        const string logotip = "data:image/png;base64," + Png;
        using var odgovor = await UstvariAsync(" Športni sokoli ", " Košarka ", logotip);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
        var ekipa = await odgovor.Content.ReadFromJsonAsync<UstvarjanjeEkipeOdgovor>(Ct);
        Assert.IsNotNull(ekipa);
        Assert.AreEqual("Športni sokoli", ekipa.Naziv);
        Assert.AreEqual("Košarka", ekipa.Sport);
        Assert.AreEqual(logotip, ekipa.Logotip);
        Assert.AreEqual(vodja, ekipa.VodjaId);
        Assert.AreEqual(vodja, await IzvediAsync("SELECT vodja_id FROM ekipa;"));
        Assert.AreEqual("Košarka", await IzvediAsync("SELECT sport FROM ekipa;"));
        Assert.AreEqual(logotip, await IzvediAsync("SELECT logotip FROM ekipa;"));

        await IzvediAsync("INSERT INTO tekmovanje (id, naziv, max_ekip, rok_prijav, datum_zacetka, organizator_id) VALUES (1, 'Pokal', 8, '2999-01-01T00:00:00Z', '2999-02-01T00:00:00Z', (SELECT MIN(id) FROM uporabnik));");
        using var prijava = await _odjemalec.PostAsJsonAsync("/api/tekmovanja/1/prijave", new PrijavaEkipeZahteva(ekipa.Id), Ct);
        Assert.AreEqual(HttpStatusCode.Created, prijava.StatusCode);
    }

    [TestMethod]
    public async Task ZavrnePodvojenNazivTudiPriDrugemVodji()
    {
        var prviVodja = await PrijaviAsync();
        using var prvi = await UstvariAsync("Športni sokoli", "Košarka");
        Assert.AreEqual(HttpStatusCode.Created, prvi.StatusCode);
        await PrijaviAsync(email: "miha@primer.si");
        using var drugi = await UstvariAsync("  športni SOKOLI ", "Odbojka");
        Assert.AreEqual(HttpStatusCode.Conflict, drugi.StatusCode);
        Assert.AreEqual(1L, await IzvediAsync("SELECT COUNT(*) FROM ekipa;"));
        Assert.AreEqual(prviVodja, await IzvediAsync("SELECT vodja_id FROM ekipa;"));
    }

    [TestMethod]
    [DataRow(null, "Košarka", "naziv")]
    [DataRow("  ", "Košarka", "naziv")]
    [DataRow("Sokoli", null, "sport")]
    [DataRow("Sokoli", "", "sport")]
    public async Task ZavrneManjkajoceObveznoPolje(string? naziv, string? sport, string polje)
    {
        await PrijaviAsync();
        using var odgovor = await UstvariAsync(naziv, sport);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
        var podrobnosti = await odgovor.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.IsTrue(podrobnosti?.Errors.ContainsKey(polje) == true);
        Assert.AreEqual(0L, await IzvediAsync("SELECT COUNT(*) FROM ekipa;"));
    }

    [TestMethod]
    [DataRow("navadno besedilo")]
    [DataRow("data:image/gif;base64,R0lG")]
    [DataRow("data:image/jpeg;base64,???=")]
    [DataRow("data:image/png;base64,AQID")]
    public async Task ZavrneNeveljavenLogotip(string logotip)
    {
        await PrijaviAsync();
        using var odgovor = await UstvariAsync("Sokoli", "Košarka", logotip);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
        var podrobnosti = await odgovor.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.IsTrue(podrobnosti?.Errors.ContainsKey("logotip") == true);
    }

    [TestMethod]
    [DataRow(PetMb + 1)]
    [DataRow(PetMb + 2)]
    public async Task ZavrnePrevelikLogotip(int velikost)
    {
        await PrijaviAsync();
        var slika = new byte[velikost];
        Convert.FromBase64String(Png).CopyTo(slika, 0);
        using var odgovor = await UstvariAsync("Sokoli", "Košarka", "data:image/png;base64," + Convert.ToBase64String(slika));
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
    }

    [TestMethod]
    public async Task SamoAktivniVodjaLahkoUstvariEkipo()
    {
        using var neprijavljen = await UstvariAsync("Sokoli", "Košarka");
        Assert.AreEqual(HttpStatusCode.Unauthorized, neprijavljen.StatusCode);

        await PrijaviAsync("tekmovalec");
        using var tekmovalec = await UstvariAsync("Sokoli", "Košarka");
        Assert.AreEqual(HttpStatusCode.Forbidden, tekmovalec.StatusCode);

        await PrijaviAsync(email: "miha@primer.si");
        await IzvediAsync("UPDATE uporabnik SET vloga = 'tekmovalec' WHERE email = 'miha@primer.si';");
        using var nekdanjiVodja = await UstvariAsync("Sokoli", "Košarka");
        Assert.AreEqual(HttpStatusCode.Forbidden, nekdanjiVodja.StatusCode);
        Assert.AreEqual(0L, await IzvediAsync("SELECT COUNT(*) FROM ekipa;"));
    }

    [TestMethod]
    public async Task PonovnaInicializacijaOhraniObstojecoEkipo()
    {
        var vodja = await PrijaviAsync();
        await IzvediAsync($"INSERT INTO ekipa (naziv, vodja_id) VALUES ('Sokoli', {vodja});");
        await _baza.InicializirajAsync();
        Assert.AreEqual("Sokoli", await IzvediAsync("SELECT naziv FROM ekipa;"));
        Assert.AreEqual(vodja, await IzvediAsync("SELECT vodja_id FROM ekipa;"));
        using var odgovor = await UstvariAsync("SOKOLI", "Košarka");
        Assert.AreEqual(HttpStatusCode.Conflict, odgovor.StatusCode);
    }

    private async Task<long> PrijaviAsync(string vloga = "vodja", string email = "ana@primer.si")
    {
        using var registracija = await _odjemalec.PostAsJsonAsync("/api/uporabniki/registracija",
            new RegistracijaZahteva("Ana", "Novak", email, Geslo, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Created, registracija.StatusCode);
        var odg = await registracija.Content.ReadFromJsonAsync<RegistracijaOdgovor>(Ct);
        Assert.IsNotNull(odg);
        await IzvediAsync($"UPDATE uporabnik SET vloga = '{vloga}' WHERE id = {odg.Id};");
        using var prijava = await _odjemalec.PostAsJsonAsync("/api/uporabniki/prijava", new PrijavaZahteva(email, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Redirect, prijava.StatusCode);
        return odg.Id;
    }

    private Task<HttpResponseMessage> UstvariAsync(string? naziv, string? sport, string? logotip = null) =>
        _odjemalec.PostAsJsonAsync(Pot, new UstvarjanjeEkipeZahteva(naziv, sport, logotip), Ct);

    private async Task<object?> IzvediAsync(string sql)
    {
        await using var povezava = await _baza.OdpriAsync(Ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = sql;
        return await ukaz.ExecuteScalarAsync(Ct);
    }
}
