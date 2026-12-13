using System.Security.Claims;

public record DodajanjeIgralcaZahteva(string? Email);
public record ClanEkipeOdgovor(long EkipaId, long UporabnikId, string Email);
public record ObvestiloOClanstvu(long EkipaId, string NazivEkipe, string DodanUtc, string Sporocilo);

public static class DodajanjeIgralcevVEkipo
{
    public static IEndpointRouteBuilder MapDodajanjeIgralcevVEkipo(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ekipe/{ekipaId:long}/igralci", DodajAsync)
            .RequireAuthorization(policy => policy.RequireRole("vodja"));
        app.MapGet("/api/uporabniki/obvestila", PreberiObvestilaAsync).RequireAuthorization();
        return app;
    }

    private static async Task<IResult> DodajAsync(long ekipaId, DodajanjeIgralcaZahteva zahteva,
        ClaimsPrincipal uporabnik, Baza baza, TimeProvider ura, CancellationToken ct)
    {
        var email = zahteva.Email?.Trim().ToLowerInvariant();
        if (email is null || !RegistracijaUporabnika.JeVeljavenEmail(email))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = ["Vnesite veljaven e-poštni naslov igralca."]
            });

        var vodjaId = long.Parse(uporabnik.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        await using var transakcija = povezava.BeginTransaction();
        await using var ukaz = povezava.CreateCommand();
        ukaz.Transaction = transakcija;
        ukaz.Parameters.AddWithValue("@ekipa", ekipaId);
        ukaz.Parameters.AddWithValue("@vodja", vodjaId);
        ukaz.CommandText = """
            SELECT vodja_id = @vodja AND EXISTS (
                SELECT 1 FROM uporabnik WHERE id = @vodja AND vloga = 'vodja'
            )
            FROM ekipa WHERE id = @ekipa;
            """;
        var dovoljenje = await ukaz.ExecuteScalarAsync(ct);
        if (dovoljenje is null)
            return Results.NotFound(new { sporocilo = "Ekipa ne obstaja." });
        if ((long)dovoljenje == 0)
            return Results.Forbid();

        ukaz.CommandText = "SELECT id FROM uporabnik WHERE email = @email;";
        ukaz.Parameters.AddWithValue("@email", email);
        var igralec = await ukaz.ExecuteScalarAsync(ct);
        if (igralec is null)
            return Results.NotFound(new { sporocilo = "Uporabnik s tem e-poštnim naslovom ne obstaja." });

        var igralecId = (long)igralec;
        ukaz.CommandText = """
            INSERT INTO igralec_ekipe (ekipa_id, uporabnik_id, dodan_utc)
            VALUES (@ekipa, @igralec, @dodan)
            ON CONFLICT (ekipa_id, uporabnik_id) DO NOTHING;
            """;
        ukaz.Parameters.AddWithValue("@igralec", igralecId);
        ukaz.Parameters.AddWithValue("@dodan", ura.GetUtcNow().ToString("O"));
        if (await ukaz.ExecuteNonQueryAsync(ct) == 0)
            return Results.Conflict(new { sporocilo = "Uporabnik je že član ekipe." });

        await transakcija.CommitAsync(ct);
        return Results.Created((string?)null, new ClanEkipeOdgovor(ekipaId, igralecId, email));
    }

    private static async Task<IResult> PreberiObvestilaAsync(
        ClaimsPrincipal uporabnik, Baza baza, CancellationToken ct)
    {
        var id = long.Parse(uporabnik.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = """
            SELECT ekipa.id, ekipa.naziv, igralec_ekipe.dodan_utc
            FROM igralec_ekipe JOIN ekipa ON ekipa.id = igralec_ekipe.ekipa_id
            WHERE igralec_ekipe.uporabnik_id = @id
            ORDER BY igralec_ekipe.dodan_utc DESC, ekipa.id DESC;
            """;
        ukaz.Parameters.AddWithValue("@id", id);

        var obvestila = new List<ObvestiloOClanstvu>();
        await using var vrstica = await ukaz.ExecuteReaderAsync(ct);
        while (await vrstica.ReadAsync(ct))
        {
            var naziv = vrstica.GetString(1);
            obvestila.Add(new ObvestiloOClanstvu(vrstica.GetInt64(0), naziv, vrstica.GetString(2),
                $"Dodani ste bili v ekipo {naziv}."));
        }
        return Results.Ok(obvestila);
    }
}
