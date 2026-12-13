using System.Security.Claims;

public record UrejanjeTekmeZahteva(
    DateTimeOffset? Zacetek,
    long? DomacaEkipaId,
    long? GostujocaEkipaId,
    string? Lokacija
);

public record UrejanjeTekmeOdgovor(TekmaOdgovor Tekma, List<string> Opozorila);

/// <summary>
/// UZ-27: Ročno urejanje termina, para ali lokacije tekme (organizator).
/// Polja, ki niso podana (null), ostanejo nespremenjena; prazna lokacija ("") jo odstrani.
/// Prekrivanje tekem iste ekipe sprememb ne prepreči, vrne pa opozorilo.
/// </summary>
public static class UrejanjeTekme
{
    public static IEndpointRouteBuilder MapUrejanjeTekme(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/tekme/{tekmaId:long}", UrediAsync)
            .RequireAuthorization(p => p.RequireRole("organizator"));
        return app;
    }

    internal static async Task<IResult> UrediAsync(
        long tekmaId,
        UrejanjeTekmeZahteva zahteva,
        ClaimsPrincipal user,
        Baza baza,
        CancellationToken ct
    )
    {
        await using var connection = await baza.OdpriAsync(ct);

        var tekma = await Tekme.NaloziAsync(connection, tekmaId, ct);
        if (tekma is null)
            return Pomoc.Napaka(StatusCodes.Status404NotFound, "Tekma ne obstaja.");

        var (napaka, _) = await Pomoc.PreveriOrganizatorjaAsync(
            connection, null, tekma.TekmovanjeId, user, ct
        );
        if (napaka is not null)
            return napaka;

        if (tekma.Odigrana) return Results.Conflict();
        if (tekma.ProstKrog)
            return Pomoc.Napaka(
                StatusCodes.Status409Conflict,
                "Prostega kroga ni mogoče urejati."
            );

        var domaca = zahteva.DomacaEkipaId ?? tekma.Domaca?.Id;
        var gostujoca = zahteva.GostujocaEkipaId ?? tekma.Gostujoca?.Id;
        var zacetek = zahteva.Zacetek ?? tekma.Zacetek;
        var lokacija = zahteva.Lokacija?.Trim() ?? tekma.Lokacija;
        if (lokacija == "")
            lokacija = null;

        if (domaca is not null && domaca == gostujoca)
            return Pomoc.Napaka(
                StatusCodes.Status400BadRequest,
                "Ekipa ne more igrati sama s sabo."
            );

        foreach (var ekipa in new[] { zahteva.DomacaEkipaId, zahteva.GostujocaEkipaId })
        {
            if (ekipa is not null
                && !await Pomoc.JePotrjenaAsync(connection, tekma.TekmovanjeId, ekipa.Value, ct))
                return Pomoc.Napaka(
                    StatusCodes.Status400BadRequest,
                    $"Ekipa {ekipa} ni potrjena za to tekmovanje."
                );
        }

        await using (var cmd = Pomoc.Ukaz(connection, null, """
            UPDATE tekma
            SET domaca_ekipa_id = @d, gostujoca_ekipa_id = @g, zacetek = @z, lokacija = @l
            WHERE id = @id AND odigrana = 0;
            """))
        {
            cmd.Parameters.AddWithValue("@d", (object?)domaca ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@g", (object?)gostujoca ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@z", (object?)zacetek?.ToString("O") ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@l", (object?)lokacija ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@id", tekmaId);
            if (await cmd.ExecuteNonQueryAsync(ct) == 0) return Results.Conflict();
        }

        // Opozorila: druge tekme istih ekip, ki se časovno prekrivajo s to tekmo
        var opozorila = new List<string>();
        if (zacetek is { } cas)
        {
            var razpored = await Tekme.RazporedSeznamAsync(connection, tekma.TekmovanjeId, ct);
            opozorila = razpored
                .Where(t => t.Id != tekmaId
                    && t.Zacetek is not null
                    && (t.Zacetek.Value - cas).Duration() < Pomoc.TrajanjeTekme)
                .SelectMany(t => new[] { t.Domaca, t.Gostujoca }
                    .OfType<EkipaKratko>()
                    .Where(e => e.Id == domaca || e.Id == gostujoca)
                    .Select(e =>
                        $"Ekipa {e.Naziv} ima ob {t.Datum} {t.Ura} že tekmo #{t.Id}."))
                .ToList();
        }

        var posodobljena = await Tekme.NaloziAsync(connection, tekmaId, ct);
        return Results.Ok(new UrejanjeTekmeOdgovor(posodobljena!, opozorila));
    }
}
