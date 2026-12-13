using System.Security.Claims;
using Microsoft.Data.Sqlite;

public record SistemZahteva(string? Sistem);

public record SistemOdgovor(long TekmovanjeId, string Sistem);

/// <summary>UZ-28: Določitev sistema tekmovanja (liga ali izločanje).</summary>
public static class SistemTekmovanja
{
    public const string Liga = "liga";
    public const string Izlocanje = "izlocanje";

    public static IEndpointRouteBuilder MapSistemTekmovanja(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/tekmovanja/{tekmovanjeId:long}/sistem", NastaviAsync)
            .RequireAuthorization(p => p.RequireRole("organizator"));
        return app;
    }

    internal static async Task<IResult> NastaviAsync(
        long tekmovanjeId,
        SistemZahteva zahteva,
        ClaimsPrincipal user,
        Baza baza,
        CancellationToken ct
    )
    {
        var sistem = zahteva.Sistem?.Trim().ToLowerInvariant();
        if (sistem is not (Liga or Izlocanje))
            return Pomoc.NapakaPolja("sistem", "Sistem mora biti 'liga' ali 'izlocanje'.");

        await using var connection = await baza.OdpriAsync(ct);
        await using var transakcija = (SqliteTransaction)
            await connection.BeginTransactionAsync(ct);

        var (napaka, _) = await Pomoc.PreveriOrganizatorjaAsync(
            connection, transakcija, tekmovanjeId, user, ct
        );
        if (napaka is not null)
            return napaka;

        if (await Pomoc.ImaRazporedAsync(connection, transakcija, tekmovanjeId, ct))
            return Pomoc.Napaka(
                StatusCodes.Status409Conflict,
                "Sistema tekmovanja po ustvarjenem razporedu ni mogoče spremeniti."
            );

        await using (var cmd = Pomoc.Ukaz(
            connection,
            transakcija,
            "UPDATE tekmovanje SET sistem = @s WHERE id = @t;"
        ))
        {
            cmd.Parameters.AddWithValue("@s", sistem);
            cmd.Parameters.AddWithValue("@t", tekmovanjeId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await transakcija.CommitAsync(ct);

        return Results.Ok(new SistemOdgovor(tekmovanjeId, sistem));
    }
}
