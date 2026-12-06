using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.Data.Sqlite;

public static class OdstranjevanjeIgralcevVEkipo
{
    public static IEndpointRouteBuilder MapOdstranjevanjeIgralcevVEkipo(this IEndpointRouteBuilder app)
    {
        app.MapGet("/ekipe/{ekipaId:long}/igralci", PrikaziAsync)
            .RequireAuthorization(policy => policy.RequireRole("vodja"));
        app.MapDelete("/api/ekipe/{ekipaId:long}/igralci/{igralecId:long}", OdstraniAsync)
            .RequireAuthorization(policy => policy.RequireRole("vodja"));
        return app;
    }

    private static async Task<IResult> OdstraniAsync(long ekipaId, long igralecId, bool? potrjeno,
        ClaimsPrincipal uporabnik, Baza baza, CancellationToken ct)
    {
        var vodjaId = long.Parse(uporabnik.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        await using var transakcija = povezava.BeginTransaction();
        await using var ukaz = povezava.CreateCommand();
        ukaz.Transaction = transakcija;
        var napaka = await PreveriVodjoAsync(ukaz, ekipaId, vodjaId, ct);
        if (napaka is not null)
            return napaka;

        if (igralecId == vodjaId)
            return Results.Conflict(new { sporocilo = "Edinega vodje ekipe ni mogoče odstraniti." });
        if (potrjeno != true)
            return Results.BadRequest(new { sporocilo = "Potrdite odstranitev igralca." });

        ukaz.CommandText = "DELETE FROM igralec_ekipe WHERE ekipa_id = @ekipa AND uporabnik_id = @igralec;";
        ukaz.Parameters.AddWithValue("@igralec", igralecId);
        if (await ukaz.ExecuteNonQueryAsync(ct) == 0)
            return Results.NotFound(new { sporocilo = "Igralec ni član ekipe." });

        await transakcija.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> PrikaziAsync(long ekipaId, ClaimsPrincipal uporabnik, Baza baza, CancellationToken ct)
    {
        var vodjaId = long.Parse(uporabnik.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        await using var ukaz = povezava.CreateCommand();
        var napaka = await PreveriVodjoAsync(ukaz, ekipaId, vodjaId, ct);
        if (napaka is not null)
            return napaka;

        ukaz.CommandText = """
            SELECT uporabnik.id, uporabnik.ime, uporabnik.priimek, uporabnik.email
            FROM igralec_ekipe
            JOIN uporabnik ON uporabnik.id = igralec_ekipe.uporabnik_id
            WHERE igralec_ekipe.ekipa_id = @ekipa AND uporabnik.id <> @vodja
            ORDER BY uporabnik.priimek, uporabnik.ime, uporabnik.id;
            """;
        var seznam = new StringBuilder();
        await using var vrstica = await ukaz.ExecuteReaderAsync(ct);
        while (await vrstica.ReadAsync(ct))
        {
            var oznaka = HtmlEncoder.Default.Encode($"{vrstica.GetString(1)} {vrstica.GetString(2)} ({vrstica.GetString(3)})");
            seznam.AppendLine($"""<li>{oznaka} <button type="button" data-odstrani="{vrstica.GetInt64(0)}">Odstrani</button></li>""");
        }

        return Results.Content(Stran.Replace("<!-- igralci -->", seznam.ToString()), "text/html; charset=utf-8");
    }

    private static async Task<IResult?> PreveriVodjoAsync(SqliteCommand ukaz, long ekipaId, long vodjaId, CancellationToken ct)
    {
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
            return Results.NotFound(new { sporocilo = "Ekipa ne obstaja." });
        if ((long)dovoljenje == 0)
            return Results.Forbid();
        return null;
    }

    private const string Stran = """
        <!doctype html>
        <html lang="sl">
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Igralci ekipe</title>
        <h1>Igralci ekipe</h1>
        <ul><!-- igralci --></ul>
        <p role="status"></p>
        <script>
            const stanje = document.querySelector('[role=status]');
            document.querySelectorAll('button[data-odstrani]').forEach(gumb => {
                gumb.addEventListener('click', async () => {
                    if (!window.confirm('Ali želite odstraniti tega igralca iz ekipe?')) return;
                    gumb.disabled = true;
                    stanje.textContent = '';
                    try {
                        const pot = location.pathname.replace(/\/$/, '');
                        const odgovor = await fetch('/api' + pot + '/' + gumb.dataset.odstrani + '?potrjeno=true',
                            { method: 'DELETE' });
                        if (!odgovor.ok) throw new Error();
                        gumb.closest('li').remove();
                        stanje.textContent = 'Igralec je bil odstranjen.';
                    } catch {
                        stanje.textContent = 'Igralca ni bilo mogoče odstraniti.';
                    } finally {
                        gumb.disabled = false;
                    }
                });
            });
        </script>
        </html>
        """;
}
