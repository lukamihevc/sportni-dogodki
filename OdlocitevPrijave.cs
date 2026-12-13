using System.Security.Claims;
using Microsoft.Data.Sqlite;

public record OdlocitevZahteva(string? Odlocitev, string? Razlog);

public record OdlocitevOdgovor(long PrijavaId, string Status, string? RazlogZavrnitve);

/// <summary>UZ-24: Potrditev ali zavrnitev prijave (organizator).</summary>
public static class OdlocitevPrijave
{
    public const string Potrdi = "potrdi";
    public const string Zavrni = "zavrni";

    public static IEndpointRouteBuilder MapOdlocitevPrijave(this IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/api/tekmovanja/{tekmovanjeId:long}/prijave/{prijavaId:long}/odlocitev",
                OdlociAsync
            )
            .RequireAuthorization(p => p.RequireRole("organizator"));
        return app;
    }

    internal static async Task<IResult> OdlociAsync(
        long tekmovanjeId,
        long prijavaId,
        OdlocitevZahteva zahteva,
        ClaimsPrincipal user,
        Baza baza,
        CancellationToken ct
    )
    {
        var odlocitev = zahteva.Odlocitev?.Trim().ToLowerInvariant();
        if (odlocitev is not (Potrdi or Zavrni))
            return Pomoc.NapakaPolja("odlocitev", "Odločitev mora biti 'potrdi' ali 'zavrni'.");

        var potrjeno = odlocitev == Potrdi;
        var razlog = potrjeno ? null : zahteva.Razlog?.Trim();
        if (!potrjeno && string.IsNullOrEmpty(razlog))
            return Pomoc.NapakaPolja("razlog", "Ob zavrnitvi je razlog obvezen.");

        await using var connection = await baza.OdpriAsync(ct);
        await using var transakcija = (SqliteTransaction)
            await connection.BeginTransactionAsync(ct);

        var (napaka, tekmovanje) = await Pomoc.PreveriOrganizatorjaAsync(
            connection, transakcija, tekmovanjeId, user, ct
        );
        if (napaka is not null)
            return napaka;

        string trenutniStatus;
        long vodjaId;
        string nazivEkipe;
        await using (var cmd = Pomoc.Ukaz(connection, transakcija, """
            SELECT p.status, e.vodja_id, e.naziv
            FROM prijava_ekipe p
            JOIN ekipa e ON e.id = p.ekipa_id
            WHERE p.id = @p AND p.tekmovanje_id = @t;
            """))
        {
            cmd.Parameters.AddWithValue("@p", prijavaId);
            cmd.Parameters.AddWithValue("@t", tekmovanjeId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                return Pomoc.Napaka(StatusCodes.Status404NotFound, "Prijava ne obstaja.");

            trenutniStatus = r.GetString(0);
            vodjaId = r.GetInt64(1);
            nazivEkipe = r.GetString(2);
        }

        if (trenutniStatus != PrijavaEkipe.StatusVObdelavi)
            return Pomoc.Napaka(
                StatusCodes.Status409Conflict,
                "O tej prijavi je že bilo odločeno."
            );

        var novStatus = potrjeno ? PrijavaEkipe.StatusPotrjeno : PrijavaEkipe.StatusZavrnjeno;
        await using (var cmd = Pomoc.Ukaz(connection, transakcija, """
            UPDATE prijava_ekipe SET status = @s, razlog_zavrnitve = @r WHERE id = @p;
            """))
        {
            cmd.Parameters.AddWithValue("@s", novStatus);
            cmd.Parameters.AddWithValue("@r", (object?)razlog ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@p", prijavaId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // Obvestilo vodji ekipe o odločitvi
        var vsebina = potrjeno
            ? $"Prijava ekipe {nazivEkipe} na tekmovanje {tekmovanje!.Naziv} je potrjena."
            : $"Prijava ekipe {nazivEkipe} na tekmovanje {tekmovanje!.Naziv} je zavrnjena. Razlog: {razlog}";
        await Pomoc.DodajObvestiloAsync(connection, transakcija, vodjaId, vsebina, ct);

        await transakcija.CommitAsync(ct);

        return Results.Ok(new OdlocitevOdgovor(prijavaId, novStatus, razlog));
    }
}
