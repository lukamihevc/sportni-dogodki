using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SportniDogodki.Tests;

[TestClass]
public class OdstranjevanjeIgralcevVEkipoTest
{
    private const string VodjaEmail = "vodja@primer.si";
    private const string IgralecEmail = "igralec@primer.si";
    private const string Geslo = "geslo1234";
    private string _mapa = null!;
    private Baza _baza = null!;
    private WebApplicationFactory<Program> _aplikacija = null!;
    private HttpClient _vodja = null!;
    private long _vodjaId;
    private long _igralecId;
    private long _ekipaId;
    private string Stran => $"/ekipe/{_ekipaId}/igralci";
    private string Api => "/api" + Stran;
    private CancellationToken Ct => TestContext.CancellationToken;
    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public async Task Pripravi()
    {
        _mapa = Directory.CreateTempSubdirectory("odstranitev_igralca_").FullName;
        _baza = new Baza($"Data Source={Path.Combine(_mapa, "test.db")};Pooling=False;Foreign Keys=True");
        _aplikacija = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(_baza);
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
            }));
        _vodja = UstvariOdjemalca();
        _vodjaId = await RegistrirajAsync(_vodja, VodjaEmail);
        await NastaviVlogoAsync(_vodjaId, "vodja");
        await PrijaviAsync(_vodja, VodjaEmail);
        _igralecId = await RegistrirajAsync(_vodja, IgralecEmail, ime: "<Igralec>");
        using var ekipa = await _vodja.PostAsJsonAsync("/api/ekipe",
            new UstvarjanjeEkipeZahteva("Sokoli", "Košarka"), Ct);
        Assert.AreEqual(HttpStatusCode.Created, ekipa.StatusCode);
        _ekipaId = (await ekipa.Content.ReadFromJsonAsync<UstvarjanjeEkipeOdgovor>(Ct))!.Id;
        await DodajAsync(IgralecEmail);
    }

    [TestCleanup]
    public async Task Pocisti()
    {
        _vodja.Dispose();
        await _aplikacija.DisposeAsync();
        Directory.Delete(_mapa, recursive: true);
    }

    [TestMethod]
    public async Task VodjaPoPotrditviOdstraniObstojecegaClana()
    {
        using var odgovor = await _vodja.DeleteAsync($"{Api}/{_igralecId}?potrjeno=true", Ct);
        Assert.AreEqual(HttpStatusCode.NoContent, odgovor.StatusCode);
        Assert.AreEqual(0L, await SteviloClanstvAsync(_igralecId));
        Assert.DoesNotContain(IgralecEmail, await _vodja.GetStringAsync(Stran, Ct));

        using var ponovitev = await _vodja.DeleteAsync($"{Api}/{_igralecId}?potrjeno=true", Ct);
        Assert.AreEqual(HttpStatusCode.NotFound, ponovitev.StatusCode);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("?potrjeno=false")]
    public async Task StranZahtevaPotrditevInApiBrezNjeOhraniClanstvo(string potrditev)
    {
        var stran = await _vodja.GetStringAsync(Stran, Ct);
        StringAssert.Contains(stran, $"data-odstrani=\"{_igralecId}\"");
        StringAssert.Contains(stran, "&lt;Igralec&gt;");
        Assert.DoesNotContain("<Igralec>", stran);
        StringAssert.Contains(stran, "if (!window.confirm('Ali želite odstraniti tega igralca iz ekipe?')) return;");
        StringAssert.Contains(stran, "?potrjeno=true");

        using var odgovor = await _vodja.DeleteAsync($"{Api}/{_igralecId}{potrditev}", Ct);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
        Assert.AreEqual(1L, await SteviloClanstvAsync(_igralecId));
    }

    [TestMethod]
    public async Task EdiniVodjaSeNeMoreOdstranitiTudiCeJeVZasedbi()
    {
        await DodajAsync(VodjaEmail);
        using var odgovor = await _vodja.DeleteAsync($"{Api}/{_vodjaId}?potrjeno=true", Ct);
        Assert.AreEqual(HttpStatusCode.Conflict, odgovor.StatusCode);
        Assert.AreEqual(1L, await SteviloClanstvAsync(_vodjaId));
        Assert.DoesNotContain($"data-odstrani=\"{_vodjaId}\"", await _vodja.GetStringAsync(Stran, Ct));
    }

    [TestMethod]
    public async Task DrugiVodjaGostInVodjaZOdvzetoVlogoNimajoDostopa()
    {
        using var gost = UstvariOdjemalca();
        using var brezPrijave = await gost.DeleteAsync($"{Api}/{_igralecId}?potrjeno=true", Ct);
        Assert.AreEqual(HttpStatusCode.Unauthorized, brezPrijave.StatusCode);

        const string drugiEmail = "drugi@primer.si";
        using var drugi = UstvariOdjemalca();
        await NastaviVlogoAsync(await RegistrirajAsync(drugi, drugiEmail), "vodja");
        await PrijaviAsync(drugi, drugiEmail);
        using var tujaEkipa = await drugi.DeleteAsync($"{Api}/{_igralecId}?potrjeno=true", Ct);
        using var tujaStran = await drugi.GetAsync(Stran, Ct);
        Assert.AreEqual(HttpStatusCode.Forbidden, tujaEkipa.StatusCode);
        Assert.AreEqual(HttpStatusCode.Forbidden, tujaStran.StatusCode);

        await NastaviVlogoAsync(_vodjaId, "tekmovalec");
        using var odvzetaVloga = await _vodja.DeleteAsync($"{Api}/{_igralecId}?potrjeno=true", Ct);
        Assert.AreEqual(HttpStatusCode.Forbidden, odvzetaVloga.StatusCode);
        Assert.AreEqual(1L, await SteviloClanstvAsync(_igralecId));
    }

    [TestMethod]
    public async Task NeobstojecaEkipaVrne404()
    {
        using var odgovor = await _vodja.DeleteAsync($"/api/ekipe/{_ekipaId + 1}/igralci/{_igralecId}?potrjeno=true", Ct);
        Assert.AreEqual(HttpStatusCode.NotFound, odgovor.StatusCode);
        Assert.AreEqual(1L, await SteviloClanstvAsync(_igralecId));
    }

    private HttpClient UstvariOdjemalca() =>
        _aplikacija.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private async Task DodajAsync(string email)
    {
        using var odgovor = await _vodja.PostAsJsonAsync(Api, new DodajanjeIgralcaZahteva(email), Ct);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
    }

    private async Task<long> RegistrirajAsync(HttpClient odjemalec, string email, string ime = "Janez")
    {
        using var odgovor = await odjemalec.PostAsJsonAsync("/api/uporabniki/registracija",
            new RegistracijaZahteva(ime, "Novak", email, Geslo, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
        return (await odgovor.Content.ReadFromJsonAsync<RegistracijaOdgovor>(Ct))!.Id;
    }

    private async Task PrijaviAsync(HttpClient odjemalec, string email)
    {
        using var odgovor = await odjemalec.PostAsJsonAsync("/api/uporabniki/prijava", new PrijavaZahteva(email, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Redirect, odgovor.StatusCode);
    }

    private async Task NastaviVlogoAsync(long id, string vloga)
    {
        await using var povezava = await _baza.OdpriAsync(Ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = "UPDATE uporabnik SET vloga = @vloga WHERE id = @id;";
        ukaz.Parameters.AddWithValue("@vloga", vloga);
        ukaz.Parameters.AddWithValue("@id", id);
        await ukaz.ExecuteNonQueryAsync(Ct);
    }

    private async Task<long> SteviloClanstvAsync(long id)
    {
        await using var povezava = await _baza.OdpriAsync(Ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = "SELECT COUNT(*) FROM igralec_ekipe WHERE ekipa_id = @ekipa AND uporabnik_id = @id;";
        ukaz.Parameters.AddWithValue("@ekipa", _ekipaId);
        ukaz.Parameters.AddWithValue("@id", id);
        return (long)(await ukaz.ExecuteScalarAsync(Ct))!;
    }
}
