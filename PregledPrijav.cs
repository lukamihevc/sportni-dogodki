using System.Security.Claims;

public record PrijavaPregled(
    long Id,
    long EkipaId,
    string NazivEkipe,
    string DatumPrijave,
    string Status,
    string? RazlogZavrnitve
);

public record PregledPrijavOdgovor(
    long TekmovanjeId,
    string Naziv,
    int SteviloPrijavljenih,
    long MaxEkip,
    string Zasedenost,
    List<PrijavaPregled> Prijave
);

/// <summary>UZ-23: Pregled prijavljenih ekip (organizator).</summary>
public static class PregledPrijav
{
    public static IEndpointRouteBuilder MapPregledPrijav(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tekmovanja/{tekmovanjeId:long}/prijave", PregledAsync)
            .RequireAuthorization(p => p.RequireRole("organizator"));
        return app;
    }

    internal static async Task<IResult> PregledAsync(
        long tekmovanjeId,
        ClaimsPrincipal user,
        Baza baza,
        CancellationToken ct
    )
    {
        await using var connection = await baza.OdpriAsync(ct);
        var (napaka, tekmovanje) = await Pomoc.PreveriOrganizatorjaAsync(
            connection, null, tekmovanjeId, user, ct
        );
        if (napaka is not null)
            return napaka;

        var prijave = new List<PrijavaPregled>();
        await using (var cmd = Pomoc.Ukaz(connection, null, """
            SELECT p.id, p.ekipa_id, e.naziv, p.datum_prijave, p.status, p.razlog_zavrnitve
            FROM prijava_ekipe p
            JOIN ekipa e ON e.id = p.ekipa_id
            WHERE p.tekmovanje_id = @t
            ORDER BY p.datum_prijave, p.id;
            """))
        {
            cmd.Parameters.AddWithValue("@t", tekmovanjeId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                prijave.Add(new PrijavaPregled(
                    r.GetInt64(0),
                    r.GetInt64(1),
                    r.GetString(2),
                    r.GetString(3),
                    r.GetString(4),
                    r.IsDBNull(5) ? null : r.GetString(5)
                ));
            }
        }

        // Zavrnjene prijave ne zasedajo mesta (enako kot pri prijavi ekipe)
        var stevilo = prijave.Count(p => p.Status != PrijavaEkipe.StatusZavrnjeno);

        return Results.Ok(new PregledPrijavOdgovor(
            tekmovanje!.Id,
            tekmovanje.Naziv,
            stevilo,
            tekmovanje.MaxEkip,
            $"{stevilo}/{tekmovanje.MaxEkip}",
            prijave
        ));
    }
}
