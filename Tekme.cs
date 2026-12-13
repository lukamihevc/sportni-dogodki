using System.Globalization;
using Microsoft.Data.Sqlite;

public record EkipaKratko(long Id, string Naziv);

public record TekmaOdgovor(
    long Id,
    long TekmovanjeId,
    string Tekmovanje,
    int Krog,
    EkipaKratko? Domaca,
    EkipaKratko? Gostujoca,
    DateTimeOffset? Zacetek,
    string? Datum,
    string? Ura,
    string? Lokacija,
    bool ProstKrog,
    bool Odigrana
);

/// <summary>
/// UZ-29: Prihajajoče tekme ekipe, UZ-30: Podrobnosti tekme,
/// ter javni pregled razporeda tekmovanja (UZ-27: spremembe so vidne v razporedu).
/// </summary>
public static class Tekme
{
    private const string IzbiraTekme = """
        SELECT t.id, t.tekmovanje_id, tm.naziv, t.krog,
               t.domaca_ekipa_id, d.naziv, t.gostujoca_ekipa_id, g.naziv,
               t.zacetek, t.lokacija, t.prost_krog, t.odigrana
        FROM tekma t
        JOIN tekmovanje tm ON tm.id = t.tekmovanje_id
        LEFT JOIN ekipa d ON d.id = t.domaca_ekipa_id
        LEFT JOIN ekipa g ON g.id = t.gostujoca_ekipa_id
        """;

    public static IEndpointRouteBuilder MapTekme(this IEndpointRouteBuilder app)
    {
        // Podrobnosti tekme in razpored sta javna (dostop brez prijave)
        app.MapGet("/api/tekme/{tekmaId:long}", PodrobnostiAsync);
        app.MapGet("/api/tekmovanja/{tekmovanjeId:long}/razpored", RazporedAsync);
        app.MapGet("/api/ekipe/{ekipaId:long}/tekme", PrihajajoceAsync)
            .RequireAuthorization();
        return app;
    }

    internal static async Task<IResult> PodrobnostiAsync(
        long tekmaId,
        Baza baza,
        CancellationToken ct
    )
    {
        await using var connection = await baza.OdpriAsync(ct);
        var tekma = await NaloziAsync(connection, tekmaId, ct);
        return tekma is null
            ? Pomoc.Napaka(StatusCodes.Status404NotFound, "Tekma ne obstaja.")
            : Results.Ok(tekma);
    }

    internal static async Task<IResult> RazporedAsync(
        long tekmovanjeId,
        Baza baza,
        CancellationToken ct
    )
    {
        await using var connection = await baza.OdpriAsync(ct);
        if (await Pomoc.NaloziTekmovanjeAsync(connection, null, tekmovanjeId, ct) is null)
            return Pomoc.Napaka(StatusCodes.Status404NotFound, "Tekmovanje ne obstaja.");

        return Results.Ok(await RazporedSeznamAsync(connection, tekmovanjeId, ct));
    }

    internal static async Task<IResult> PrihajajoceAsync(
        long ekipaId,
        Baza baza,
        CancellationToken ct
    )
    {
        await using var connection = await baza.OdpriAsync(ct);
        await using (var obstaja = Pomoc.Ukaz(
            connection,
            null,
            "SELECT COUNT(*) FROM ekipa WHERE id = @e;"
        ))
        {
            obstaja.Parameters.AddWithValue("@e", ekipaId);
            if (Convert.ToInt64(await obstaja.ExecuteScalarAsync(ct)) == 0)
                return Pomoc.Napaka(StatusCodes.Status404NotFound, "Ekipa ne obstaja.");
        }

        await using var cmd = Pomoc.Ukaz(connection, null, IzbiraTekme + """

            WHERE (t.domaca_ekipa_id = @e OR t.gostujoca_ekipa_id = @e)
              AND t.prost_krog = 0
              AND t.odigrana = 0
              AND t.zacetek IS NOT NULL;
            """);
        cmd.Parameters.AddWithValue("@e", ekipaId);

        // Primerjava in urejanje v C#, ker so časi shranjeni z različnimi zamiki (+01:00, Z)
        var zdaj = DateTimeOffset.UtcNow;
        var prihajajoce = (await BeriAsync(cmd, ct))
            .Where(t => t.Zacetek > zdaj)
            .OrderBy(t => t.Zacetek)
            .ToList();

        return Results.Ok(prihajajoce);
    }

    internal static async Task<TekmaOdgovor?> NaloziAsync(
        SqliteConnection connection,
        long tekmaId,
        CancellationToken ct
    )
    {
        await using var cmd = Pomoc.Ukaz(connection, null, IzbiraTekme + " WHERE t.id = @id;");
        cmd.Parameters.AddWithValue("@id", tekmaId);
        return (await BeriAsync(cmd, ct)).FirstOrDefault();
    }

    internal static async Task<List<TekmaOdgovor>> RazporedSeznamAsync(
        SqliteConnection connection,
        long tekmovanjeId,
        CancellationToken ct
    )
    {
        await using var cmd = Pomoc.Ukaz(
            connection,
            null,
            IzbiraTekme + " WHERE t.tekmovanje_id = @t ORDER BY t.krog, t.id;"
        );
        cmd.Parameters.AddWithValue("@t", tekmovanjeId);
        return await BeriAsync(cmd, ct);
    }

    private static async Task<List<TekmaOdgovor>> BeriAsync(
        SqliteCommand cmd,
        CancellationToken ct
    )
    {
        var seznam = new List<TekmaOdgovor>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            DateTimeOffset? zacetek = r.IsDBNull(8) ? null : Pomoc.Cas(r.GetString(8));
            seznam.Add(new TekmaOdgovor(
                r.GetInt64(0),
                r.GetInt64(1),
                r.GetString(2),
                r.GetInt32(3),
                Ekipa(r, 4),
                Ekipa(r, 6),
                zacetek,
                zacetek?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                zacetek?.ToString("HH:mm", CultureInfo.InvariantCulture),
                r.IsDBNull(9) ? null : r.GetString(9),
                r.GetInt64(10) != 0,
                r.GetInt64(11) != 0
            ));
        }
        return seznam;
    }

    private static EkipaKratko? Ekipa(SqliteDataReader r, int stolpec) =>
        r.IsDBNull(stolpec) ? null : new EkipaKratko(r.GetInt64(stolpec), r.GetString(stolpec + 1));
}
