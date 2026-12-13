using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SportniDogodki.Tests;

/// <summary>UZ-23: Pregled prijavljenih ekip.</summary>
[TestClass]
public class PregledPrijavTests : TestnaOsnova
{
    private async Task<PregledPrijavOdgovor> PregledAsync(long organizator, long tekmovanje)
    {
        var rezultat = await PregledPrijav.PregledAsync(tekmovanje, Uporabnik(organizator), _baza, Ct);
        Assert.AreEqual(200, Status(rezultat));
        return Vrednost<PregledPrijavOdgovor>(rezultat);
    }

    [TestMethod]
    public async Task Test_Pregled_PrikazImenaDatumaInStatusa()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        var prva = await PrijavljenaEkipaAsync(tekmovanje);
        var druga = await PrijavljenaEkipaAsync(tekmovanje, PrijavaEkipe.StatusPotrjeno);

        var odgovor = await PregledAsync(organizator, tekmovanje);

        Assert.AreEqual(2, odgovor.Prijave.Count);
        Assert.AreEqual(prva.Ekipa, odgovor.Prijave[0].EkipaId);
        Assert.AreEqual("Ekipa", odgovor.Prijave[0].NazivEkipe);
        Assert.AreEqual("2026-01-01", odgovor.Prijave[0].DatumPrijave);
        Assert.AreEqual("V obdelavi", odgovor.Prijave[0].Status);
        Assert.AreEqual(druga.Ekipa, odgovor.Prijave[1].EkipaId);
        Assert.AreEqual("Potrjeno", odgovor.Prijave[1].Status);
        Assert.IsNull(odgovor.Prijave[1].RazlogZavrnitve);
    }

    [TestMethod]
    public async Task Test_Pregled_TekmovanjeBrezPrijav()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync(maxEkip: 8);

        var odgovor = await PregledAsync(organizator, tekmovanje);

        Assert.AreEqual(0, odgovor.Prijave.Count);
        Assert.AreEqual(0, odgovor.SteviloPrijavljenih);
        Assert.AreEqual("0/8", odgovor.Zasedenost);
    }

    [TestMethod]
    public async Task Test_Pregled_SteviloPrijavljenihVPrimerjaviZOmejitvijo()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync(maxEkip: 8);
        for (var i = 0; i < 3; i++)
            await PrijavljenaEkipaAsync(tekmovanje);
        for (var i = 0; i < 3; i++)
            await PrijavljenaEkipaAsync(tekmovanje, PrijavaEkipe.StatusPotrjeno);

        // Zavrnjena prijava se izpiše, a ne šteje v zasedenost
        var zavrnjena = await PrijavljenaEkipaAsync(tekmovanje, PrijavaEkipe.StatusZavrnjeno);
        await SkalarAsync(
            "UPDATE prijava_ekipe SET razlog_zavrnitve = 'Prepozno' WHERE id = @id;",
            ("@id", zavrnjena.Prijava)
        );

        var odgovor = await PregledAsync(organizator, tekmovanje);

        Assert.AreEqual(7, odgovor.Prijave.Count);
        Assert.AreEqual(6, odgovor.SteviloPrijavljenih);
        Assert.AreEqual(8, odgovor.MaxEkip);
        Assert.AreEqual("6/8", odgovor.Zasedenost);
        Assert.AreEqual("Prepozno", odgovor.Prijave.Single(p => p.Status == "Zavrnjeno").RazlogZavrnitve);
    }

    [TestMethod]
    public async Task Test_Pregled_TujeTekmovanje_Vrne403()
    {
        var (_, tekmovanje) = await TekmovanjeAsync();
        var drugOrganizator = await UporabnikAsync("organizator");

        var rezultat = await PregledPrijav.PregledAsync(
            tekmovanje, Uporabnik(drugOrganizator), _baza, Ct
        );

        Assert.AreEqual(403, Status(rezultat));
        Assert.AreEqual("Tega tekmovanja ne organizirate.", Sporocilo(rezultat));
    }

    [TestMethod]
    public async Task Test_Pregled_NeobstojeceTekmovanje_Vrne404()
    {
        var organizator = await UporabnikAsync("organizator");

        var rezultat = await PregledPrijav.PregledAsync(999, Uporabnik(organizator), _baza, Ct);

        Assert.AreEqual(404, Status(rezultat));
        Assert.AreEqual("Tekmovanje ne obstaja.", Sporocilo(rezultat));
    }
}
