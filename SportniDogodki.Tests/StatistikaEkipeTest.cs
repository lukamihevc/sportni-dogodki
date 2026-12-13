namespace SportniDogodki.Tests;

[TestClass]
public class StatistikaEkipeTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task DomaceInGostujoceTekme()
    {
        await Pripravi();
        async Task<long[]> Stat(long id)
        {
            var row = Vrednost<Dictionary<string,object?>>(await StatistikaEkipe.Prikazi(id,_baza));
            return new[]{"tekme","zmage","remiji","porazi","dani","prejeti"}.Select(k=>Stevilo(row,k)).ToArray();
        }
        CollectionAssert.AreEqual(new long[6],await Stat(c));
        Assert.AreEqual(404,Status(await StatistikaEkipe.Prikazi(-1,_baza)));
        await Vnos(tekma,3,1);
        await Vnos(await TekmaAsync(turnir,b,a,vceraj,odigrana:true),2,0);
        await Vnos(await TekmaAsync(turnir,a,c,vceraj,odigrana:true),1,1);
        CollectionAssert.AreEqual(new long[]{3,1,1,1,4,4},await Stat(a));
    }
}
