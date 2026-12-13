using Microsoft.AspNetCore.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SportniDogodki.Tests;

/// <summary>UZ-26: Samodejno ustvarjanje razporeda, UZ-28: Sistem tekmovanja.</summary>
[TestClass]
public class RazporedTests : TestnaOsnova
{
    private Task<IResult> Ustvari(long organizator, long tekmovanje) =>
        Razpored.UstvariAsync(tekmovanje, Uporabnik(organizator), _baza, Ct);

    private Task<IResult> NastaviSistem(long organizator, long tekmovanje, string? sistem) =>
        SistemTekmovanja.NastaviAsync(
            tekmovanje,
            new SistemZahteva(sistem),
            Uporabnik(organizator),
            _baza,
            Ct
        );

    private async Task<List<TekmaOdgovor>> UstvariUspesnoAsync(long organizator, long tekmovanje)
    {
        var rezultat = await Ustvari(organizator, tekmovanje);
        Assert.AreEqual(201, Status(rezultat));
        return Vrednost<List<TekmaOdgovor>>(rezultat);
    }

    private static List<(long, long)> Pari(IEnumerable<ParTekme> tekme) =>
        tekme
            .Where(t => !t.ProstKrog)
            .Select(t => (Math.Min(t.Domaca!.Value, t.Gostujoca!.Value),
                          Math.Max(t.Domaca!.Value, t.Gostujoca!.Value)))
            .ToList();

    /// <summary>Vsaka ekipa v posameznem krogu nastopi največ enkrat.</summary>
    private static void PreveriEnNastopNaKrog(IEnumerable<ParTekme> tekme)
    {
        foreach (var krog in tekme.GroupBy(t => t.Krog))
        {
            var nastopi = krog
                .SelectMany(t => new[] { t.Domaca, t.Gostujoca })
                .OfType<long>()
                .ToList();
            Assert.AreEqual(nastopi.Count, nastopi.Distinct().Count(), $"Krog {krog.Key}");
        }
    }

    // ---------- Algoritem: liga ----------

    [TestMethod]
    public void Test_Generator_Liga_SodoSteviloEkip()
    {
        var tekme = GeneratorRazporeda.Liga([1, 2, 3, 4]);

        Assert.AreEqual(6, tekme.Count);
        Assert.AreEqual(3, tekme.Max(t => t.Krog));
        Assert.IsFalse(tekme.Any(t => t.ProstKrog));
        Assert.AreEqual(6, Pari(tekme).Distinct().Count()); // vsak z vsakim natanko enkrat
        PreveriEnNastopNaKrog(tekme);
    }

    [TestMethod]
    public void Test_Generator_Liga_LihoSteviloEkip_ProstKrog()
    {
        long[] ekipe = [1, 2, 3, 4, 5];

        var tekme = GeneratorRazporeda.Liga(ekipe);

        Assert.AreEqual(5, tekme.Max(t => t.Krog));
        Assert.AreEqual(10, Pari(tekme).Distinct().Count());
        Assert.AreEqual(10, tekme.Count(t => !t.ProstKrog));
        var prosti = tekme.Where(t => t.ProstKrog).ToList();
        Assert.AreEqual(5, prosti.Count);
        Assert.IsTrue(prosti.All(t => t.Gostujoca is null));
        CollectionAssert.AreEquivalent(ekipe, prosti.Select(t => t.Domaca!.Value).ToArray());
        Assert.IsTrue(tekme.GroupBy(t => t.Krog).All(k => k.Count(t => t.ProstKrog) == 1));
        PreveriEnNastopNaKrog(tekme);
    }

    // ---------- Algoritem: izločanje ----------

    [TestMethod]
    public void Test_Generator_Izlocanje_DrevoParov()
    {
        var tekme = GeneratorRazporeda.Izlocanje([1, 2, 3, 4]);

        Assert.AreEqual(3, tekme.Count);
        CollectionAssert.AreEquivalent(
            new[] { (1L, 4L), (2L, 3L) },
            Pari(tekme.Where(t => t.Krog == 1)).ToArray()
        );
        var finale = tekme.Single(t => t.Krog == 2);
        Assert.IsNull(finale.Domaca); // zmagovalca polfinala še nista znana
        Assert.IsNull(finale.Gostujoca);
        Assert.IsFalse(finale.ProstKrog);
    }

