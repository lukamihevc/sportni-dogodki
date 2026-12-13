using System.Security.Claims;
using Microsoft.Data.Sqlite;

/// <summary>Ena vrstica razporeda pred vnosom v bazo.</summary>
public sealed record ParTekme(int Krog, long? Domaca, long? Gostujoca, bool ProstKrog);

/// <summary>Algoritma za ligaški sistem in sistem izločanja (UZ-26, UZ-28).</summary>
public static class GeneratorRazporeda
{
    /// <summary>
    /// Vsak z vsakim (krožna metoda). Pri lihem številu ekip se doda "prazna" ekipa:
    /// kdor je v krogu v paru z njo, ima prost krog. Vsaka ekipa igra največ enkrat na krog.
    /// </summary>
    public static List<ParTekme> Liga(IReadOnlyList<long> ekipe)
    {
        var seznam = ekipe.Select(e => (long?)e).ToList();
        if (seznam.Count % 2 == 1)
            seznam.Add(null);

        var n = seznam.Count;
        var tekme = new List<ParTekme>();
        for (var k = 0; k < n - 1; k++)
        {
            for (var i = 0; i < n / 2; i++)
            {
                var a = seznam[i];
                var b = seznam[n - 1 - i];
                if (a is null || b is null)
                    tekme.Add(new ParTekme(k + 1, a ?? b, null, true));
                else if (k % 2 == 0)
                    tekme.Add(new ParTekme(k + 1, a, b, false));
                else
                    tekme.Add(new ParTekme(k + 1, b, a, false)); // menjava domačih/gostov
            }

            // Rotacija: prva ekipa ostane na mestu, zadnja se premakne na drugo mesto
            var zadnja = seznam[n - 1];
            seznam.RemoveAt(n - 1);
            seznam.Insert(1, zadnja);
        }
        return tekme;
    }

    /// <summary>
    /// Drevo parov. Velikost drevesa je najmanjša potenca števila 2 >= število ekip;
    /// manjkajoča mesta so prosti krogi za najvišje nosilce, ki samodejno napredujejo.
    /// Ekipe v kasnejših krogih so neznane (NULL), dokler tekme niso odigrane.
    /// </summary>
    public static List<ParTekme> Izlocanje(IReadOnlyList<long> ekipe)
    {
        var velikost = 1;
        while (velikost < ekipe.Count)
            velikost *= 2;

        var tekme = new List<ParTekme>();
        var napredujejo = new List<long?>();
        for (var i = 0; i < velikost / 2; i++)
        {
            var nasprotnik = velikost - 1 - i;
            if (nasprotnik < ekipe.Count)
            {
                tekme.Add(new ParTekme(1, ekipe[i], ekipe[nasprotnik], false));
                napredujejo.Add(null); // zmagovalec še ni znan
            }
            else
            {
                tekme.Add(new ParTekme(1, ekipe[i], null, true));
                napredujejo.Add(ekipe[i]); // napreduje brez igre
            }
        }

        for (var krog = 2; napredujejo.Count > 1; krog++)
        {
            var naslednji = new List<long?>();
            for (var i = 0; i < napredujejo.Count; i += 2)
            {
                tekme.Add(new ParTekme(krog, napredujejo[i], napredujejo[i + 1], false));
                naslednji.Add(null);
            }
            napredujejo = naslednji;
        }
        return tekme;
    }
}

/// <summary>UZ-26: Samodejno ustvarjanje razporeda tekem iz potrjenih ekip.</summary>
public static class Razpored
{
    public static IEndpointRouteBuilder MapRazpored(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/tekmovanja/{tekmovanjeId:long}/razpored", UstvariAsync)
            .RequireAuthorization(p => p.RequireRole("organizator"));
        return app;
    }

    internal static async Task<IResult> UstvariAsync(
        long tekmovanjeId,
        ClaimsPrincipal user,
        Baza baza,
        CancellationToken ct
    )
    {
        await using var connection = await baza.OdpriAsync(ct);
        await using var transakcija = (SqliteTransaction)
            await connection.BeginTransactionAsync(ct);

        var (napaka, tekmovanje) = await Pomoc.PreveriOrganizatorjaAsync(
            connection, transakcija, tekmovanjeId, user, ct
        );
        if (napaka is not null)
            return napaka;

        if (await Pomoc.ImaRazporedAsync(connection, transakcija, tekmovanjeId, ct))
            return Pomoc.Napaka(
                StatusCodes.Status409Conflict,
                "Razpored za to tekmovanje je že ustvarjen."
            );

        var ekipe = new List<long>();
        await using (var cmd = Pomoc.Ukaz(connection, transakcija, """
            SELECT ekipa_id FROM prijava_ekipe
            WHERE tekmovanje_id = @t AND status = @s
            ORDER BY datum_prijave, id;
            """))
        {
            cmd.Parameters.AddWithValue("@t", tekmovanjeId);
            cmd.Parameters.AddWithValue("@s", PrijavaEkipe.StatusPotrjeno);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                ekipe.Add(r.GetInt64(0));
        }

        if (ekipe.Count < 2)
            return Pomoc.Napaka(
                StatusCodes.Status409Conflict,
                "Za razpored sta potrebni vsaj dve potrjeni ekipi."
            );

        var pari = tekmovanje!.Sistem == SistemTekmovanja.Izlocanje
            ? GeneratorRazporeda.Izlocanje(ekipe)
            : GeneratorRazporeda.Liga(ekipe);

        // Vsak krog je en dan; tekme v krogu si sledijo v razmiku TrajanjeTekme,
        // zato nobena ekipa nima dveh tekem hkrati.
        var stevecVKrogu = new Dictionary<int, int>();
        foreach (var par in pari)
        {
            string? zacetek = null;
            if (!par.ProstKrog)
            {
                var zaporedna = stevecVKrogu.GetValueOrDefault(par.Krog);
                stevecVKrogu[par.Krog] = zaporedna + 1;
                zacetek = tekmovanje.DatumZacetka
                    .AddDays(par.Krog - 1)
                    .Add(Pomoc.TrajanjeTekme * zaporedna)
                    .ToString("O");
            }

            await using var vnos = Pomoc.Ukaz(connection, transakcija, """
                INSERT INTO tekma
                  (tekmovanje_id, krog, domaca_ekipa_id, gostujoca_ekipa_id, zacetek, prost_krog)
                VALUES (@t, @k, @d, @g, @z, @p);
                """);
            vnos.Parameters.AddWithValue("@t", tekmovanjeId);
            vnos.Parameters.AddWithValue("@k", par.Krog);
            vnos.Parameters.AddWithValue("@d", (object?)par.Domaca ?? DBNull.Value);
            vnos.Parameters.AddWithValue("@g", (object?)par.Gostujoca ?? DBNull.Value);
            vnos.Parameters.AddWithValue("@z", (object?)zacetek ?? DBNull.Value);
            vnos.Parameters.AddWithValue("@p", par.ProstKrog ? 1 : 0);
            await vnos.ExecuteNonQueryAsync(ct);
        }

        await transakcija.CommitAsync(ct);

        return Results.Created(
            $"/api/tekmovanja/{tekmovanjeId}/razpored",
            await Tekme.RazporedSeznamAsync(connection, tekmovanjeId, ct)
        );
    }
}
