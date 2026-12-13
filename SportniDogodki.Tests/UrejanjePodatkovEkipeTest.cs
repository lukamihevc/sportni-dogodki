using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SportniDogodki.Tests;

[TestClass]
public class UrejanjePodatkovEkipeTest
{
    private const string Pot = "/api/ekipe";
    private const string Email = "ana@primer.si";
    private const string Geslo = "geslo1234";
    private const string Logotip = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jf2sAAAAASUVORK5CYII=";
    private string _mapa = null!;
    private Baza _baza = null!;
    private WebApplicationFactory<Program> _aplikacija = null!;
    private HttpClient _odjemalec = null!;
    private CancellationToken Ct => TestContext.CancellationToken;
    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Pripravi()
    {
        _mapa = Directory.CreateTempSubdirectory("urejanje_ekipe_").FullName;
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
    public async Task VodjaSpremeniNazivSportInLogotip()
    {
        var vodjaId = await PrijaviAsync();
        var ekipa = await UstvariAsync("Sokoli");
        using var odgovor = await UrediAsync(ekipa.Id, "  Orli  ", "  Odbojka ", Logotip);
        Assert.AreEqual(HttpStatusCode.NoContent, odgovor.StatusCode);
        Assert.AreEqual(
            new UstvarjanjeEkipeOdgovor(ekipa.Id, "Orli", "Odbojka", Logotip, vodjaId),
            await PreberiAsync(ekipa.Id));

        using var samoNaziv = await UrediAsync(ekipa.Id, "ORLI");
        Assert.AreEqual(HttpStatusCode.NoContent, samoNaziv.StatusCode);
        Assert.AreEqual(
            new UstvarjanjeEkipeOdgovor(ekipa.Id, "ORLI", "Odbojka", Logotip, vodjaId),
            await PreberiAsync(ekipa.Id));
    }

    [TestMethod]
    public async Task DrugiVodjaInTekmovalecNeMoretaUrejatiEkipe()
    {
        await PrijaviAsync();
        var ekipa = await UstvariAsync("Sokoli");
        using var brezSeje = _aplikacija.CreateClient();
        using var neprijavljen = await UrediAsync(ekipa.Id, "Orli", odjemalec: brezSeje);
        Assert.AreEqual(HttpStatusCode.Unauthorized, neprijavljen.StatusCode);

        await PrijaviAsync("miha@primer.si");
        using var tujVodja = await UrediAsync(ekipa.Id, "Orli");
        Assert.AreEqual(HttpStatusCode.Forbidden, tujVodja.StatusCode);

        await PrijaviAsync("eva@primer.si", "tekmovalec");
        using var tekmovalec = await UrediAsync(ekipa.Id, "Orli");
        Assert.AreEqual(HttpStatusCode.Forbidden, tekmovalec.StatusCode);
        Assert.AreEqual(ekipa, await PreberiAsync(ekipa.Id));
    }

    [TestMethod]
    public async Task OdvzetaVlogaVodjiPrepreciUrejanje()
    {
        var id = await PrijaviAsync();
        var ekipa = await UstvariAsync("Sokoli");
        await NastaviVlogoAsync(id, "tekmovalec");
        using var odgovor = await UrediAsync(ekipa.Id, "Orli");
        Assert.AreEqual(HttpStatusCode.Forbidden, odgovor.StatusCode);
        Assert.AreEqual(ekipa, await PreberiAsync(ekipa.Id));
    }

    [TestMethod]
    [DataRow(null, null, null, "naziv")]
    [DataRow(" ", null, null, "naziv")]
    [DataRow("Orli", "", null, "sport")]
    [DataRow("Orli", null, "neveljavna slika", "logotip")]
    public async Task NeveljavniPodatkiSeZavrnejo(string? naziv, string? sport, string? logotip, string polje)
    {
        await PrijaviAsync();
        var ekipa = await UstvariAsync("Sokoli");
        using var odgovor = await UrediAsync(ekipa.Id, naziv, sport, logotip);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
        var napake = await odgovor.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.IsNotNull(napake);
        Assert.IsTrue(napake.Errors.ContainsKey(polje));
        Assert.AreEqual(ekipa, await PreberiAsync(ekipa.Id));
    }

    [TestMethod]
    public async Task PodvojenNazivDrugeEkipeSeZavrne()
    {
        await PrijaviAsync();
        var ekipa = await UstvariAsync("Sokoli");
        var druga = await UstvariAsync("Športni orli");
        using var odgovor = await UrediAsync(ekipa.Id, " športni ORLI ", logotip: Logotip);
        Assert.AreEqual(HttpStatusCode.Conflict, odgovor.StatusCode);
        Assert.AreEqual(ekipa, await PreberiAsync(ekipa.Id));
        Assert.AreEqual(druga, await PreberiAsync(druga.Id));
    }

    [TestMethod]
    public async Task NeobstojecaEkipaVrne404()
    {
        await PrijaviAsync();
        using var odgovor = await UrediAsync(999, "Orli");
        Assert.AreEqual(HttpStatusCode.NotFound, odgovor.StatusCode);
    }

    private async Task<long> PrijaviAsync(string email = Email, string vloga = "vodja")
    {
        using var registracija = await _odjemalec.PostAsJsonAsync("/api/uporabniki/registracija",
            new RegistracijaZahteva("Ana", "Novak", email, Geslo, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Created, registracija.StatusCode);
        var uporabnik = await registracija.Content.ReadFromJsonAsync<RegistracijaOdgovor>(Ct);
        Assert.IsNotNull(uporabnik);
        await NastaviVlogoAsync(uporabnik.Id, vloga);
        using var odgovor = await _odjemalec.PostAsJsonAsync("/api/uporabniki/prijava",
            new PrijavaZahteva(email, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Redirect, odgovor.StatusCode);
        return uporabnik.Id;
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

    private async Task<UstvarjanjeEkipeOdgovor> UstvariAsync(string naziv)
    {
        using var odgovor = await _odjemalec.PostAsJsonAsync(Pot, new UstvarjanjeEkipeZahteva(naziv, "Košarka"), Ct);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
        return (await odgovor.Content.ReadFromJsonAsync<UstvarjanjeEkipeOdgovor>(Ct))!;
    }

    private async Task<UstvarjanjeEkipeOdgovor> PreberiAsync(long id)
    {
        await using var povezava = await _baza.OdpriAsync(Ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = "SELECT naziv, sport, logotip, vodja_id FROM ekipa WHERE id = @id;";
        ukaz.Parameters.AddWithValue("@id", id);
        await using var vrstica = await ukaz.ExecuteReaderAsync(Ct);
        Assert.IsTrue(await vrstica.ReadAsync(Ct));
        return new UstvarjanjeEkipeOdgovor(id, vrstica.GetString(0), vrstica.GetString(1),
            vrstica.IsDBNull(2) ? null : vrstica.GetString(2), vrstica.GetInt64(3));
    }

    private Task<HttpResponseMessage> UrediAsync(long id, string? naziv, string? sport = null,
        string? logotip = null, HttpClient? odjemalec = null) =>
        (odjemalec ?? _odjemalec).PutAsJsonAsync($"{Pot}/{id}", new UrejanjePodatkovEkipeZahteva(naziv, sport, logotip), Ct);
}
