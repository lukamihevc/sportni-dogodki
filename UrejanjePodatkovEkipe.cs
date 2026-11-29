using System.Security.Claims;

public record UrejanjePodatkovEkipeZahteva(string? Naziv, string? Sport = null, string? Logotip = null);

public static class UrejanjePodatkovEkipe
{
    public static IEndpointRouteBuilder MapUrejanjePodatkovEkipe(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/ekipe/{ekipaId:long}", UrediAsync).RequireAuthorization(p => p.RequireRole("vodja"));
        return app;
    }

    private static async Task<IResult> UrediAsync(
        long ekipaId, UrejanjePodatkovEkipeZahteva zahteva, ClaimsPrincipal uporabnik, Baza baza, CancellationToken ct)
    {
        var naziv = zahteva.Naziv?.Trim();
        var sport = zahteva.Sport?.Trim();
        var napake = UstvarjanjeEkipe.ValidirajPodatke(naziv, sport, zahteva.Logotip);
        if (napake.Count > 0)
            return Results.ValidationProblem(napake);

        var vodjaId = long.Parse(uporabnik.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        povezava.CreateCollation("naziv_ekipe", StringComparer.OrdinalIgnoreCase.Compare);
        await using var transakcija = povezava.BeginTransaction();
        await using var ukaz = povezava.CreateCommand();
        ukaz.Transaction = transakcija;
        ukaz.CommandText = """
            SELECT vodja_id = @vodja AND EXISTS (
                SELECT 1 FROM uporabnik WHERE id = @vodja AND vloga = 'vodja'
            )
            FROM ekipa WHERE id = @ekipa;
            """;
        ukaz.Parameters.AddWithValue("@ekipa", ekipaId);
        ukaz.Parameters.AddWithValue("@vodja", vodjaId);
        var dovoljenje = await ukaz.ExecuteScalarAsync(ct);
        if (dovoljenje is null)
            return Results.NotFound();
        if ((long)dovoljenje == 0)
            return Results.Forbid();

        ukaz.CommandText = """
            UPDATE ekipa
            SET naziv = @naziv, sport = COALESCE(@sport, sport), logotip = COALESCE(@logotip, logotip)
            WHERE id = @ekipa AND NOT EXISTS (
                SELECT 1 FROM ekipa WHERE id <> @ekipa AND trim(naziv) = @naziv COLLATE naziv_ekipe
            );
            """;
        ukaz.Parameters.AddWithValue("@naziv", naziv!);
        ukaz.Parameters.AddWithValue("@sport", (object?)sport ?? DBNull.Value);
        ukaz.Parameters.AddWithValue("@logotip", (object?)zahteva.Logotip ?? DBNull.Value);
        if (await ukaz.ExecuteNonQueryAsync(ct) == 0)
            return Results.Conflict(new { sporocilo = "Ekipa s tem nazivom že obstaja." });

        await transakcija.CommitAsync(ct);
        return Results.NoContent();
    }
}
