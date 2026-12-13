using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SportniDogodki.Tests;

/// <summary>UZ-24: Potrditev ali zavrnitev prijave.</summary>
[TestClass]
public class OdlocitevPrijaveTests : TestnaOsnova
{
    private Task<IResult> Odloci(
        long organizator,
        long tekmovanje,
        long prijava,
        string? odlocitev,
        string? razlog = null
    ) =>
        OdlocitevPrijave.OdlociAsync(
            tekmovanje,
            prijava,
            new OdlocitevZahteva(odlocitev, razlog),
            Uporabnik(organizator),
            _baza,
            Ct
        );

    private Task<string?> StatusVBaziAsync(long prijava) =>
        BesediloAsync("SELECT status FROM prijava_ekipe WHERE id = @id;", prijava);

    // ---------- Pogoji zadovoljstva UZ-24 ----------

    [TestMethod]
    public async Task Test_Odlocitev_Potrditev_StatusPotrjeno()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        var p = await PrijavljenaEkipaAsync(tekmovanje);

        var rezultat = await Odloci(organizator, tekmovanje, p.Prijava, "potrdi");

        Assert.AreEqual(200, Status(rezultat));
        var odgovor = Vrednost<OdlocitevOdgovor>(rezultat);
        Assert.AreEqual("Potrjeno", odgovor.Status);
        Assert.IsNull(odgovor.RazlogZavrnitve);
        Assert.AreEqual("Potrjeno", await StatusVBaziAsync(p.Prijava));
    }

    [TestMethod]
    public async Task Test_Odlocitev_ZavrnitevZRazlogom()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        var p = await PrijavljenaEkipaAsync(tekmovanje);

        var rezultat = await Odloci(organizator, tekmovanje, p.Prijava, "Zavrni", "  Premalo igralcev ");

        Assert.AreEqual(200, Status(rezultat));
        var odgovor = Vrednost<OdlocitevOdgovor>(rezultat);
        Assert.AreEqual("Zavrnjeno", odgovor.Status);
        Assert.AreEqual("Premalo igralcev", odgovor.RazlogZavrnitve);
        Assert.AreEqual("Zavrnjeno", await StatusVBaziAsync(p.Prijava));
        Assert.AreEqual(
            "Premalo igralcev",
            await BesediloAsync("SELECT razlog_zavrnitve FROM prijava_ekipe WHERE id = @id;", p.Prijava)
        );
    }

    [TestMethod]
    public async Task Test_Odlocitev_ZavrnitevBrezRazloga_Vrne400()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        var p = await PrijavljenaEkipaAsync(tekmovanje);

        var rezultat = await Odloci(organizator, tekmovanje, p.Prijava, "zavrni", "   ");

        Assert.AreEqual(400, Status(rezultat));
        Assert.AreEqual("V obdelavi", await StatusVBaziAsync(p.Prijava));
    }

    [TestMethod]
    public async Task Test_Odlocitev_VodjaPrejmeObvestiloOPotrditvi()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        var p = await PrijavljenaEkipaAsync(tekmovanje);

        await Odloci(organizator, tekmovanje, p.Prijava, "potrdi");

        var obvestila = await ObvestilaAsync(p.Vodja);
        Assert.AreEqual(1, obvestila.Count);
        Assert.AreEqual("Prijava ekipe Ekipa na tekmovanje Turnir je potrjena.", obvestila[0]);
    }

    [TestMethod]
    public async Task Test_Odlocitev_VodjaPrejmeObvestiloOZavrnitviZRazlogom()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        var p = await PrijavljenaEkipaAsync(tekmovanje);

        await Odloci(organizator, tekmovanje, p.Prijava, "zavrni", "Premalo igralcev");

        var obvestila = await ObvestilaAsync(p.Vodja);
        Assert.AreEqual(1, obvestila.Count);
        Assert.AreEqual(
            "Prijava ekipe Ekipa na tekmovanje Turnir je zavrnjena. Razlog: Premalo igralcev",
            obvestila[0]
        );
    }

    // ---------- Robni primeri ----------

    [TestMethod]
    public async Task Test_Odlocitev_NeveljavnaOdlocitev_Vrne400()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        var p = await PrijavljenaEkipaAsync(tekmovanje);

        Assert.AreEqual(400, Status(await Odloci(organizator, tekmovanje, p.Prijava, "morda")));
        Assert.AreEqual(400, Status(await Odloci(organizator, tekmovanje, p.Prijava, null)));
    }

    [TestMethod]
    public async Task Test_Odlocitev_ZeOdlocenaPrijava_Vrne409()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        var p = await PrijavljenaEkipaAsync(tekmovanje, PrijavaEkipe.StatusPotrjeno);

        var rezultat = await Odloci(organizator, tekmovanje, p.Prijava, "zavrni", "Razlog");

        Assert.AreEqual(409, Status(rezultat));
        Assert.AreEqual("Potrjeno", await StatusVBaziAsync(p.Prijava));
        Assert.AreEqual(0, (await ObvestilaAsync(p.Vodja)).Count);
    }

    [TestMethod]
    public async Task Test_Odlocitev_NeobstojecaPrijava_Vrne404()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();

        var rezultat = await Odloci(organizator, tekmovanje, 999, "potrdi");

        Assert.AreEqual(404, Status(rezultat));
        Assert.AreEqual("Prijava ne obstaja.", Sporocilo(rezultat));
    }

    [TestMethod]
    public async Task Test_Odlocitev_TujeTekmovanje_Vrne403()
    {
        var (_, tekmovanje) = await TekmovanjeAsync();
        var p = await PrijavljenaEkipaAsync(tekmovanje);
        var drugOrganizator = await UporabnikAsync("organizator");

        var rezultat = await Odloci(drugOrganizator, tekmovanje, p.Prijava, "potrdi");

        Assert.AreEqual(403, Status(rezultat));
        Assert.AreEqual("V obdelavi", await StatusVBaziAsync(p.Prijava));
    }
}
