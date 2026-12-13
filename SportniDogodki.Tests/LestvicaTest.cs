namespace SportniDogodki.Tests;

[TestClass]
public class LestvicaTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task PriEnakihTockahOdlociRazlika()
    {
        await Pripravi();
        await Vnos(tekma,1,0);
        Assert.AreEqual(a,Stevilo((await Lestvica.Ekipe(turnir,_baza))[0],"ekipaId"));
        await Vnos(await TekmaAsync(turnir,c,b,vceraj,odigrana:true),3,0);
        var vrstice = await Lestvica.Ekipe(turnir,_baza);
        CollectionAssert.AreEqual(new[]{c,a,b},vrstice.Select(x=>Stevilo(x,"ekipaId")).ToArray());
    }
}
