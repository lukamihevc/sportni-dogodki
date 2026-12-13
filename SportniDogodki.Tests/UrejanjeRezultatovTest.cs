namespace SportniDogodki.Tests;

[TestClass]
public class UrejanjeRezultatovTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task PopravekSpremeniVrstniRedInShraniSled()
    {
        await Pripravi();
        await Vnos(tekma,3,1);
        Assert.AreEqual(a, Stevilo((await Lestvica.Ekipe(turnir,_baza))[0],"ekipaId"));
        var pred = ura.GetUtcNow();
        Assert.AreEqual(200,Status(await UrejanjeRezultatov.Uredi(tekma,new(0,2),Uporabnik(org),_baza,ura)));
        var tabela = await Lestvica.Ekipe(turnir,_baza);
        Assert.AreEqual(b,Stevilo(tabela[0],"ekipaId"));
        Assert.AreEqual(0L,Stevilo(tabela.Single(x=>Stevilo(x,"ekipaId")==a),"tocke"));
        Assert.AreEqual(org,await SkalarAsync("SELECT uporabnik_id FROM popravek WHERE prej='3:1' AND potem='0:2'"));
        var cas = Pomoc.Cas((await BesediloAsync("SELECT cas FROM popravek WHERE tekma_id=@id",tekma))!);
        Assert.IsTrue(cas>=pred && cas<=ura.GetUtcNow());
    }
}
