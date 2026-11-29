using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SportniDogodki.Tests;

[TestClass]
public class PonastavitevGeslaTest
{
    private const string Email = "ana@primer.si";
    private const string StaroGeslo = "staroGeslo123";
    private const string NovoGeslo = "novoGeslo456";
    private const string Pozabljeno = "/api/uporabniki/pozabljeno-geslo";
    private const string Ponastavitev = "/api/uporabniki/ponastavitev-gesla";
    private readonly NastavljivaUra _ura = new();
    private string _mapa = null!;
    private WebApplicationFactory<Program> _aplikacija = null!;
    private HttpClient _odjemalec = null!;
    private CancellationToken Ct => TestContext.CancellationToken;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Pripravi()
    {
        _mapa = Directory.CreateTempSubdirectory("ponastavitev_").FullName;
        _aplikacija = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["PonastavitevGesla:JavniUrl"] = "https://sport.primer.si/",
                    ["PonastavitevGesla:Posiljatelj"] = "racuni@primer.si"
                }));
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(new Baza($"Data Source={Path.Combine(_mapa, "test.db")};Pooling=False"));
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.AddSingleton<TimeProvider>(_ura);
                services.AddScoped(_ => UstvariSmtp());
            });
        });
        _odjemalec = _aplikacija.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
    }

    [TestCleanup]
    public async Task Pocisti()
    {
        _odjemalec.Dispose();
        await _aplikacija.DisposeAsync();
        Directory.Delete(_mapa, recursive: true);
    }

    [TestMethod]
    public async Task RegistriranUporabnikPrejmePovezavoInSePrijaviZNovoGeslom()
    {
        await RegistrirajAsync();
        var (povezava, zeton) = await ZahtevajPovezavoAsync();
        Assert.AreEqual("https://sport.primer.si" + Ponastavitev, povezava.GetLeftPart(UriPartial.Path));

        using var obrazec = await _odjemalec.GetAsync(povezava.PathAndQuery, Ct);
        Assert.AreEqual(HttpStatusCode.OK, obrazec.StatusCode);
        Assert.AreEqual("text/html", obrazec.Content.Headers.ContentType?.MediaType);
        StringAssert.Contains(await obrazec.Content.ReadAsStringAsync(Ct), "autocomplete=\"new-password\"");

        _ura.Zdaj = _ura.Zdaj.AddHours(24).AddSeconds(-1);
        using var ponastavitev = await PonastaviAsync(zeton, NovoGeslo);
        Assert.AreEqual(HttpStatusCode.OK, ponastavitev.StatusCode);

        using var ponovitev = await PonastaviAsync(zeton, StaroGeslo);
        Assert.AreEqual(HttpStatusCode.BadRequest, ponovitev.StatusCode);
        await PreveriPrijavoAsync(StaroGeslo, HttpStatusCode.Unauthorized);
        await PreveriPrijavoAsync(NovoGeslo, HttpStatusCode.Redirect);
    }

    [TestMethod]
    public async Task NeregistriranNaslovNePrejmeSporocilaInDobiEnakOdgovor()
    {
        await RegistrirajAsync();
        using var neznan = await _odjemalec.PostAsJsonAsync(Pozabljeno,
            new PozabljenoGesloZahteva("neznan@primer.si"), Ct);
        Assert.AreEqual(HttpStatusCode.OK, neznan.StatusCode);
        Assert.IsEmpty(Directory.GetFiles(_mapa, "*.eml"));

        using var znan = await _odjemalec.PostAsJsonAsync(Pozabljeno, new PozabljenoGesloZahteva(Email), Ct);
        Assert.AreEqual(neznan.StatusCode, znan.StatusCode);
        Assert.AreEqual(await neznan.Content.ReadAsStringAsync(Ct), await znan.Content.ReadAsStringAsync(Ct));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public async Task PovezavaPo24UrahNeDeluje(int dodatneSekunde)
    {
        await RegistrirajAsync();
        var (_, zeton) = await ZahtevajPovezavoAsync();
        _ura.Zdaj = _ura.Zdaj.AddHours(24).AddSeconds(dodatneSekunde);

        using var odgovor = await PonastaviAsync(zeton, NovoGeslo);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
        await PreveriPrijavoAsync(StaroGeslo, HttpStatusCode.Redirect);
    }

    [TestMethod]
    public async Task ManjkajociEmailJeZavrnjen()
    {
        using var odgovor = await _odjemalec.PostAsJsonAsync(Pozabljeno, new PozabljenoGesloZahteva(" "), Ct);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
        Assert.IsEmpty(Directory.GetFiles(_mapa, "*.eml"));
    }

    [TestMethod]
    [DataRow(null, NovoGeslo)]
    [DataRow("zeton", null)]
    [DataRow("zeton", "kratko")]
    [DataRow("neveljaven", NovoGeslo)]
    public async Task NeveljavniPodatkiSoZavrnjeni(string? zeton, string? geslo)
    {
        using var odgovor = await PonastaviAsync(zeton, geslo);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
    }

    [TestMethod]
    [DataRow(null, "racuni@primer.si", "JavniUrl")]
    [DataRow("https://sport.primer.si/", null, "Posiljatelj")]
    public async Task ManjkajocaNastavitevPosiljanjaSproziNapako(string? url, string? od, string nastavitev)
    {
        var konfiguracija = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["PonastavitevGesla:JavniUrl"] = url,
                ["PonastavitevGesla:Posiljatelj"] = od
            }).Build();
        using var smtp = UstvariSmtp();
        var posiljatelj = new PosiljateljPonastavitve(smtp, konfiguracija);

        var napaka = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => posiljatelj.PosljiAsync(Email, "zeton", Ct));
        StringAssert.Contains(napaka.Message, nastavitev);
    }

    private async Task RegistrirajAsync()
    {
        using var odgovor = await _odjemalec.PostAsJsonAsync("/api/uporabniki/registracija",
            new RegistracijaZahteva("Ana", "Novak", Email, StaroGeslo, StaroGeslo), Ct);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
    }

    private async Task<(Uri Povezava, string Zeton)> ZahtevajPovezavoAsync()
    {
        using var odgovor = await _odjemalec.PostAsJsonAsync(Pozabljeno,
            new PozabljenoGesloZahteva("  ANA@primer.si  "), Ct);
        Assert.AreEqual(HttpStatusCode.OK, odgovor.StatusCode);

        var sporocilo = await File.ReadAllTextAsync(Directory.GetFiles(_mapa, "*.eml").Single(), Ct);
        StringAssert.Contains(sporocilo, "To: " + Email);
        var vsebina = sporocilo.Replace("=\r\n", "").Replace("=3D", "=");
        var zadetek = Regex.Match(vsebina, @"https://[^\s]+#zeton=([A-F0-9]{64})");
        Assert.IsTrue(zadetek.Success, vsebina);
        return (new Uri(zadetek.Value), zadetek.Groups[1].Value);
    }

    private Task<HttpResponseMessage> PonastaviAsync(string? zeton, string? geslo) =>
        _odjemalec.PostAsJsonAsync(Ponastavitev, new PonastavitevGeslaZahteva(zeton, geslo), Ct);

    private async Task PreveriPrijavoAsync(string geslo, HttpStatusCode status)
    {
        using var odgovor = await _odjemalec.PostAsJsonAsync("/api/uporabniki/prijava",
            new PrijavaZahteva(Email, geslo), Ct);
        Assert.AreEqual(status, odgovor.StatusCode);
    }

    private SmtpClient UstvariSmtp() => new()
    {
        DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
        PickupDirectoryLocation = _mapa
    };

    private sealed class NastavljivaUra : TimeProvider
    {
        public DateTimeOffset Zdaj { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Zdaj;
    }
}
