namespace SportniDogodki.Tests;

[TestClass]
public class ZgodovinaTekemTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task NajnovejseNajprejInFilter()
    {
        await Pripravi();
        await Vnos(tekma,1,0);
        var drugi = await TekmovanjeAsync();
        org = drugi.Organizator;
        await Vnos(await TekmaAsync(drugi.Tekmovanje,b,a,vceraj.AddDays(-2),odigrana:true),0,1);
        Assert.IsEmpty(await ZgodovinaTekem.Prikazi(c,null,_baza));
        var vse = await ZgodovinaTekem.Prikazi(a,null,_baza);
        Assert.HasCount(2,vse);
        Assert.AreEqual(tekma,Stevilo(vse[0],"tekmaId"));
        Assert.AreEqual(tekma,Stevilo((await ZgodovinaTekem.Prikazi(a,turnir,_baza)).Single(),"tekmaId"));
    }
}
