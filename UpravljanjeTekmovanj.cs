using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;

public record UstvariTekmovanjeZahteva(
    string? Naziv,
    string? Sport,
    string? VrstaTekmovanja,
    string? Datum,
    string? Ura,
    string? Lokacija,
    int? MaxEkip,
    string? Pravila,
    string? Pogoji
);

public static class UpravljanjeTekmovanj
{
    public static IEndpointRouteBuilder MapUpravljanjeTekmovanj(
        this IEndpointRouteBuilder app
    )
    {
        app.MapPost("/api/tekmovanja", UstvariAsync)
            .RequireAuthorization(p => p.RequireRole("organizator"));

        app.MapPut("/api/tekmovanja/{id:long}", UrediAsync)
            .RequireAuthorization(p => p.RequireRole("organizator"));

        app.MapDelete("/api/tekmovanja/{id:long}", IzbrisiAsync)
            .RequireAuthorization(p => p.RequireRole("organizator"));

        app.MapGet("/api/tekmovanja", PregledAsync);

        return app;
    }

    private static async Task<IResult> UstvariAsync(
        UstvariTekmovanjeZahteva zahteva,
        Baza baza,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(zahteva.Naziv) ||
            string.IsNullOrWhiteSpace(zahteva.Sport) ||
            string.IsNullOrWhiteSpace(zahteva.VrstaTekmovanja) ||
            string.IsNullOrWhiteSpace(zahteva.Datum) ||
            string.IsNullOrWhiteSpace(zahteva.Ura) ||
            string.IsNullOrWhiteSpace(zahteva.Lokacija) ||
            string.IsNullOrWhiteSpace(zahteva.Pravila) ||
            string.IsNullOrWhiteSpace(zahteva.Pogoji) ||
            zahteva.MaxEkip is null or <= 0)
        {
            return Results.BadRequest(new
            {
                sporocilo = "Vsi podatki so obvezni, največje število ekip pa mora biti večje od 0."
            });
        }

        if (!DateOnly.TryParse(zahteva.Datum, out _) ||
            !TimeOnly.TryParse(zahteva.Ura, out _))
        {
            return Results.BadRequest(new
            {
                sporocilo = "Datum ali ura nista v pravilni obliki."
            });
        }

        await using var connection = await baza.OdpriAsync(ct);
        await using var command = connection.CreateCommand();

        command.CommandText = """
            INSERT INTO tekmovanje
            (naziv, max_ekip, status, sport, vrsta_tekmovanja,
             datum, ura, lokacija, pravila, pogoji)
            VALUES
            (@naziv, @maxEkip, 'odprto', @sport, @vrsta,
             @datum, @ura, @lokacija, @pravila, @pogoji)
            RETURNING id;
            """;

        command.Parameters.AddWithValue("@naziv", zahteva.Naziv.Trim());
        command.Parameters.AddWithValue("@maxEkip", zahteva.MaxEkip.Value);
        command.Parameters.AddWithValue("@sport", zahteva.Sport.Trim());
        command.Parameters.AddWithValue("@vrsta", zahteva.VrstaTekmovanja.Trim());
        command.Parameters.AddWithValue("@datum", zahteva.Datum);
        command.Parameters.AddWithValue("@ura", zahteva.Ura);
        command.Parameters.AddWithValue("@lokacija", zahteva.Lokacija.Trim());
        command.Parameters.AddWithValue("@pravila", zahteva.Pravila.Trim());
        command.Parameters.AddWithValue("@pogoji", zahteva.Pogoji.Trim());

        var id = Convert.ToInt64(await command.ExecuteScalarAsync(ct));

