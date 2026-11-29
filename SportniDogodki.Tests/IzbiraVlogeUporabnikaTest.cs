using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SportniDogodki.Tests;

[TestClass]
public class IzbiraVlogeUporabnikaTest
{
    private const string Email = "ana@primer.si";
    private const string Geslo = "geslo1234";
    private const string Registracija = "/api/uporabniki/registracija";
    private string _mapa = null!;
    private Baza _baza = null!;
    private WebApplicationFactory<Program> _aplikacija = null!;
    private HttpClient _odjemalec = null!;
    private CancellationToken Ct => TestContext.CancellationToken;
    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Pripravi()
    {
        _mapa = Directory.CreateTempSubdirectory("vloge_").FullName;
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
    [DataRow(null, null)]
    [DataRow("tekmovalec", null)]
    [DataRow("  VODJA  ", "vodja")]
    [DataRow("organizator", "organizator")]
    public async Task RegistracijaShraniIzbiroInOhraniVlogoTekmovalca(string? izbira, string? zahtevanaVloga)
    {
        using var odgovor = izbira is null
            ? await _odjemalec.PostAsJsonAsync(Registracija,
                new { Ime = "Ana", Priimek = "Novak", Email, Geslo, PotrditevGesla = Geslo }, Ct)
            : await RegistrirajAsync(izbira);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
        var registracija = await odgovor.Content.ReadFromJsonAsync<RegistracijaOdgovor>(Ct);
        Assert.IsNotNull(registracija);
        Assert.AreEqual("tekmovalec", registracija.Vloga);
        Assert.AreEqual(zahtevanaVloga, registracija.ZahtevanaVloga);
        Assert.AreEqual("tekmovalec", await IzvediAsync("SELECT vloga FROM uporabnik;"));
        Assert.AreEqual(zahtevanaVloga, await IzvediAsync("""
            SELECT zahteva.vloga
            FROM zahteva_za_vlogo AS zahteva
            JOIN uporabnik ON uporabnik.id = zahteva.uporabnik_id;
            """));

        using var prijava = await _odjemalec.PostAsJsonAsync("/api/uporabniki/prijava",
            new PrijavaZahteva(Email, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Redirect, prijava.StatusCode);
        var profil = await _odjemalec.GetFromJsonAsync<TrenutniUporabnikOdgovor>("/api/uporabniki/trenutni", Ct);
        Assert.AreEqual("tekmovalec", profil?.Vloga);
        using var zascitenaPot = await _odjemalec.PostAsJsonAsync("/api/tekmovanja/1/prijave",
            new PrijavaEkipeZahteva(1), Ct);
        Assert.AreEqual(HttpStatusCode.Forbidden, zascitenaPot.StatusCode);
    }

    [TestMethod]
    [DataRow("skrbnik")]
    [DataRow(" ")]
    public async Task NeveljavnaVlogaZavrneRegistracijo(string izbira)
    {
        using var odgovor = await RegistrirajAsync(izbira);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
        var napake = await odgovor.Content.ReadFromJsonAsync<ValidationProblemDetails>(Ct);
        Assert.IsNotNull(napake);
        Assert.IsTrue(napake.Errors.ContainsKey("vloga"));
        Assert.AreEqual(0L, await IzvediAsync("SELECT COUNT(*) FROM uporabnik;"));
    }

    [TestMethod]
    public async Task NapakaPriShranjevanjuZahteveRazveljaviRegistracijo()
    {
        await IzvediAsync("DROP TABLE zahteva_za_vlogo;");
        using var odgovor = await RegistrirajAsync("vodja");
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, odgovor.StatusCode);
        Assert.AreEqual(0L, await IzvediAsync("SELECT COUNT(*) FROM uporabnik;"));

        await _baza.InicializirajAsync();
        using var ponovitev = await RegistrirajAsync("vodja");
        Assert.AreEqual(HttpStatusCode.Created, ponovitev.StatusCode);
    }

    [TestMethod]
    public async Task InicializacijaDodaTabeloInOhraniVlogoObstojecegaUporabnika()
    {
        await IzvediAsync("""
            DROP TABLE zahteva_za_vlogo;
            INSERT INTO uporabnik (ime, priimek, email, geslo, vloga)
            VALUES ('Miha', 'Novak', 'miha@primer.si', 'test', 'organizator');
            """);

        await _baza.InicializirajAsync();
        await _baza.InicializirajAsync();
        Assert.AreEqual("organizator", await IzvediAsync("SELECT vloga FROM uporabnik;"));
        Assert.AreEqual(0L, await IzvediAsync("SELECT COUNT(*) FROM zahteva_za_vlogo;"));
    }

    private Task<HttpResponseMessage> RegistrirajAsync(string vloga) =>
        _odjemalec.PostAsJsonAsync(Registracija, new RegistracijaZahteva("Ana", "Novak", Email, Geslo, Geslo, vloga), Ct);

    private async Task<object?> IzvediAsync(string sql)
    {
        await using var povezava = await _baza.OdpriAsync(Ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = sql;
        return await ukaz.ExecuteScalarAsync(Ct);
    }
}
