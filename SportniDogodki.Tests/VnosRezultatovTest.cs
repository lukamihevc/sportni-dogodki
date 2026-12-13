namespace SportniDogodki.Tests;

[TestClass]
public class VnosRezultatovTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task VnosZahtevaOrganizatorjaInOdigranoTekmo()
    {
        await Pripravi(odigrana: false);
        var user = Uporabnik(org);
        var izid = new Izid(3,1);
        Assert.AreEqual(404, Status(await VnosRezultatov.Potrdi(-1,user,_baza,ura)));
        var prihodnja = await TekmaAsync(turnir,a,b,vceraj.AddDays(3));
        Assert.AreEqual(409, Status(await VnosRezultatov.Potrdi(prihodnja,user,_baza,ura)));
        Assert.AreEqual(409, Status(await VnosRezultatov.Vnesi(tekma,izid,user,_baza,ura)));
        Assert.AreEqual(204, Status(await VnosRezultatov.Potrdi(tekma,user,_baza,ura)));
        Assert.IsInstanceOfType<Microsoft.AspNetCore.Http.HttpResults.ForbidHttpResult>(
            await VnosRezultatov.Vnesi(tekma,izid,Uporabnik(org+1),_baza,ura));
        Assert.AreEqual(400, Status(await VnosRezultatov.Vnesi(tekma,new(-1,1),user,_baza,ura)));
        await Vnos(tekma,3,1);
        Assert.AreEqual(409, Status(await VnosRezultatov.Vnesi(tekma,izid,user,_baza,ura)));
        Assert.AreEqual(409, Status(await UrejanjeTekme.UrediAsync(tekma,new(null,b,a,null),user,_baza,Ct)));
    }
}