        return Results.Created(
            $"/api/tekmovanja/{id}",
            new
            {
                id,
                naziv = zahteva.Naziv,
                sport = zahteva.Sport,
                vrstaTekmovanja = zahteva.VrstaTekmovanja,
                datum = zahteva.Datum,
                ura = zahteva.Ura,
                lokacija = zahteva.Lokacija,
                maxEkip = zahteva.MaxEkip,
                pravila = zahteva.Pravila,
                pogoji = zahteva.Pogoji,
                status = "odprto"
            }
        );
    }
    private static async Task<IResult> UrediAsync(
    long id,
    UstvariTekmovanjeZahteva zahteva,
    Baza baza,
    CancellationToken ct
)
{
    if (string.IsNullOrWhiteSpace(zahteva.Naziv) ||
        string.IsNullOrWhiteSpace(zahteva.Sport) ||
        string.IsNullOrWhiteSpace(zahteva.VrstaTekmovanja) ||
        string.IsNullOrWhiteSpace(zahteva.Datum) ||
        string.IsNullOrWhiteSpace(zahteva.Ura) ||
        string.IsNullOrWhiteSpace(zahteva.Lokacija) ||
        string.IsNullOrWhiteSpace(zahteva.Pravila) ||
        string.IsNullOrWhiteSpace(zahteva.Pogoji) ||
        zahteva.MaxEkip is null or <= 0)
    {
        return Results.BadRequest(new
        {
            sporocilo = "Vsi podatki so obvezni, največje število ekip pa mora biti večje od 0."
        });
    }

    if (!DateOnly.TryParse(zahteva.Datum, out _) ||
        !TimeOnly.TryParse(zahteva.Ura, out _))
    {
        return Results.BadRequest(new
        {
            sporocilo = "Datum ali ura nista v pravilni obliki."
        });
    }

    await using var connection = await baza.OdpriAsync(ct);
    await using var transakcija = connection.BeginTransaction();

    await using var preveri = connection.CreateCommand();
    preveri.Transaction = transakcija;
    preveri.CommandText = """
        SELECT COUNT(*) FROM tekmovanje WHERE id = @id;
        """;
    preveri.Parameters.AddWithValue("@id", id);

    if (Convert.ToInt64(await preveri.ExecuteScalarAsync(ct)) == 0)
    {
        return Results.NotFound(new
        {
            sporocilo = "Tekmovanje ne obstaja."
        });
    }

    await using var prijave = connection.CreateCommand();
    prijave.Transaction = transakcija;
    prijave.CommandText = """
        SELECT COUNT(*) FROM prijava_ekipe
        WHERE tekmovanje_id = @id
        AND status <> 'Zavrnjena';
        """;
    prijave.Parameters.AddWithValue("@id", id);

    var steviloPrijav =
        Convert.ToInt64(await prijave.ExecuteScalarAsync(ct));

    if (zahteva.MaxEkip.Value < steviloPrijav)
    {
        return Results.Conflict(new
        {
            sporocilo = "Največje število ekip ne sme biti manjše od števila obstoječih prijav."
        });
    }

    await using var command = connection.CreateCommand();
    command.Transaction = transakcija;

    command.CommandText = """
        UPDATE tekmovanje
        SET naziv = @naziv,
            sport = @sport,
            vrsta_tekmovanja = @vrsta,
            datum = @datum,
            ura = @ura,
            lokacija = @lokacija,
            max_ekip = @maxEkip,
            pravila = @pravila,
            pogoji = @pogoji
        WHERE id = @id;
        """;

    command.Parameters.AddWithValue("@id", id);
    command.Parameters.AddWithValue("@naziv", zahteva.Naziv.Trim());
    command.Parameters.AddWithValue("@sport", zahteva.Sport.Trim());
    command.Parameters.AddWithValue("@vrsta", zahteva.VrstaTekmovanja.Trim());
    command.Parameters.AddWithValue("@datum", zahteva.Datum);
    command.Parameters.AddWithValue("@ura", zahteva.Ura);
    command.Parameters.AddWithValue("@lokacija", zahteva.Lokacija.Trim());
    command.Parameters.AddWithValue("@maxEkip", zahteva.MaxEkip.Value);
    command.Parameters.AddWithValue("@pravila", zahteva.Pravila.Trim());
    command.Parameters.AddWithValue("@pogoji", zahteva.Pogoji.Trim());

    await command.ExecuteNonQueryAsync(ct);
    await transakcija.CommitAsync(ct);

    return Results.Ok(new
    {
        id,
        naziv = zahteva.Naziv.Trim(),
        sport = zahteva.Sport.Trim(),
        vrstaTekmovanja = zahteva.VrstaTekmovanja.Trim(),
        datum = zahteva.Datum,
        ura = zahteva.Ura,
        lokacija = zahteva.Lokacija.Trim(),
        maxEkip = zahteva.MaxEkip.Value,
        pravila = zahteva.Pravila.Trim(),
        pogoji = zahteva.Pogoji.Trim()
    });
}

