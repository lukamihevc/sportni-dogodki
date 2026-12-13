using System.Security.Claims;

public record UstvarjanjeEkipeZahteva(string? Naziv, string? Sport, string? Logotip = null);

public record UstvarjanjeEkipeOdgovor(long Id, string Naziv, string Sport, string? Logotip, long VodjaId);

public static class UstvarjanjeEkipe
{
    private const int NajvecjiLogotip = 5 * 1024 * 1024;

    public static IEndpointRouteBuilder MapUstvarjanjeEkipe(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ekipe", UstvariAsync).RequireAuthorization(p => p.RequireRole("vodja"));
        return app;
    }

    private static async Task<IResult> UstvariAsync(
        UstvarjanjeEkipeZahteva zahteva, ClaimsPrincipal uporabnik, Baza baza, CancellationToken ct)
    {
        var naziv = zahteva.Naziv?.Trim();
        var sport = zahteva.Sport?.Trim();
        var napake = ValidirajPodatke(naziv, sport ?? "", zahteva.Logotip);
        if (napake.Count > 0)
            return Results.ValidationProblem(napake);

        var vodjaId = long.Parse(uporabnik.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        povezava.CreateCollation("naziv_ekipe", StringComparer.OrdinalIgnoreCase.Compare);
        await using var transakcija = povezava.BeginTransaction();
        await using var ukaz = povezava.CreateCommand();
        ukaz.Transaction = transakcija;
        ukaz.Parameters.AddWithValue("@vodja", vodjaId);
        ukaz.CommandText = "SELECT 1 FROM uporabnik WHERE id = @vodja AND vloga = 'vodja';";
        if (await ukaz.ExecuteScalarAsync(ct) is null)
            return Results.Forbid();

        // Transakcija z zaklepom pisanja prepreči, da bi dve sočasni zahtevi ustvarili isti naziv.
        ukaz.CommandText = """
            INSERT INTO ekipa (naziv, sport, logotip, vodja_id)
            SELECT @naziv, @sport, @logotip, @vodja
            WHERE NOT EXISTS (SELECT 1 FROM ekipa WHERE trim(naziv) = @naziv COLLATE naziv_ekipe)
            RETURNING id;
            """;
        ukaz.Parameters.AddWithValue("@naziv", naziv!);
        ukaz.Parameters.AddWithValue("@sport", sport!);
        ukaz.Parameters.AddWithValue("@logotip", (object?)zahteva.Logotip ?? DBNull.Value);
        if (await ukaz.ExecuteScalarAsync(ct) is not long id)
            return Results.Conflict(new { sporocilo = "Ekipa s tem nazivom že obstaja." });

        await transakcija.CommitAsync(ct);
        return Results.Created((string?)null, new UstvarjanjeEkipeOdgovor(id, naziv!, sport!, zahteva.Logotip, vodjaId));
    }

    internal static Dictionary<string, string[]> ValidirajPodatke(string? naziv, string? sport, string? logotip)
    {
        var napake = new Dictionary<string, string[]>();
        if (naziv is not { Length: >= 1 and <= 100 })
            napake["naziv"] = ["Naziv ekipe mora imeti od 1 do 100 znakov."];
        if (sport is not null && sport.Length is < 1 or > 100)
            napake["sport"] = ["Šport mora imeti od 1 do 100 znakov."];
        if (logotip is not null && !JeVeljavenLogotip(logotip))
            napake["logotip"] = ["Logotip mora biti slika JPG ali PNG do 5 MB v obliki data URI."];
        return napake;
    }

    private static bool JeVeljavenLogotip(string logotip)
    {
        var locilo = logotip.IndexOf(',');
        var imeDatoteke = locilo < 0 ? null : logotip.AsSpan(0, locilo) switch
        {
            "data:image/jpeg;base64" => "logo.jpg",
            "data:image/png;base64" => "logo.png",
            _ => null
        };
        if (imeDatoteke is null)
            return false;

        var zapis = logotip.AsSpan(locilo + 1);
        if (zapis.Length > ((NajvecjiLogotip + 2) / 3) * 4)
            return false;

        var vsebina = new byte[zapis.Length / 4 * 3];
        return Convert.TryFromBase64Chars(zapis, vsebina, out var dolzina)
            && dolzina <= NajvecjiLogotip
            && UrejanjeUporabniskegaProfila.TipSlike(imeDatoteke, vsebina.AsSpan(0, dolzina)) is not null;
    }
}