    [TestMethod]
    public void Test_Generator_Izlocanje_LihoSteviloEkip_ProstKrog()
    {
        var tekme = GeneratorRazporeda.Izlocanje([1, 2, 3]);

        var prvi = tekme.Where(t => t.Krog == 1).ToList();
        Assert.AreEqual(2, prvi.Count);
        Assert.AreEqual(new ParTekme(1, 1, null, true), prvi[0]);
        Assert.AreEqual(new ParTekme(1, 2, 3, false), prvi[1]);
        // Ekipa s prostim krogom napreduje v finale, nasprotnik še ni znan
        Assert.AreEqual(new ParTekme(2, 1, null, false), tekme.Single(t => t.Krog == 2));
    }

    [TestMethod]
    public void Test_Generator_Izlocanje_DveEkipi()
    {
        var tekme = GeneratorRazporeda.Izlocanje([7, 8]);

        Assert.AreEqual(1, tekme.Count);
        Assert.AreEqual(new ParTekme(1, 7, 8, false), tekme[0]);
    }

    // ---------- Pogoji zadovoljstva UZ-26 ----------

    [TestMethod]
    public async Task Test_Razpored_SodoSteviloEkip()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        var ekipe = await PotrjeneEkipeAsync(tekmovanje, 4);

        var razpored = await UstvariUspesnoAsync(organizator, tekmovanje);

