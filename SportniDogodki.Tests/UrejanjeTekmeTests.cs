using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SportniDogodki.Tests;

/// <summary>UZ-27: Ročno urejanje razporeda tekem.</summary>
[TestClass]
public class UrejanjeTekmeTests : TestnaOsnova
{
    private static readonly DateTimeOffset Termin =
        new(2027, 4, 10, 17, 0, 0, TimeSpan.FromHours(2));

    private long _organizator;
    private long _tekmovanje;
    private long _a, _b, _c;
    private long _tekmaAB, _tekmaAC;

    /// <summary>Tekmovanje s tremi potrjenimi ekipami: A–B ob Termin, A–C dan kasneje.</summary>
    private async Task PripraviAsync()
    {
        (_organizator, _tekmovanje) = await TekmovanjeAsync();
        var ekipe = await PotrjeneEkipeAsync(_tekmovanje, 3);
        (_a, _b, _c) = (ekipe[0], ekipe[1], ekipe[2]);
        _tekmaAB = await TekmaAsync(_tekmovanje, _a, _b, Termin);
        _tekmaAC = await TekmaAsync(_tekmovanje, _a, _c, Termin.AddDays(1), "Športna dvorana");
    }

    private Task<IResult> Uredi(
        long tekma,
        DateTimeOffset? zacetek = null,
        long? domaca = null,
        long? gostujoca = null,
        string? lokacija = null,
        long? organizator = null
    ) =>
        UrejanjeTekme.UrediAsync(
            tekma,
            new UrejanjeTekmeZahteva(zacetek, domaca, gostujoca, lokacija),
            Uporabnik(organizator ?? _organizator),
            _baza,
            Ct
        );

    private static UrejanjeTekmeOdgovor Odgovor(IResult r)
    {
        Assert.AreEqual(200, Status(r));
        return Vrednost<UrejanjeTekmeOdgovor>(r);
    }

    // ---------- Pogoji zadovoljstva UZ-27 ----------

    [TestMethod]
    public async Task Test_Urejanje_SpremembaDatumaInUre()
    {
        await PripraviAsync();
        var nov = new DateTimeOffset(2027, 4, 12, 19, 30, 0, TimeSpan.FromHours(2));

        var odgovor = Odgovor(await Uredi(_tekmaAB, zacetek: nov));

        Assert.AreEqual(nov, odgovor.Tekma.Zacetek);
        Assert.AreEqual("12.04.2027", odgovor.Tekma.Datum);
        Assert.AreEqual("19:30", odgovor.Tekma.Ura);
        Assert.AreEqual(0, odgovor.Opozorila.Count);
        // Ostala polja ostanejo nespremenjena
        Assert.AreEqual(_a, odgovor.Tekma.Domaca!.Id);
        Assert.AreEqual(_b, odgovor.Tekma.Gostujoca!.Id);
    }

    [TestMethod]
    public async Task Test_Urejanje_PrekrivanjeTekemIsteEkipe_Opozorilo()
    {
        await PripraviAsync();

        // A–C premaknemo eno uro za začetek A–B: ekipa A bi igrala dve tekmi hkrati
        var odgovor = Odgovor(await Uredi(_tekmaAC, zacetek: Termin.AddHours(1)));

        Assert.AreEqual(1, odgovor.Opozorila.Count);
        StringAssert.Contains(odgovor.Opozorila[0], $"že tekmo #{_tekmaAB}");
        StringAssert.Contains(odgovor.Opozorila[0], "10.04.2027 17:00");
        // Opozorilo spremembe ne prepreči
        Assert.AreEqual(Termin.AddHours(1), odgovor.Tekma.Zacetek);
    }

