using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SportniDogodki.Tests;

[TestClass]
public class DodajanjeIgralcevVEkipoTest
{
    private const string Vodja = "vodja@primer.si";
    private const string Igralec = "igralec@primer.si";
    private const string Geslo = "geslo1234";
    private const string Obvestila = "/api/uporabniki/obvestila";
    private string _mapa = null!;
    private Baza _baza = null!;
    private WebApplicationFactory<Program> _aplikacija = null!;
    private HttpClient _vodja = null!;
    private long _ekipaId;
    private CancellationToken Ct => TestContext.CancellationToken;
    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public async Task Pripravi()
    {
        _mapa = Directory.CreateTempSubdirectory("igralci_").FullName;
        _baza = new Baza($"Data Source={Path.Combine(_mapa, "test.db")};Pooling=False;Foreign Keys=True");
        _aplikacija = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(_baza);
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
            }));
        _vodja = UstvariOdjemalca();
        await RegistrirajInPrijaviAsync(_vodja, Vodja, jeVodja: true);
        using var odgovor = await _vodja.PostAsJsonAsync("/api/ekipe",
            new UstvarjanjeEkipeZahteva("Sokoli", "Košarka"), Ct);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
        _ekipaId = (await odgovor.Content.ReadFromJsonAsync<UstvarjanjeEkipeOdgovor>(Ct))!.Id;
    }

    [TestCleanup]
    public async Task Pocisti()
    {
        _vodja.Dispose();
        await _aplikacija.DisposeAsync();
        Directory.Delete(_mapa, recursive: true);
    }

    [TestMethod]
    public async Task VodjaDodaRegistriranegaIgralcaInIgralecPrejmeObvestilo()
    {
        using var igralec = UstvariOdjemalca();
        var id = await RegistrirajInPrijaviAsync(igralec, Igralec);
        Assert.IsEmpty(await PreberiObvestilaAsync(igralec));

        using var odgovor = await DodajAsync("  IGRALEC@primer.si  ");
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
        Assert.AreEqual(new ClanEkipeOdgovor(_ekipaId, id, Igralec),
            await odgovor.Content.ReadFromJsonAsync<ClanEkipeOdgovor>(Ct));

        var obvestilo = (await PreberiObvestilaAsync(igralec)).Single();
        Assert.AreEqual(_ekipaId, obvestilo.EkipaId);
        Assert.AreEqual("Sokoli", obvestilo.NazivEkipe);
        Assert.AreEqual("Dodani ste bili v ekipo Sokoli.", obvestilo.Sporocilo);
        Assert.IsTrue(DateTimeOffset.TryParse(obvestilo.DodanUtc, out _));
        Assert.IsEmpty(await PreberiObvestilaAsync(_vodja));
    }

    [TestMethod]
    public async Task NeobstojeciUporabnikVrne404()
    {
        using var odgovor = await DodajAsync("neznan@primer.si");
        Assert.AreEqual(HttpStatusCode.NotFound, odgovor.StatusCode);
        StringAssert.Contains(await odgovor.Content.ReadAsStringAsync(Ct), "Uporabnik");
    }

    [TestMethod]
    public async Task PodvojenoClanstvoJeZavrnjenoBrezDodatnegaObvestila()
    {
        using var igralec = UstvariOdjemalca();
        await RegistrirajInPrijaviAsync(igralec, Igralec);
        using var prvi = await DodajAsync(Igralec);
        using var drugi = await DodajAsync(Igralec);
        Assert.AreEqual(HttpStatusCode.Created, prvi.StatusCode);
        Assert.AreEqual(HttpStatusCode.Conflict, drugi.StatusCode);
        Assert.HasCount(1, await PreberiObvestilaAsync(igralec));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("napacen-naslov")]
    public async Task NeveljavnaEpostaVrne400(string? email)
    {
        using var odgovor = await DodajAsync(email);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
        var napake = await odgovor.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.IsNotNull(napake);
        Assert.IsTrue(napake.Errors.ContainsKey("email"));
    }

    [TestMethod]
    public async Task NeobstojecaEkipaVrne404()
    {
        using var odgovor = await DodajAsync(Igralec, ekipa: _ekipaId + 1);
        Assert.AreEqual(HttpStatusCode.NotFound, odgovor.StatusCode);
        StringAssert.Contains(await odgovor.Content.ReadAsStringAsync(Ct), "Ekipa");
    }

    [TestMethod]
    public async Task SamoAktivniVodjaTeEkipeLahkoDodaIgralca()
    {
        using var drugiVodja = UstvariOdjemalca();
        await RegistrirajInPrijaviAsync(drugiVodja, "drugi@primer.si", jeVodja: true);
        using var tujaEkipa = await DodajAsync(Igralec, drugiVodja);
        Assert.AreEqual(HttpStatusCode.Forbidden, tujaEkipa.StatusCode);

        using var igralec = UstvariOdjemalca();
        await RegistrirajInPrijaviAsync(igralec, Igralec);
        using var nedovoljenaVloga = await DodajAsync(Igralec, igralec);
        Assert.AreEqual(HttpStatusCode.Forbidden, nedovoljenaVloga.StatusCode);

        using var gost = UstvariOdjemalca();
        using var brezPrijave = await DodajAsync(Igralec, gost);
        using var zasebnaObvestila = await gost.GetAsync(Obvestila, Ct);
        Assert.AreEqual(HttpStatusCode.Unauthorized, brezPrijave.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, zasebnaObvestila.StatusCode);
        Assert.IsEmpty(await PreberiObvestilaAsync(igralec));
    }

    private HttpClient UstvariOdjemalca() =>
        _aplikacija.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private Task<HttpResponseMessage> DodajAsync(string? email, HttpClient? odjemalec = null, long? ekipa = null) =>
        (odjemalec ?? _vodja).PostAsJsonAsync($"/api/ekipe/{ekipa ?? _ekipaId}/igralci", new DodajanjeIgralcaZahteva(email), Ct);

    private async Task<ObvestiloOClanstvu[]> PreberiObvestilaAsync(HttpClient odjemalec) =>
        (await odjemalec.GetFromJsonAsync<ObvestiloOClanstvu[]>(Obvestila, Ct))!;

    private async Task<long> RegistrirajInPrijaviAsync(HttpClient odjemalec, string email, bool jeVodja = false)
    {
        using var registracija = await odjemalec.PostAsJsonAsync("/api/uporabniki/registracija",
            new RegistracijaZahteva("Janez", "Novak", email, Geslo, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Created, registracija.StatusCode);
        var id = (await registracija.Content.ReadFromJsonAsync<RegistracijaOdgovor>(Ct))!.Id;
        if (jeVodja)
        {
            await using var povezava = await _baza.OdpriAsync(Ct);
            await using var ukaz = povezava.CreateCommand();
            ukaz.CommandText = "UPDATE uporabnik SET vloga = 'vodja' WHERE id = @id;";
            ukaz.Parameters.AddWithValue("@id", id);
            await ukaz.ExecuteNonQueryAsync(Ct);
        }

        using var prijava = await odjemalec.PostAsJsonAsync("/api/uporabniki/prijava",
            new PrijavaZahteva(email, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Redirect, prijava.StatusCode);
        return id;
    }
}
