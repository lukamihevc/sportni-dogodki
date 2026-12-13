namespace SportniDogodki.Tests;

[TestClass]
public class ZakljuceneTekmeTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task SamoTekmeZIzidom()
    {
        await Pripravi();
        await TekmaAsync(turnir,b,c,vceraj,odigrana:true);
        await Vnos(tekma,3,1);
        var row = (await ZakljuceneTekme.Seznam(turnir,_baza)).Single();
        Assert.AreEqual(a,Stevilo(row,"domacaId"));
        Assert.AreEqual(b,Stevilo(row,"gostujocaId"));
        Assert.AreEqual(3L,Stevilo(row,"domaci"));
        Assert.AreEqual(1L,Stevilo(row,"gosti"));
    }
}
