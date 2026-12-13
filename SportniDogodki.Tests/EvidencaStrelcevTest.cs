namespace SportniDogodki.Tests;

[TestClass]
public class EvidencaStrelcevTest : OsnovaRezultatov
{
    [TestMethod]
    public async Task KontrolaClanstvaInVsoteZaVsakoEkipo()
    {
        await Pripravi();
        long x = await UporabnikAsync("tekmovalec"), y = await UporabnikAsync("tekmovalec");
        await SkalarAsync("INSERT INTO igralec_ekipe VALUES(@a,@x,'danes'),(@b,@y,'danes')",("@a",a),("@b",b),("@x",x),("@y",y));
        async Task<int?> Vpisi(params Strelec[] s) => Status(await EvidencaStrelcev.Vpisi(tekma,s,Uporabnik(org),_baza));
        Assert.AreEqual(404,await Vpisi());
        await Vnos(tekma,3,1);
        Assert.IsInstanceOfType<Microsoft.AspNetCore.Http.HttpResults.ForbidHttpResult>(
            await EvidencaStrelcev.Vpisi(tekma,[],Uporabnik(x),_baza));
        Assert.AreEqual(400,await Vpisi(new(a,x,2),new(b,y,2)));
        Assert.AreEqual(400,await Vpisi(new(a,x,3),new(b,y,2)));
        Assert.AreEqual(400,await Vpisi(new(c,x,3),new(b,y,1)));
        Assert.AreEqual(204,await Vpisi(new(a,x,3),new(b,y,1)));
        Assert.AreEqual(400,await Vpisi(new(a,x,3),new(b,org,1)));
        var lista = await EvidencaStrelcev.Seznam(turnir,_baza);
        Assert.HasCount(2,lista);
        Assert.AreEqual(x,Stevilo(lista[0],"igralecId"));
        Assert.AreEqual(3L,Stevilo(lista[0],"goli"));
        await UrejanjeRezultatov.Uredi(tekma,new(0,0),Uporabnik(org),_baza,ura);
        Assert.IsEmpty(await EvidencaStrelcev.Seznam(turnir,_baza));
    }
}
