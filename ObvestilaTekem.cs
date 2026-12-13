using Microsoft.Data.Sqlite;
using System.Security.Claims;
using static VnosRezultatov;

public static class ObvestilaTekem
{
    // Sprožilec poskrbi, da se termin in obvestila shranijo v isti transakciji.
    internal const string Termin = """
        CREATE TRIGGER IF NOT EXISTS obvesti_termin AFTER UPDATE OF zacetek ON tekma
        WHEN julianday(NEW.zacetek) IS NOT julianday(OLD.zacetek)
        BEGIN
            INSERT INTO obvestilo(uporabnik_id,vsebina,ustvarjeno)
            SELECT DISTINCT oseba,'Nov termin tekme #'||NEW.id||': '||NEW.zacetek,
                   strftime('%Y-%m-%dT%H:%M:%fZ','now') FROM udelezeni
            WHERE ekipa IN (NEW.domaca_ekipa_id,NEW.gostujoca_ekipa_id);
        END;
        """;

    internal static void Poslji(SqliteConnection db, SqliteTransaction tx, long id, Izid izid, DateTimeOffset zdaj)
    {
        using var cmd = Ukaz(db, tx, """
            INSERT INTO obvestilo(uporabnik_id,vsebina,ustvarjeno)
            SELECT DISTINCT oseba,@p1,@p2 FROM udelezeni JOIN tekma
            ON ekipa IN (domaca_ekipa_id,gostujoca_ekipa_id) WHERE id=@p0
            """, id, $"Rezultat tekme #{id}: {izid.Domaci}:{izid.Gosti}", zdaj.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    internal static async Task<IResult> Preberi(long id, ClaimsPrincipal user, Baza baza)
    {
        await using var db = await baza.OdpriAsync();
        using var cmd = Ukaz(db, null,
            "UPDATE obvestilo SET prebrano=1 WHERE id=@p0 AND uporabnik_id=@p1", id, Pomoc.UporabnikId(user));
        return cmd.ExecuteNonQuery() == 1 ? Results.NoContent() : Results.NotFound();
    }
}