        Assert.AreEqual(6, razpored.Count);
        Assert.IsTrue(razpored.All(t => !t.ProstKrog && t.Zacetek is not null));
        Assert.IsTrue(razpored.All(t => ekipe.Contains(t.Domaca!.Id) && ekipe.Contains(t.Gostujoca!.Id)));
        Assert.AreEqual(6, await SkalarAsync(
            "SELECT COUNT(*) FROM tekma WHERE tekmovanje_id = @t;", ("@t", tekmovanje)
        ));
    }

    [TestMethod]
    public async Task Test_Razpored_LihoSteviloEkip_ProstKrog()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        await PotrjeneEkipeAsync(tekmovanje, 3);
        await PrijavljenaEkipaAsync(tekmovanje); // "V obdelavi" ne sme biti v razporedu
        await PrijavljenaEkipaAsync(tekmovanje, PrijavaEkipe.StatusZavrnjeno);

        var razpored = await UstvariUspesnoAsync(organizator, tekmovanje);

        Assert.AreEqual(3, razpored.Count(t => !t.ProstKrog));
        var prosti = razpored.Where(t => t.ProstKrog).ToList();
        Assert.AreEqual(3, prosti.Count); // vsaka ekipa ima en prost krog
        Assert.IsTrue(prosti.All(t => t.Gostujoca is null && t.Zacetek is null));
        Assert.AreEqual(3, prosti.Select(t => t.Domaca!.Id).Distinct().Count());
    }

    [TestMethod]
    public async Task Test_Razpored_NobenaEkipaNeIgraDvehTekemHkrati()
    {
        var zacetek = new DateTimeOffset(2027, 3, 6, 10, 0, 0, TimeSpan.FromHours(1));
        var (organizator, tekmovanje) = await TekmovanjeAsync(datumZacetka: zacetek);
        var ekipe = await PotrjeneEkipeAsync(tekmovanje, 6);

        var razpored = await UstvariUspesnoAsync(organizator, tekmovanje);

        Assert.AreEqual(15, razpored.Count);
        foreach (var ekipa in ekipe)
        {
            var casi = razpored
                .Where(t => t.Domaca!.Id == ekipa || t.Gostujoca!.Id == ekipa)
                .Select(t => t.Zacetek!.Value)
                .OrderBy(c => c)
                .ToList();
            Assert.AreEqual(5, casi.Count);
            for (var i = 1; i < casi.Count; i++)
                Assert.IsTrue(casi[i] - casi[i - 1] >= Pomoc.TrajanjeTekme, $"Ekipa {ekipa}");
        }

        // Prvi krog se začne ob začetku tekmovanja, naslednja tekma 2 uri kasneje
        Assert.AreEqual(zacetek, razpored[0].Zacetek);
        Assert.AreEqual("06.03.2027", razpored[0].Datum);
        Assert.AreEqual("10:00", razpored[0].Ura);
        Assert.AreEqual("12:00", razpored[1].Ura);
        Assert.AreEqual("07.03.2027", razpored.First(t => t.Krog == 2).Datum);
    }

    [TestMethod]
    public async Task Test_Razpored_ManjKotDvePotrjeniEkipi_Zavrnjeno()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        await PotrjeneEkipeAsync(tekmovanje, 1);
        await PrijavljenaEkipaAsync(tekmovanje);

        var rezultat = await Ustvari(organizator, tekmovanje);

        Assert.AreEqual(409, Status(rezultat));
        Assert.AreEqual("Za razpored sta potrebni vsaj dve potrjeni ekipi.", Sporocilo(rezultat));
        Assert.AreEqual(0, await SkalarAsync(
            "SELECT COUNT(*) FROM tekma WHERE tekmovanje_id = @t;", ("@t", tekmovanje)
        ));
    }

    [TestMethod]
    public async Task Test_Razpored_ZeUstvarjen_Vrne409()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        await PotrjeneEkipeAsync(tekmovanje, 2);
        await UstvariUspesnoAsync(organizator, tekmovanje);

        var rezultat = await Ustvari(organizator, tekmovanje);

        Assert.AreEqual(409, Status(rezultat));
        Assert.AreEqual(1, await SkalarAsync(
            "SELECT COUNT(*) FROM tekma WHERE tekmovanje_id = @t;", ("@t", tekmovanje)
        ));
    }

    [TestMethod]
    public async Task Test_Razpored_TujeTekmovanje_Vrne403()
    {
        var (_, tekmovanje) = await TekmovanjeAsync();
        await PotrjeneEkipeAsync(tekmovanje, 2);
        var drugOrganizator = await UporabnikAsync("organizator");

        Assert.AreEqual(403, Status(await Ustvari(drugOrganizator, tekmovanje)));
    }

    // ---------- Pogoji zadovoljstva UZ-28 ----------

    [TestMethod]
    public async Task Test_Sistem_Liga_VsakZVsakim()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync(sistem: "izlocanje");
        await PotrjeneEkipeAsync(tekmovanje, 4);

        var rezultat = await NastaviSistem(organizator, tekmovanje, " Liga ");
        Assert.AreEqual(200, Status(rezultat));
        Assert.AreEqual("liga", Vrednost<SistemOdgovor>(rezultat).Sistem);

        var razpored = await UstvariUspesnoAsync(organizator, tekmovanje);

        Assert.AreEqual(6, razpored.Count); // 4 * 3 / 2
        Assert.AreEqual(3, razpored.Max(t => t.Krog));
        Assert.AreEqual(6, razpored.Select(t => (Math.Min(t.Domaca!.Id, t.Gostujoca!.Id),
            Math.Max(t.Domaca.Id, t.Gostujoca.Id))).Distinct().Count());
    }

    [TestMethod]
    public async Task Test_Sistem_Izlocanje_DrevoParov()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        await PotrjeneEkipeAsync(tekmovanje, 4);

        Assert.AreEqual(200, Status(await NastaviSistem(organizator, tekmovanje, "izlocanje")));
        var razpored = await UstvariUspesnoAsync(organizator, tekmovanje);

        Assert.AreEqual(3, razpored.Count);
        Assert.AreEqual(2, razpored.Count(t => t.Krog == 1 && t.Domaca is not null && t.Gostujoca is not null));
        var finale = razpored.Single(t => t.Krog == 2);
        Assert.IsNull(finale.Domaca);
        Assert.IsNull(finale.Gostujoca);
    }

    [TestMethod]
    public async Task Test_Sistem_SpremembaPoUstvarjenemRazporedu_Zavrnjena()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();
        await PotrjeneEkipeAsync(tekmovanje, 2);
        await UstvariUspesnoAsync(organizator, tekmovanje);

        var rezultat = await NastaviSistem(organizator, tekmovanje, "izlocanje");

        Assert.AreEqual(409, Status(rezultat));
        Assert.AreEqual(
            "Sistema tekmovanja po ustvarjenem razporedu ni mogoče spremeniti.",
            Sporocilo(rezultat)
        );
        Assert.AreEqual(
            "liga",
            await BesediloAsync("SELECT sistem FROM tekmovanje WHERE id = @id;", tekmovanje)
        );
    }

    [TestMethod]
    public async Task Test_Sistem_NeveljavenSistem_Vrne400()
    {
        var (organizator, tekmovanje) = await TekmovanjeAsync();

        Assert.AreEqual(400, Status(await NastaviSistem(organizator, tekmovanje, "pokal")));
        Assert.AreEqual(400, Status(await NastaviSistem(organizator, tekmovanje, null)));
    }

    [TestMethod]
    public async Task Test_Sistem_TujeTekmovanje_Vrne403()
    {
        var (_, tekmovanje) = await TekmovanjeAsync();
        var drugOrganizator = await UporabnikAsync("organizator");

        Assert.AreEqual(403, Status(await NastaviSistem(drugOrganizator, tekmovanje, "liga")));
    }
}
