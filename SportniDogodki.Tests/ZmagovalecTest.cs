namespace SportniDogodki.Tests;

[TestClass]
public class ZmagovalecTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task LigaInFinale()
    {
        await Pripravi();
        Assert.AreEqual(204,Status(await Zmagovalec.Prikazi(turnir,_baza)));
        await Vnos(tekma,5,0);
        async Task<long> Prvi() => Stevilo(Vrednost<Dictionary<string,object?>>(await Zmagovalec.Prikazi(turnir,_baza)),"ekipaId");
        Assert.AreEqual(a,await Prvi());
        await SkalarAsync("UPDATE tekmovanje SET sistem='izlocanje'");
        var finale = await TekmaAsync(turnir,a,c,vceraj,odigrana:true);
        await SkalarAsync("UPDATE tekma SET krog=2 WHERE id=@id",("@id",finale));
        Assert.AreEqual(204,Status(await Zmagovalec.Prikazi(turnir,_baza)));
        Assert.AreEqual(400,Status(await VnosRezultatov.Vnesi(finale,new(1,1),Uporabnik(org),_baza,ura)));
        await Vnos(finale,0,1);
        Assert.AreEqual(c,await Prvi());
    }
}
