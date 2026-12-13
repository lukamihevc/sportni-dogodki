using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SportniDogodki.Tests;

/// <summary>UZ-29: Pregled prihajajočih tekem, UZ-30: Prikaz podrobnosti tekme.</summary>
[TestClass]
public class TekmeTests : TestnaOsnova
{
    private async Task<List<TekmaOdgovor>> PrihajajoceAsync(long ekipa)
    {
        var rezultat = await Tekme.PrihajajoceAsync(ekipa, _baza, Ct);
        Assert.AreEqual(200, Status(rezultat));
        return Vrednost<List<TekmaOdgovor>>(rezultat);
    }

    private async Task<(long Tekmovanje, long A, long B, long C)> TriEkipeAsync()
    {
        var (_, tekmovanje) = await TekmovanjeAsync();
        var e = await PotrjeneEkipeAsync(tekmovanje, 3);
        return (tekmovanje, e[0], e[1], e[2]);
    }

    // ---------- Pogoji zadovoljstva UZ-29 ----------

    [TestMethod]
    public async Task Test_Prihajajoce_UrejenePoDatumu()
    {
        var (t, a, b, c) = await TriEkipeAsync();
        var zdaj = DateTimeOffset.UtcNow;
        var tretja = await TekmaAsync(t, a, b, zdaj.AddDays(9));
        var prva = await TekmaAsync(t, c, a, zdaj.AddDays(1));
        // Drug časovni zamik: 2 dni kasneje po UTC, čeprav je ura "manjša"
        var druga = await TekmaAsync(t, a, c, zdaj.AddDays(2).ToOffset(TimeSpan.FromHours(-5)));
        await TekmaAsync(t, b, c, zdaj.AddDays(3)); // tekma brez ekipe A

        var tekme = await PrihajajoceAsync(a);

        CollectionAssert.AreEqual(new[] { prva, druga, tretja }, tekme.Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public async Task Test_Prihajajoce_OdigraneTekmeNisoPrikazane()
    {
        var (t, a, b, c) = await TriEkipeAsync();
        var zdaj = DateTimeOffset.UtcNow;
        var prihajajoca = await TekmaAsync(t, a, b, zdaj.AddDays(1));
        await TekmaAsync(t, a, c, zdaj.AddDays(2), odigrana: true);
        await TekmaAsync(t, b, a, zdaj.AddDays(-1)); // termin je že mimo
        await TekmaAsync(t, a, null, null, prostKrog: true);
        await TekmaAsync(t, a, c, null); // brez termina

        var tekme = await PrihajajoceAsync(a);

        Assert.AreEqual(1, tekme.Count);
        Assert.AreEqual(prihajajoca, tekme[0].Id);
        Assert.IsFalse(tekme[0].Odigrana);
    }

    [TestMethod]
    public async Task Test_Prihajajoce_EkipaBrezPrihajajocihTekem()
    {
        var (t, a, b, _) = await TriEkipeAsync();
        await TekmaAsync(t, a, b, DateTimeOffset.UtcNow.AddDays(-3), odigrana: true);

        var tekme = await PrihajajoceAsync(a);

        Assert.AreEqual(0, tekme.Count);
    }

    [TestMethod]
    public async Task Test_Prihajajoce_NeobstojecaEkipa_Vrne404()
    {
        var rezultat = await Tekme.PrihajajoceAsync(999, _baza, Ct);

        Assert.AreEqual(404, Status(rezultat));
        Assert.AreEqual("Ekipa ne obstaja.", Sporocilo(rezultat));
    }

    // ---------- Pogoji zadovoljstva UZ-30 ----------

    [TestMethod]
    public async Task Test_Podrobnosti_ObeEkipeDatumUraLokacija()
    {
        var (t, a, b, _) = await TriEkipeAsync();
        var zacetek = new DateTimeOffset(2027, 5, 20, 18, 30, 0, TimeSpan.FromHours(2));
        var id = await TekmaAsync(t, a, b, zacetek, "Športni park Kodeljevo");

        var rezultat = await Tekme.PodrobnostiAsync(id, _baza, Ct);

        Assert.AreEqual(200, Status(rezultat));
        var tekma = Vrednost<TekmaOdgovor>(rezultat);
        Assert.AreEqual(a, tekma.Domaca!.Id);
        Assert.AreEqual("Ekipa", tekma.Domaca.Naziv);
        Assert.AreEqual(b, tekma.Gostujoca!.Id);
        Assert.AreEqual("20.05.2027", tekma.Datum);
        Assert.AreEqual("18:30", tekma.Ura);
        Assert.AreEqual("Športni park Kodeljevo", tekma.Lokacija);
        Assert.AreEqual("Turnir", tekma.Tekmovanje);
    }

    [TestMethod]
    public async Task Test_Podrobnosti_TekmaBrezLokacije()
    {
        var (t, a, b, _) = await TriEkipeAsync();
        var id = await TekmaAsync(t, a, b, DateTimeOffset.UtcNow.AddDays(4));

        var rezultat = await Tekme.PodrobnostiAsync(id, _baza, Ct);

        Assert.AreEqual(200, Status(rezultat));
        Assert.IsNull(Vrednost<TekmaOdgovor>(rezultat).Lokacija);
    }

    [TestMethod]
    public async Task Test_Podrobnosti_NeobstojecaTekma_Vrne404()
    {
        var rezultat = await Tekme.PodrobnostiAsync(999, _baza, Ct);

        Assert.AreEqual(404, Status(rezultat));
        Assert.AreEqual("Tekma ne obstaja.", Sporocilo(rezultat));
    }

    [TestMethod]
    public async Task Test_Razpored_NeobstojeceTekmovanje_Vrne404()
    {
        Assert.AreEqual(404, Status(await Tekme.RazporedAsync(999, _baza, Ct)));
    }
}
