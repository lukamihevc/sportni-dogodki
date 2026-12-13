using System.Globalization;
using System.Security.Claims;
using Microsoft.Data.Sqlite;

public sealed record TekmovanjeInfo(
    long Id,
    string Naziv,
    long MaxEkip,
    string Status,
    DateTimeOffset RokPrijav,
    DateTimeOffset DatumZacetka,
    string Sistem,
    long OrganizatorId
);

/// <summary>Skupne metode za endpointe tekmovanj, prijav in tekem.</summary>
internal static class Pomoc
{
    /// <summary>Tekmi iste ekipe se prekrivata, če sta začetka manj kot toliko narazen.</summary>
    public static readonly TimeSpan TrajanjeTekme = TimeSpan.FromHours(2);

    public static IResult Napaka(int status, string sporocilo) =>
        Results.Problem(detail: sporocilo, statusCode: status);

    public static IResult NapakaPolja(string polje, string sporocilo) =>
        Results.ValidationProblem(
            new Dictionary<string, string[]> { [polje] = [sporocilo] }
        );

    public static long UporabnikId(ClaimsPrincipal user) =>
        long.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public static DateTimeOffset Cas(string vrednost) =>
        DateTimeOffset.Parse(vrednost, CultureInfo.InvariantCulture);

    public static SqliteCommand Ukaz(
        SqliteConnection connection,
        SqliteTransaction? transakcija,
        string sql
    )
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = transakcija;
        cmd.CommandText = sql;
        return cmd;
    }

    public static async Task<TekmovanjeInfo?> NaloziTekmovanjeAsync(
        SqliteConnection connection,
        SqliteTransaction? transakcija,
        long tekmovanjeId,
        CancellationToken ct
    )
    {
        await using var cmd = Ukaz(connection, transakcija, """
            SELECT id, naziv, max_ekip, status, rok_prijav, datum_zacetka,
                   sistem, organizator_id
            FROM tekmovanje
            WHERE id = @id;
            """);
        cmd.Parameters.AddWithValue("@id", tekmovanjeId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return null;

        return new TekmovanjeInfo(
            r.GetInt64(0),
            r.GetString(1),
            r.GetInt64(2),
            r.GetString(3),
            Cas(r.GetString(4)),
            Cas(r.GetString(5)),
            r.GetString(6),
            r.GetInt64(7)
        );
    }

    /// <summary>
    /// Naloži tekmovanje in preveri, da ga organizira prijavljeni uporabnik.
    /// Vrne napako (404/403) ali tekmovanje.
    /// </summary>
    public static async Task<(IResult? Napaka, TekmovanjeInfo? Tekmovanje)>
        PreveriOrganizatorjaAsync(
            SqliteConnection connection,
            SqliteTransaction? transakcija,
            long tekmovanjeId,
            ClaimsPrincipal user,
            CancellationToken ct
        )
    {
        var tekmovanje = await NaloziTekmovanjeAsync(connection, transakcija, tekmovanjeId, ct);
        if (tekmovanje is null)
            return (Napaka(StatusCodes.Status404NotFound, "Tekmovanje ne obstaja."), null);

        if (tekmovanje.OrganizatorId != UporabnikId(user))
            return (
                Napaka(StatusCodes.Status403Forbidden, "Tega tekmovanja ne organizirate."),
                null
            );

        return (null, tekmovanje);
    }

    public static async Task<bool> ImaRazporedAsync(
        SqliteConnection connection,
        SqliteTransaction? transakcija,
        long tekmovanjeId,
        CancellationToken ct
    )
    {
        await using var cmd = Ukaz(
            connection,
            transakcija,
            "SELECT EXISTS (SELECT 1 FROM tekma WHERE tekmovanje_id = @t);"
        );
        cmd.Parameters.AddWithValue("@t", tekmovanjeId);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public static async Task<bool> JePotrjenaAsync(
        SqliteConnection connection,
        long tekmovanjeId,
        long ekipaId,
        CancellationToken ct
    )
    {
        await using var cmd = Ukaz(connection, null, """
            SELECT COUNT(*) FROM prijava_ekipe
            WHERE tekmovanje_id = @t AND ekipa_id = @e AND status = @s;
            """);
        cmd.Parameters.AddWithValue("@t", tekmovanjeId);
        cmd.Parameters.AddWithValue("@e", ekipaId);
        cmd.Parameters.AddWithValue("@s", PrijavaEkipe.StatusPotrjeno);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    public static async Task DodajObvestiloAsync(
        SqliteConnection connection,
        SqliteTransaction? transakcija,
        long uporabnikId,
        string vsebina,
        CancellationToken ct
    )
    {
        await using var cmd = Ukaz(connection, transakcija, """
            INSERT INTO obvestilo (uporabnik_id, vsebina, ustvarjeno)
            VALUES (@u, @v, @c);
            """);
        cmd.Parameters.AddWithValue("@u", uporabnikId);
        cmd.Parameters.AddWithValue("@v", vsebina);
        cmd.Parameters.AddWithValue("@c", DateTime.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
