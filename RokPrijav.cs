using System.Security.Claims;

public record RokPrijavZahteva(DateTimeOffset? RokPrijav);

public record RokPrijavOdgovor(
    long TekmovanjeId,
    DateTimeOffset RokPrijav,
    DateTimeOffset DatumZacetka
);

/// <summary>
/// UZ-25: Nastavitev roka prijav (organizator).
/// Samodejno zapiranje po roku preverja PrijavaEkipe.
/// </summary>
public static class RokPrijav
{
    public static IEndpointRouteBuilder MapRokPrijav(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/tekmovanja/{tekmovanjeId:long}/rok-prijav", NastaviAsync)
            .RequireAuthorization(p => p.RequireRole("organizator"));
        return app;
    }

    internal static async Task<IResult> NastaviAsync(
        long tekmovanjeId,
        RokPrijavZahteva zahteva,
        ClaimsPrincipal user,
        Baza baza,
        CancellationToken ct
    )
    {
        if (zahteva.RokPrijav is not { } rok)
            return Pomoc.NapakaPolja("rokPrijav", "Rok prijav je obvezen.");

        await using var connection = await baza.OdpriAsync(ct);
        var (napaka, tekmovanje) = await Pomoc.PreveriOrganizatorjaAsync(
            connection, null, tekmovanjeId, user, ct
        );
        if (napaka is not null)
            return napaka;

        if (rok > tekmovanje!.DatumZacetka)
            return Pomoc.Napaka(
                StatusCodes.Status400BadRequest,
                "Rok prijav ne sme biti po začetku tekmovanja."
            );

        await using (var cmd = Pomoc.Ukaz(
            connection,
            null,
            "UPDATE tekmovanje SET rok_prijav = @r WHERE id = @t;"
        ))
        {
            cmd.Parameters.AddWithValue("@r", rok.ToString("O"));
            cmd.Parameters.AddWithValue("@t", tekmovanjeId);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        return Results.Ok(new RokPrijavOdgovor(tekmovanjeId, rok, tekmovanje.DatumZacetka));
    }
}