private static async Task<IResult> IzbrisiAsync(
    long id,
    Baza baza,
    CancellationToken ct
)
{
    await using var connection = await baza.OdpriAsync(ct);
    await using var transakcija = connection.BeginTransaction();

    await using var preveri = connection.CreateCommand();
    preveri.Transaction = transakcija;
    preveri.CommandText = """
        SELECT COUNT(*) FROM tekmovanje
        WHERE id = @id;
        """;

    preveri.Parameters.AddWithValue("@id", id);

    if (Convert.ToInt64(await preveri.ExecuteScalarAsync(ct)) == 0)
    {
        return Results.NotFound(new
        {
            sporocilo = "Tekmovanje ne obstaja."
        });
    }

    await using var prijave = connection.CreateCommand();
    prijave.Transaction = transakcija;
    prijave.CommandText = """
        SELECT COUNT(*) FROM prijava_ekipe
        WHERE tekmovanje_id = @id;
        """;

    prijave.Parameters.AddWithValue("@id", id);

    if (Convert.ToInt64(await prijave.ExecuteScalarAsync(ct)) > 0)
    {
        return Results.Conflict(new
        {
            sporocilo = "Dogodka s prijavljenimi ekipami ni mogoče izbrisati."
        });
    }

    await using var command = connection.CreateCommand();
    command.Transaction = transakcija;
    command.CommandText = """
        DELETE FROM tekmovanje
        WHERE id = @id;
        """;

    command.Parameters.AddWithValue("@id", id);

    await command.ExecuteNonQueryAsync(ct);
    await transakcija.CommitAsync(ct);

    return Results.NoContent();
}
private static async Task<IResult> PregledAsync(
    [FromQuery] string? iskanje,
    [FromQuery] string? sport,
    [FromQuery] string? vrstaTekmovanja,
    [FromQuery] string? lokacija,
    [FromQuery] string? datum,
    Baza baza,
    CancellationToken ct
)
{
    await using var connection = await baza.OdpriAsync(ct);
    await using var command = connection.CreateCommand();

    command.CommandText = """
        SELECT id, naziv, sport, vrsta_tekmovanja,
               datum, ura, lokacija, max_ekip,
               pravila, pogoji, status
        FROM tekmovanje
        WHERE status = 'odprto'
        """;

    if (!string.IsNullOrWhiteSpace(iskanje))
    {
        command.CommandText += " AND naziv LIKE @iskanje";
        command.Parameters.AddWithValue(
            "@iskanje", "%" + iskanje.Trim() + "%"
        );
    }

    if (!string.IsNullOrWhiteSpace(sport))
    {
        command.CommandText += " AND sport = @sport COLLATE NOCASE";
        command.Parameters.AddWithValue("@sport", sport.Trim());
    }

    if (!string.IsNullOrWhiteSpace(vrstaTekmovanja))
    {
        command.CommandText += " AND vrsta_tekmovanja = @vrsta COLLATE NOCASE";
        command.Parameters.AddWithValue("@vrsta", vrstaTekmovanja.Trim());
    }

    if (!string.IsNullOrWhiteSpace(lokacija))
    {
        command.CommandText += " AND lokacija LIKE @lokacija";
        command.Parameters.AddWithValue(
            "@lokacija", "%" + lokacija.Trim() + "%"
        );
    }

    if (!string.IsNullOrWhiteSpace(datum))
    {
        if (!DateOnly.TryParseExact(
            datum, "yyyy-MM-dd", out _))
        {
            return Results.BadRequest(new
            {
                sporocilo = "Datum mora biti v obliki yyyy-MM-dd."
            });
        }

        command.CommandText += " AND datum = @datum";
        command.Parameters.AddWithValue("@datum", datum);
    }

    command.CommandText += " ORDER BY datum ASC, ura ASC, id ASC;";

    var dogodki = new List<object>();

    await using var reader = await command.ExecuteReaderAsync(ct);

    while (await reader.ReadAsync(ct))
    {
        dogodki.Add(new
        {
            id = reader.GetInt64(0),
            naziv = reader.GetString(1),
            sport = reader.GetString(2),
            vrstaTekmovanja = reader.GetString(3),
            datum = reader.GetString(4),
            ura = reader.GetString(5),
            lokacija = reader.GetString(6),
            maxEkip = reader.GetInt64(7),
            pravila = reader.GetString(8),
            pogoji = reader.GetString(9),
            status = reader.GetString(10)
        });
    }

    return Results.Ok(dogodki);
}

   
}
