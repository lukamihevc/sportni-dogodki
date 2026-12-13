using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SportniDogodki.Tests;

[TestClass]
public class PregledClanovEkipeTest
{
    private const string VodjaEmail = "vodja@primer.si";
    private const string Geslo = "geslo1234";
    private string _mapa = null!;
    private Baza _baza = null!;
    private WebApplicationFactory<Program> _aplikacija = null!;
    private HttpClient _vodja = null!;
    private long _vodjaId;
    private long _ekipaId;
    private string Pot => $"/api/ekipe/{_ekipaId}/igralci";
    private CancellationToken Ct => TestContext.CancellationToken;
    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public async Task Pripravi()
    {
        _mapa = Directory.CreateTempSubdirectory("pregled_clanov_").FullName;
        _baza = new Baza($"Data Source={Path.Combine(_mapa, "test.db")};Pooling=False;Foreign Keys=True");
        _aplikacija = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(_baza);
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
            }));
        _vodja = UstvariOdjemalca();
        _vodjaId = await RegistrirajAsync(_vodja, "Ana", "Novak", VodjaEmail);
        await NastaviVlogoVodjeAsync(_vodjaId);
        await PrijaviAsync(_vodja, VodjaEmail);

        using var ekipa = await _vodja.PostAsJsonAsync("/api/ekipe",
            new UstvarjanjeEkipeZahteva("Sokoli", "Košarka"), Ct);
        Assert.AreEqual(HttpStatusCode.Created, ekipa.StatusCode);
        _ekipaId = (await ekipa.Content.ReadFromJsonAsync<UstvarjanjeEkipeOdgovor>(Ct))!.Id;
    }

    [TestCleanup]
    public async Task Pocisti()
    {
        _vodja.Dispose();
        await _aplikacija.DisposeAsync();
        Directory.Delete(_mapa, recursive: true);
    }

    [TestMethod]
    public async Task TekmovalecVidiImenaInVlogeVsehClanovInOznakoVodje()
    {
        using var tekmovalec = UstvariOdjemalca();
        const string email = "bor@primer.si";
        const string drugiEmail = "eva@primer.si";
        var tekmovalecId = await RegistrirajAsync(tekmovalec, "Bor", "Kovač", email);
        var drugiId = await RegistrirajAsync(_vodja, "Eva", "Zupan", drugiEmail);
        await NastaviVlogoVodjeAsync(drugiId);
        await DodajAsync(email);
        await DodajAsync(drugiEmail);
        await DodajAsync(VodjaEmail);
        await PrijaviAsync(tekmovalec, email);

        var clani = await PreberiAsync(tekmovalec);
        CollectionAssert.AreEqual(new[]
        {
            new ClanEkipeZaPregled(_vodjaId, "Ana", "Novak", "vodja", true),
            new ClanEkipeZaPregled(tekmovalecId, "Bor", "Kovač", "tekmovalec", false),
            new ClanEkipeZaPregled(drugiId, "Eva", "Zupan", "vodja", false)
        }, clani);
    }

    [TestMethod]
    public async Task EkipaBrezIgralcevPrikazeVodjo()
    {
        var clani = await PreberiAsync(_vodja);
        Assert.AreEqual(new ClanEkipeZaPregled(_vodjaId, "Ana", "Novak", "vodja", true), clani.Single());
    }

    [TestMethod]
    public async Task BrezClanstvaAliPrijaveSeznamNiDostopen()
    {
        using var odjemalec = UstvariOdjemalca();
        using var brezPrijave = await odjemalec.GetAsync(Pot, Ct);
        Assert.AreEqual(HttpStatusCode.Unauthorized, brezPrijave.StatusCode);

        const string email = "bor@primer.si";
        await RegistrirajAsync(odjemalec, "Bor", "Kovač", email);
        await PrijaviAsync(odjemalec, email);
        using var tujaEkipa = await odjemalec.GetAsync(Pot, Ct);
        Assert.AreEqual(HttpStatusCode.NotFound, tujaEkipa.StatusCode);

        using var niEkipe = await _vodja.GetAsync($"/api/ekipe/{_ekipaId + 1}/igralci", Ct);
        Assert.AreEqual(HttpStatusCode.NotFound, niEkipe.StatusCode);
    }

    private HttpClient UstvariOdjemalca() =>
        _aplikacija.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private async Task<ClanEkipeZaPregled[]> PreberiAsync(HttpClient odjemalec) =>
        (await odjemalec.GetFromJsonAsync<ClanEkipeZaPregled[]>(Pot, Ct))!;

    private async Task DodajAsync(string email)
    {
        using var odgovor = await _vodja.PostAsJsonAsync(Pot, new DodajanjeIgralcaZahteva(email), Ct);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
    }

    private async Task<long> RegistrirajAsync(HttpClient odjemalec, string ime, string priimek, string email)
    {
        using var odgovor = await odjemalec.PostAsJsonAsync("/api/uporabniki/registracija",
            new RegistracijaZahteva(ime, priimek, email, Geslo, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
        return (await odgovor.Content.ReadFromJsonAsync<RegistracijaOdgovor>(Ct))!.Id;
    }

    private async Task PrijaviAsync(HttpClient odjemalec, string email)
    {
        using var odgovor = await odjemalec.PostAsJsonAsync("/api/uporabniki/prijava",
            new PrijavaZahteva(email, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Redirect, odgovor.StatusCode);
    }

    private async Task NastaviVlogoVodjeAsync(long id)
    {
        await using var povezava = await _baza.OdpriAsync(Ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = "UPDATE uporabnik SET vloga = 'vodja' WHERE id = @id;";
        ukaz.Parameters.AddWithValue("@id", id);
        await ukaz.ExecuteNonQueryAsync(Ct);
    }
}
