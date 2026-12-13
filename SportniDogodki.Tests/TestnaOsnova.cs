using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SportniDogodki.Tests;

/// <summary>Skupna priprava baze in pomožne metode za teste UZ-23 do UZ-30.</summary>
public abstract class TestnaOsnova
{
    protected string _pot = null!;
    protected Baza _baza = null!;

    protected static readonly CancellationToken Ct = CancellationToken.None;

    [TestInitialize]
    public async Task PripraviBazo()
    {
        _pot = Path.Combine(Path.GetTempPath(), $"test_{GetType().Name}_{Guid.NewGuid()}.db");
        _baza = new Baza($"Data Source={_pot}");
        await _baza.InicializirajAsync();
    }

    [TestCleanup]
    public void PocistiBazo()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_pot))
            File.Delete(_pot);
    }

    // ---------- Rezultati ----------

    protected static ClaimsPrincipal Uporabnik(long id) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "test"));

    protected static int? Status(IResult r) => ((IStatusCodeHttpResult)r).StatusCode;

    protected static string? Sporocilo(IResult r) =>
        ((ProblemHttpResult)r).ProblemDetails.Detail;

    protected static T Vrednost<T>(IResult r) => (T)((IValueHttpResult)r).Value!;

    // ---------- Podatki ----------

    protected Task<long> UporabnikAsync(string vloga = "vodja") =>
        PrijavaEkipeTests.DodajUporabnikaAsync(_baza, vloga);

    protected async Task<(long Organizator, long Tekmovanje)> TekmovanjeAsync(
        int maxEkip = 8,
        DateTimeOffset? rokPrijav = null,
        DateTimeOffset? datumZacetka = null,
        string sistem = "liga"
    )
    {
        var organizator = await UporabnikAsync("organizator");
        var tekmovanje = await PrijavaEkipeTests.DodajTekmovanjeAsync(
            _baza,
            maxEkip: maxEkip,
            rokPrijav: rokPrijav,
            organizatorId: organizator,
            datumZacetka: datumZacetka,
            sistem: sistem
        );
        return (organizator, tekmovanje);
    }

    /// <summary>Nova ekipa z novim vodjo, prijavljena na tekmovanje s podanim statusom.</summary>
    protected async Task<(long Vodja, long Ekipa, long Prijava)> PrijavljenaEkipaAsync(
        long tekmovanje,
        string status = PrijavaEkipe.StatusVObdelavi
    )
    {
        var vodja = await UporabnikAsync();
        var ekipa = await PrijavaEkipeTests.DodajEkipoAsync(_baza, vodja);
        var prijava = await PrijavaEkipeTests.DodajPrijavoAsync(_baza, ekipa, tekmovanje, status);
        return (vodja, ekipa, prijava);
    }

    protected async Task<List<long>> PotrjeneEkipeAsync(long tekmovanje, int stevilo)
    {
        var ekipe = new List<long>();
        for (var i = 0; i < stevilo; i++)
            ekipe.Add((await PrijavljenaEkipaAsync(tekmovanje, PrijavaEkipe.StatusPotrjeno)).Ekipa);
        return ekipe;
    }

    protected Task<long> TekmaAsync(
        long tekmovanje,
        long? domaca,
        long? gostujoca,
        DateTimeOffset? zacetek,
        string? lokacija = null,
        bool odigrana = false,
        bool prostKrog = false
    ) =>
        SkalarAsync(
            """
            INSERT INTO tekma (tekmovanje_id, krog, domaca_ekipa_id, gostujoca_ekipa_id,
                               zacetek, lokacija, prost_krog, odigrana)
            VALUES (@t, 1, @d, @g, @z, @l, @p, @o)
            RETURNING id;
            """,
            ("@t", tekmovanje),
            ("@d", domaca),
            ("@g", gostujoca),
            ("@z", zacetek?.ToString("O")),
            ("@l", lokacija),
            ("@p", prostKrog ? 1 : 0),
            ("@o", odigrana ? 1 : 0)
        );

    protected async Task<long> SkalarAsync(
        string sql,
        params (string Ime, object? Vrednost)[] parametri
    )
    {
        await using var conn = await _baza.OdpriAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (ime, vrednost) in parametri)
            cmd.Parameters.AddWithValue(ime, vrednost ?? DBNull.Value);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    protected async Task<string?> BesediloAsync(string sql, long id)
    {
        await using var conn = await _baza.OdpriAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("@id", id);
        return await cmd.ExecuteScalarAsync() as string;
    }

    protected async Task<List<string>> ObvestilaAsync(long uporabnikId)
    {
        var rezultat = await Obvestila.SeznamAsync(Uporabnik(uporabnikId), _baza, Ct);
        return Vrednost<List<ObvestiloOdgovor>>(rezultat).Select(o => o.Vsebina).ToList();
    }
}
