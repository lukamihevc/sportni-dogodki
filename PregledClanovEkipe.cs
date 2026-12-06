using System.Security.Claims;

public record ClanEkipeZaPregled(long UporabnikId, string Ime, string Priimek, string Vloga, bool JeVodja);

public static class PregledClanovEkipe
{
    public static IEndpointRouteBuilder MapPregledClanovEkipe(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/ekipe/{ekipaId:long}/igralci", PreberiAsync).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> PreberiAsync(long ekipaId, ClaimsPrincipal uporabnik, Baza baza, CancellationToken ct)
    {
        var uporabnikId = long.Parse(uporabnik.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = """
            WITH dostopna_ekipa AS (
                SELECT id, vodja_id FROM ekipa
                WHERE id = @ekipa AND (vodja_id = @uporabnik OR EXISTS (
                    SELECT 1 FROM igralec_ekipe WHERE ekipa_id = @ekipa AND uporabnik_id = @uporabnik
                ))
            ), clani AS (
                SELECT vodja_id AS uporabnik_id, 1 AS je_vodja FROM dostopna_ekipa
                UNION ALL
                SELECT igralec.uporabnik_id, 0
                FROM dostopna_ekipa AS ekipa
                JOIN igralec_ekipe AS igralec ON igralec.ekipa_id = ekipa.id
                WHERE igralec.uporabnik_id <> ekipa.vodja_id
            )
            SELECT uporabnik.id, uporabnik.ime, uporabnik.priimek, uporabnik.vloga, clani.je_vodja
            FROM clani
            JOIN uporabnik ON uporabnik.id = clani.uporabnik_id
            ORDER BY clani.je_vodja DESC, uporabnik.priimek, uporabnik.ime, uporabnik.id;
            """;
        ukaz.Parameters.AddWithValue("@ekipa", ekipaId);
        ukaz.Parameters.AddWithValue("@uporabnik", uporabnikId);

        var clani = new List<ClanEkipeZaPregled>();
        await using var vrstica = await ukaz.ExecuteReaderAsync(ct);
        while (await vrstica.ReadAsync(ct))
        {
            clani.Add(new ClanEkipeZaPregled(vrstica.GetInt64(0), vrstica.GetString(1),
                vrstica.GetString(2), vrstica.GetString(3), vrstica.GetBoolean(4)));
        }

        return clani.Count == 0 ? Results.NotFound() : Results.Ok(clani);
    }
}
