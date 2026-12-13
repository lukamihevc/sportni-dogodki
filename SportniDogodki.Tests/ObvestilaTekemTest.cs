namespace SportniDogodki.Tests;

[TestClass]
public class ObvestilaTekemTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task ObeEkipiInZasebnostObvestil()
    {
        await Pripravi(odigrana:false);
        async Task<long> Igralec(long ekipa)
        {
            var id = await UporabnikAsync("tekmovalec");
            await SkalarAsync("INSERT INTO igralec_ekipe VALUES(@e,@i,'danes')",("@e",ekipa),("@i",id));
            return id;
        }
        long x=await Igralec(a), y=await Igralec(b), z=await Igralec(c);
        await UrejanjeTekme.UrediAsync(tekma,new(vceraj.AddHours(1),null,null,null),Uporabnik(org),_baza,Ct);
        await VnosRezultatov.Potrdi(tekma,Uporabnik(org),_baza,ura);
        await Vnos(tekma,3,1);
        foreach (var id in new[]{x,y})
        {
            var sporocila = await ObvestilaAsync(id);
            Assert.HasCount(2,sporocila);
            Assert.IsTrue(sporocila.Any(s=>s.Contains("termin")));
            Assert.IsTrue(sporocila.Any(s=>s.Contains("3:1")));
        }
        Assert.IsEmpty(await ObvestilaAsync(z));
        var prvo = await SkalarAsync("SELECT min(id) FROM obvestilo WHERE uporabnik_id=@x",("@x",x));
        Assert.AreEqual(404,Status(await ObvestilaTekem.Preberi(prvo,Uporabnik(z),_baza)));
        Assert.AreEqual(204,Status(await ObvestilaTekem.Preberi(prvo,Uporabnik(x),_baza)));
        Assert.AreEqual(1L,await SkalarAsync("SELECT prebrano FROM obvestilo WHERE id=@p",("@p",prvo)));
    }
}
