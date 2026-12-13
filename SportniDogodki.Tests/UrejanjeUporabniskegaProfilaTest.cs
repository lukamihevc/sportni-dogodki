using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SportniDogodki.Tests;

[TestClass]
public class UrejanjeUporabniskegaProfilaTest
{
    private const string Pot = "/api/uporabniki/profil";
    private const string Email = "ana@primer.si";
    private const string Geslo = "geslo1234";
    private const int PetMb = 5 * 1024 * 1024;
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jf2sAAAAASUVORK5CYII=");
    private static readonly byte[] Jpg = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4R"
        + "DgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQU"
        + "FBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAABAAEDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAA"
        + "AAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAk"
        + "M2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKT"
        + "lJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QA"
        + "HwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdh"
        + "cRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2h"
        + "panN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4u"
        + "Pk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD8qqKKKAP/2Q==");
    private string _mapa = null!;
    private Baza _baza = null!;
    private WebApplicationFactory<Program> _aplikacija = null!;
    private HttpClient _odjemalec = null!;
    private CancellationToken Ct => TestContext.CancellationToken;
    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Pripravi()
    {
        _mapa = Directory.CreateTempSubdirectory("profil_").FullName;
        _baza = new Baza($"Data Source={Path.Combine(_mapa, "profil.db")};Pooling=False");
        _aplikacija = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(_baza);
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
            }));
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
    public async Task SpremeniImePriimekInEmailLastnegaProfila()
    {
        await PrijaviAsync();
        const string noviEmail = "ana.kovac@primer.si";
        using var obrazec = Obrazec(ime: "  Anja ", priimek: " Kovač ", email: " ANA.KOVAC@PRIMER.SI ");
        using var odgovor = await _odjemalec.PutAsync(Pot, obrazec, Ct);
        Assert.AreEqual(HttpStatusCode.NoContent, odgovor.StatusCode);

        var profil = await PreberiAsync("/api/uporabniki/trenutni");
        Assert.AreEqual("Anja", profil.Ime);
        Assert.AreEqual("Kovač", profil.Priimek);
        Assert.AreEqual(noviEmail, profil.Email);
        Assert.IsNull(profil.Slika);
        using var prijava = await _odjemalec.PostAsJsonAsync("/api/uporabniki/prijava",
            new PrijavaZahteva(noviEmail, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Redirect, prijava.StatusCode);
    }

    [TestMethod]
    public async Task OdstraniLastnoProfilnoSliko()
    {
        await PrijaviAsync();
        using var obrazec = Obrazec(slika: Png);
        using var nalaganje = await _odjemalec.PutAsync(Pot, obrazec, Ct);
        Assert.AreEqual(HttpStatusCode.NoContent, nalaganje.StatusCode);
        Assert.IsNotNull((await PreberiAsync()).Slika);

        using var izbris = await _odjemalec.DeleteAsync(Pot + "/slika", Ct);
        Assert.AreEqual(HttpStatusCode.NoContent, izbris.StatusCode);
        Assert.IsNull((await PreberiAsync()).Slika);
    }

    [TestMethod]
    [DataRow("profil.png", "image/png")]
    [DataRow("profil.JPG", "image/jpeg")]
    [DataRow("profil.jpeg", "image/jpeg")]
    public async Task SprejmeSlikoInJoOhraniPriNaslednjemUrejanju(string ime, string tip)
    {
        await PrijaviAsync();
        var slika = tip == "image/png" ? Png : Jpg;
        using var obrazec = Obrazec(slika: slika, imeDatoteke: ime);
        using var nalozitev = await _odjemalec.PutAsync(Pot, obrazec, Ct);
        Assert.AreEqual(HttpStatusCode.NoContent, nalozitev.StatusCode);
        var pricakovanaSlika = $"data:{tip};base64,{Convert.ToBase64String(slika)}";
        Assert.AreEqual(pricakovanaSlika, (await PreberiAsync()).Slika);

        using var brezSlike = Obrazec(ime: "Anja");
        using var posodobitev = await _odjemalec.PutAsync(Pot, brezSlike, Ct);
        Assert.AreEqual(HttpStatusCode.NoContent, posodobitev.StatusCode);
        Assert.AreEqual(pricakovanaSlika, (await PreberiAsync()).Slika);
    }

    [TestMethod]
    [DataRow(PetMb, HttpStatusCode.NoContent)]
    [DataRow(PetMb + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task PreveriMejoVelikostiSlike(int velikost, HttpStatusCode pricakovano)
    {
        await PrijaviAsync();
        var slika = new byte[velikost];
        Png.CopyTo(slika, 0);
        using var obrazec = Obrazec(ime: "Anja", slika: slika);
        using var odgovor = await _odjemalec.PutAsync(Pot, obrazec, Ct);
        Assert.AreEqual(pricakovano, odgovor.StatusCode);
        if (velikost > PetMb)
            Assert.AreEqual("Ana", (await PreberiAsync()).Ime);
    }

    [TestMethod]
    [DataRow(" ", "Novak", Email, "ime")]
    [DataRow("Ana", "", Email, "priimek")]
    [DataRow("Ana", "Novak", "", "email")]
    public async Task ZavrnePraznoObveznoPolje(string ime, string priimek, string email, string polje)
    {
        await PrijaviAsync();
        using var obrazec = Obrazec(ime, priimek, email);
        using var odgovor = await _odjemalec.PutAsync(Pot, obrazec, Ct);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
        StringAssert.Contains(await odgovor.Content.ReadAsStringAsync(Ct), $"\"{polje}\"");
    }

    [TestMethod]
    [DataRow("profil.png")]
    [DataRow("profil.jpg")]
    [DataRow("profil.gif")]
    public async Task ZavrneNapacnoVrstoDatoteke(string ime)
    {
        await PrijaviAsync();
        using var laznaSlika = Obrazec(slika: [1, 2, 3], imeDatoteke: ime);
        using var odgovor = await _odjemalec.PutAsync(Pot, laznaSlika, Ct);
        Assert.AreEqual(HttpStatusCode.BadRequest, odgovor.StatusCode);
    }

    [TestMethod]
    public async Task ZavrneNapacnoPoljeAliVecDatotek()
    {
        await PrijaviAsync();
        using var napacnoPolje = Obrazec();
        napacnoPolje.Add(new ByteArrayContent(Png), "drugoPolje", "profil.png");
        using var napacno = await _odjemalec.PutAsync(Pot, napacnoPolje, Ct);
        Assert.AreEqual(HttpStatusCode.BadRequest, napacno.StatusCode);

        using var vecDatotek = Obrazec(slika: Png);
        vecDatotek.Add(new ByteArrayContent(Png), "slika", "druga.png");
        using var podvojeno = await _odjemalec.PutAsync(Pot, vecDatotek, Ct);
        Assert.AreEqual(HttpStatusCode.BadRequest, podvojeno.StatusCode);
    }

    [TestMethod]
    public async Task ZavrneNapacnoVrstoZahteveInPoskodovanObrazec()
    {
        await PrijaviAsync();
        using var navadnaVsebina = new StringContent("{}", Encoding.UTF8, "application/json");
        using var napacnaVrsta = await _odjemalec.PutAsync(Pot, navadnaVsebina, Ct);
        Assert.AreEqual(HttpStatusCode.UnsupportedMediaType, napacnaVrsta.StatusCode);

        using var poskodovanaVsebina = new StringContent("manjka meja obrazca", Encoding.UTF8, "multipart/form-data");
        using var poskodovanObrazec = await _odjemalec.PutAsync(Pot, poskodovanaVsebina, Ct);
        Assert.AreEqual(HttpStatusCode.BadRequest, poskodovanObrazec.StatusCode);
        StringAssert.Contains(await poskodovanObrazec.Content.ReadAsStringAsync(Ct), "Neveljaven obrazec");
    }

    [TestMethod]
    public async Task ZavrneEmailDrugegaRacuna()
    {
        await PrijaviAsync();
        const string drugiEmail = "drug@primer.si";
        await RegistrirajAsync(drugiEmail);
        using var obrazec = Obrazec(ime: "Anja", email: drugiEmail);
        using var odgovor = await _odjemalec.PutAsync(Pot, obrazec, Ct);
        Assert.AreEqual(HttpStatusCode.Conflict, odgovor.StatusCode);
        var profil = await PreberiAsync();
        Assert.AreEqual("Ana", profil.Ime);
        Assert.AreEqual(Email, profil.Email);
    }

    [TestMethod]
    public async Task BrezPrijaveNiDostopaDoProfila()
    {
        using var obrazec = Obrazec();
        using var branje = await _odjemalec.GetAsync(Pot, Ct);
        using var sprememba = await _odjemalec.PutAsync(Pot, obrazec, Ct);
        using var izbris = await _odjemalec.DeleteAsync(Pot + "/slika", Ct);
        Assert.AreEqual(HttpStatusCode.Unauthorized, branje.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, sprememba.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, izbris.StatusCode);
    }

    [TestMethod]
    public async Task IzbrisaniRacunNimaProfila()
    {
        await PrijaviAsync();
        await using var povezava = await _baza.OdpriAsync(Ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = "DELETE FROM uporabnik;";
        await ukaz.ExecuteNonQueryAsync(Ct);

        using var obrazec = Obrazec();
        using var branje = await _odjemalec.GetAsync(Pot, Ct);
        using var sprememba = await _odjemalec.PutAsync(Pot, obrazec, Ct);
        using var izbris = await _odjemalec.DeleteAsync(Pot + "/slika", Ct);
        Assert.AreEqual(HttpStatusCode.NotFound, branje.StatusCode);
        Assert.AreEqual(HttpStatusCode.NotFound, sprememba.StatusCode);
        Assert.AreEqual(HttpStatusCode.NotFound, izbris.StatusCode);
    }

    private async Task PrijaviAsync()
    {
        await RegistrirajAsync(Email);
        using var odgovor = await _odjemalec.PostAsJsonAsync("/api/uporabniki/prijava",
            new PrijavaZahteva(Email, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Redirect, odgovor.StatusCode);
    }

    private async Task RegistrirajAsync(string email)
    {
        using var odgovor = await _odjemalec.PostAsJsonAsync("/api/uporabniki/registracija",
            new RegistracijaZahteva("Ana", "Novak", email, Geslo, Geslo), Ct);
        Assert.AreEqual(HttpStatusCode.Created, odgovor.StatusCode);
    }

    private async Task<TrenutniUporabnikOdgovor> PreberiAsync(string pot = Pot) =>
        (await _odjemalec.GetFromJsonAsync<TrenutniUporabnikOdgovor>(pot, Ct))!;

    private static MultipartFormDataContent Obrazec(string ime = "Ana", string priimek = "Novak",
        string email = Email, byte[]? slika = null, string imeDatoteke = "profil.png")
    {
        var obrazec = new MultipartFormDataContent
        {
            { new StringContent(ime), "ime" },
            { new StringContent(priimek), "priimek" },
            { new StringContent(email), "email" }
        };
        if (slika is not null)
            obrazec.Add(new ByteArrayContent(slika), "slika", imeDatoteke);
        return obrazec;
    }
}
