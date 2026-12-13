namespace SportniDogodki.Tests;

[TestClass]
public class TockeEkipTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task ZmagaRemiPoraz()
    {
        await Pripravi();
        await Vnos(tekma,3,1);
        await Vnos(await TekmaAsync(turnir,a,c,vceraj,odigrana:true),2,2);
        var tabela = await Lestvica.Ekipe(turnir,_baza);
        long Tocke(long id) => Stevilo(tabela.Single(x=>Stevilo(x,"ekipaId")==id),"tocke");
        Assert.AreEqual(4L,Tocke(a));
        Assert.AreEqual(0L,Tocke(b));
        Assert.AreEqual(1L,Tocke(c));
    }
}