    [TestMethod]
    public async Task Test_Urejanje_SpremembeVidneVRazporedu()
    {
        await PripraviAsync();
        var nov = Termin.AddDays(3);

        Odgovor(await Uredi(_tekmaAB, zacetek: nov, gostujoca: _c, lokacija: " Stadion Ljudski vrt "));

        var razpored = Vrednost<List<TekmaOdgovor>>(
            await Tekme.RazporedAsync(_tekmovanje, _baza, Ct)
        );
        var tekma = razpored.Single(t => t.Id == _tekmaAB);
        Assert.AreEqual(nov, tekma.Zacetek);
        Assert.AreEqual(_a, tekma.Domaca!.Id);
        Assert.AreEqual(_c, tekma.Gostujoca!.Id);
        Assert.AreEqual("Stadion Ljudski vrt", tekma.Lokacija);
    }

    // ---------- Robni primeri ----------

    [TestMethod]
    public async Task Test_Urejanje_SpremembaParaBrezPrekrivanja()
    {
        await PripraviAsync();

        var odgovor = Odgovor(await Uredi(_tekmaAB, domaca: _c));

        Assert.AreEqual(_c, odgovor.Tekma.Domaca!.Id);
        Assert.AreEqual(0, odgovor.Opozorila.Count);
    }

    [TestMethod]
    public async Task Test_Urejanje_PraznaLokacijaJoOdstrani()
    {
        await PripraviAsync();

        var odgovor = Odgovor(await Uredi(_tekmaAC, lokacija: ""));

        Assert.IsNull(odgovor.Tekma.Lokacija);
    }

    [TestMethod]
    public async Task Test_Urejanje_TekmaBrezTermina_BrezOpozoril()
    {
        await PripraviAsync();
        var brezTermina = await TekmaAsync(_tekmovanje, _b, _c, null);

        var odgovor = Odgovor(await Uredi(brezTermina, lokacija: "Igrišče"));

        Assert.IsNull(odgovor.Tekma.Zacetek);
        Assert.AreEqual("Igrišče", odgovor.Tekma.Lokacija);
        Assert.AreEqual(0, odgovor.Opozorila.Count);
    }

    [TestMethod]
    public async Task Test_Urejanje_EkipaSamaSSabo_Vrne400()
    {
        await PripraviAsync();

        var rezultat = await Uredi(_tekmaAB, gostujoca: _a);

        Assert.AreEqual(400, Status(rezultat));
        Assert.AreEqual("Ekipa ne more igrati sama s sabo.", Sporocilo(rezultat));
    }

    [TestMethod]
    public async Task Test_Urejanje_NepotrjenaEkipa_Vrne400()
    {
        await PripraviAsync();
        var nepotrjena = (await PrijavljenaEkipaAsync(_tekmovanje)).Ekipa;

        var rezultat = await Uredi(_tekmaAB, gostujoca: nepotrjena);

        Assert.AreEqual(400, Status(rezultat));
        Assert.AreEqual($"Ekipa {nepotrjena} ni potrjena za to tekmovanje.", Sporocilo(rezultat));
    }

    [TestMethod]
    public async Task Test_Urejanje_ProstKrog_Vrne409()
    {
        await PripraviAsync();
        var prost = await TekmaAsync(_tekmovanje, _b, null, null, prostKrog: true);

        Assert.AreEqual(409, Status(await Uredi(prost, zacetek: Termin)));
    }

    [TestMethod]
    public async Task Test_Urejanje_NeobstojecaTekma_Vrne404()
    {
        await PripraviAsync();

        var rezultat = await Uredi(999, zacetek: Termin);

        Assert.AreEqual(404, Status(rezultat));
        Assert.AreEqual("Tekma ne obstaja.", Sporocilo(rezultat));
    }

    [TestMethod]
    public async Task Test_Urejanje_TujeTekmovanje_Vrne403()
    {
        await PripraviAsync();
        var drugOrganizator = await UporabnikAsync("organizator");

        var rezultat = await Uredi(_tekmaAB, zacetek: Termin.AddDays(5), organizator: drugOrganizator);

        Assert.AreEqual(403, Status(rezultat));
    }
}
