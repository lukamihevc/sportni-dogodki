using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SportniDogodki.Tests;

/// <summary>UZ-25: Zapiranje prijav ob določenem roku.</summary>
[TestClass]
public class RokPrijavTests : TestnaOsnova
{
    private async Task<IResult> PrijaviNovoEkipo(long tekmovanje)
    {
        var vodja = await UporabnikAsync();
        var ekipa = await PrijavaEkipeTests.DodajEkipoAsync(_baza, vodja);
        return await PrijavaEkipe.PrijaviAsync(
            tekmovanje,
            new PrijavaEkipeZahteva(ekipa),
            Uporabnik(vodja),
            _baza,
            Ct
        );
    }

    private Task<IResult> NastaviRok(long organizator, long tekmovanje, DateTimeOffset? rok) =>
        RokPrijav.NastaviAsync(
            tekmovanje,
            new RokPrijavZahteva(rok),
            Uporabnik(organizator),
            _baza,
            Ct
        );

    // ---------- Pogoji zadovoljstva UZ-25 ----------

    [TestMethod]
    public async Task Test_Rok_PrijavaPredRokom_Uspe()
    {
        var (_, tekmovanje) = await TekmovanjeAsync(rokPrijav: DateTimeOffset.UtcNow.AddHours(1));

        var rezultat = await PrijaviNovoEkipo(tekmovanje);

        Assert.AreEqual(201, Status(rezultat));
    }

    [TestMethod]
    public async Task Test_Rok_PrijavaPoRoku_Zavrnjena()
    {
        var (_, tekmovanje) = await TekmovanjeAsync(rokPrijav: DateTimeOffset.UtcNow.AddMinutes(-1));

        var rezultat = await PrijaviNovoEkipo(tekmovanje);

        Assert.AreEqual(409, Status(rezultat));
        Assert.AreEqual("Rok prijav je potekel.", Sporocilo(rezultat));
    }

    [TestMethod]
    public async Task Test_Rok_RokPoZacetkuDogodka_Zavrnjen()
    {
        var zacetek = DateTimeOffset.UtcNow.AddDays(10);
        var (organizator, tekmovanje) = await TekmovanjeAsync(datumZacetka: zacetek);
        var prejsnjiRok = await BesediloAsync(
            "SELECT rok_prijav FROM tekmovanje WHERE id = @id;", tekmovanje
        );

        var rezultat = await NastaviRok(organizator, tekmovanje, zacetek.AddDays(1));

        Assert.AreEqual(400, Status(rezultat));
        Assert.AreEqual("Rok prijav ne sme biti po začetku tekmovanja.", Sporocilo(rezultat));
        Assert.AreEqual(
            prejsnjiRok,
            await BesediloAsync("SELECT rok_prijav FROM tekmovanje WHERE id = @id;", tekmovanje)
        );
    }

    // ---------- Nastavitev roka ----------

    [TestMethod]
    public async Task Test_Rok_NastavitevVeljavnegaRoka()
    {
        var zacetek = DateTimeOffset.UtcNow.AddDays(10);
        var (organizator, tekmovanje) = await TekmovanjeAsync(datumZacetka: zacetek);
        var rok = zacetek.AddDays(-2);

        var rezultat = await NastaviRok(organizator, tekmovanje, rok);

        Assert.AreEqual(200, Status(rezultat));
        var odgovor = Vrednost<RokPrijavOdgovor>(rezultat);
        Assert.AreEqual(tekmovanje, odgovor.TekmovanjeId);
        Assert.AreEqual(rok, odgovor.RokPrijav);
        Assert.AreEqual(zacetek, odgovor.DatumZacetka);
        Assert.AreEqual(
            rok.ToString("O"),
            await BesediloAsync("SELECT rok_prijav FROM tekmovanje WHERE id = @id;", tekmovanje)
        );
    }

    [TestMethod]
    public async Task Test_Rok_PoNastavljenemRokuSePrijaveSamodejnoZaprejo()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        Assert.AreEqual(201, Status(await PrijaviNovoEkipo(tekmovanje)));

        await NastaviRok(organizator, tekmovanje, DateTimeOffset.UtcNow.AddSeconds(-1));

        Assert.AreEqual(409, Status(await PrijaviNovoEkipo(tekmovanje)));
    }

    [TestMethod]
    public async Task Test_Rok_ManjkajocRok_Vrne400()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();

        Assert.AreEqual(400, Status(await NastaviRok(organizator, tekmovanje, null)));
    }

    [TestMethod]
    public async Task Test_Rok_TujeTekmovanje_Vrne403()
    {
        var (_, tekmovanje) = await TekmovanjeAsync();
        var drugOrganizator = await UporabnikAsync("organizator");

        var rezultat = await NastaviRok(drugOrganizator, tekmovanje, DateTimeOffset.UtcNow);

        Assert.AreEqual(403, Status(rezultat));
    }
}
