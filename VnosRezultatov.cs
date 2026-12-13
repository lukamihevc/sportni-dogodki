using Microsoft.Data.Sqlite;
using System.Security.Claims;

public record Izid([property: System.Text.Json.Serialization.JsonRequired] int Domaci,
    [property: System.Text.Json.Serialization.JsonRequired] int Gosti);
public static class VnosRezultatov
{
    public static void MapRezultati(this IEndpointRouteBuilder app)
    {
        var tekme = app.MapGroup("/api/tekme/{id:long}").RequireAuthorization(p => p.RequireRole("organizator"));
        tekme.MapPut("/odigrana", Potrdi);
        tekme.MapPost("/rezultat", Vnesi);
        tekme.MapPut("/rezultat", UrejanjeRezultatov.Uredi);
        tekme.MapPut("/strelci", EvidencaStrelcev.Vpisi);
        var turnir = app.MapGroup("/api/tekmovanja/{id:long}");
        turnir.MapGet("/rezultati", ZakljuceneTekme.Seznam);
        turnir.MapGet("/lestvica", Lestvica.Ekipe);
        turnir.MapGet("/zmagovalec", Zmagovalec.Prikazi);
        turnir.MapGet("/strelci", EvidencaStrelcev.Seznam);
        app.MapGet("/api/ekipe/{id:long}/statistika", StatistikaEkipe.Prikazi);
        app.MapGet("/api/ekipe/{id:long}/zgodovina", ZgodovinaTekem.Prikazi);
        app.MapPut("/api/obvestila/{id:long}/prebrano", ObvestilaTekem.Preberi).RequireAuthorization();
    }

    internal static SqliteCommand Ukaz(SqliteConnection db, SqliteTransaction? tx,
        string sql, params object[] vrednosti)
    {
        var cmd = Pomoc.Ukaz(db, tx, sql);
        for (int i = 0; i < vrednosti.Length; i++)
            cmd.Parameters.AddWithValue($"@p{i}", vrednosti[i]);
        return cmd;
    }

    internal static Task<IResult> Potrdi(long id, ClaimsPrincipal user, Baza baza, TimeProvider ura) =>
        Shrani(id, null, false, user, baza, ura);

    internal static Task<IResult> Vnesi(long id, Izid izid, ClaimsPrincipal user, Baza baza, TimeProvider ura) =>
        Shrani(id, izid, false, user, baza, ura);

    internal static async Task<IResult> Shrani(long id, Izid? izid, bool popravek,
        ClaimsPrincipal user, Baza baza, TimeProvider ura)
    {
        await using var db = await baza.OdpriAsync();
        using var tx = db.BeginTransaction();
        using var cmd = Ukaz(db, tx, """
            SELECT v.organizator_id, v.sistem, t.odigrana, t.zacetek, r.domaci
            FROM tekma t JOIN tekmovanje v ON v.id=t.tekmovanje_id
            LEFT JOIN rezultat r ON r.tekma_id=t.id
            WHERE t.id=@p0 AND t.prost_krog=0 AND t.domaca_ekipa_id IS NOT NULL
              AND t.gostujoca_ekipa_id IS NOT NULL
            """, id);
        using var row = cmd.ExecuteReader();
        if (!row.Read()) return Results.NotFound();
        var oseba = Pomoc.UporabnikId(user);
        if (row.GetInt64(0) != oseba) return Results.Forbid();
        var zdaj = ura.GetUtcNow();
        if (row.IsDBNull(3) || Pomoc.Cas(row.GetString(3)) > zdaj) return Results.Conflict();
        bool odigrana = row.GetBoolean(2), obstaja = !row.IsDBNull(4);
        bool izlocanje = row.GetString(1) == "izlocanje";
        row.Close();
        if (izid == null)
        {
            using var potrdi = Ukaz(db, tx, "UPDATE tekma SET odigrana=1 WHERE id=@p0", id);
            potrdi.ExecuteNonQuery();
            tx.Commit();
            return Results.NoContent();
        }
        if (!odigrana || obstaja != popravek) return Results.Conflict();
        if (izid.Domaci < 0 || izid.Gosti < 0 || (izlocanje && izid.Domaci == izid.Gosti))
            return Results.BadRequest();
        if (popravek)
            UrejanjeRezultatov.Zabelezi(db, tx, id, oseba, zdaj, izid);
        using var shrani = Ukaz(db, tx, """
            INSERT INTO rezultat VALUES(@p0,@p1,@p2)
            ON CONFLICT(tekma_id) DO UPDATE SET domaci=@p1, gosti=@p2
            """, id, izid.Domaci, izid.Gosti);
        shrani.ExecuteNonQuery();
        ObvestilaTekem.Poslji(db, tx, id, izid, zdaj);
        tx.Commit();
        return Results.Ok(izid);
    }
}
