namespace SportniDogodki.Tests;

public abstract class OsnovaRezultatov : TestnaOsnova
{
    protected long org, turnir, a, b, c, tekma;
    protected DateTimeOffset vceraj = DateTimeOffset.UtcNow.AddDays(-1);
    protected TimeProvider ura = TimeProvider.System;

    protected async Task Pripravi(string sistem = "liga", bool odigrana = true)
    {
        (org, turnir) = await TekmovanjeAsync(sistem: sistem);
        var ekipe = await PotrjeneEkipeAsync(turnir, 3);
        (a, b, c) = (ekipe[0], ekipe[1], ekipe[2]);
        tekma = await TekmaAsync(turnir, a, b, vceraj, odigrana: odigrana);
    }

    protected async Task Vnos(long id, int x, int y) =>
        Assert.AreEqual(200, Status(await VnosRezultatov.Vnesi(id, new(x,y), Uporabnik(org), _baza, ura)));

    protected static long Stevilo(Dictionary<string,object?> row, string key) => Convert.ToInt64(row[key]);
}
