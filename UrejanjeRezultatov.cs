using Microsoft.Data.Sqlite;
using System.Security.Claims;
using static VnosRezultatov;

public static class UrejanjeRezultatov
{
    internal static Task<IResult> Uredi(long id, Izid izid, ClaimsPrincipal user, Baza baza, TimeProvider ura) =>
        Shrani(id, izid, true, user, baza, ura);

    internal static void Zabelezi(SqliteConnection db, SqliteTransaction tx, long id,
        long oseba, DateTimeOffset zdaj, Izid izid)
    {
        // Po spremembi izida je treba znova potrditi celoten seznam strelcev.
        using var cmd = Ukaz(db, tx, """
            INSERT INTO popravek(tekma_id, uporabnik_id, cas, prej, potem)
            SELECT tekma_id,@p1,@p2,domaci||':'||gosti,@p3 FROM rezultat
            WHERE tekma_id=@p0 AND domaci||':'||gosti<>@p3;
            DELETE FROM strelec WHERE tekma_id=@p0 AND changes()>0;
            """, id, oseba, zdaj.ToString("O"), $"{izid.Domaci}:{izid.Gosti}");
        cmd.ExecuteNonQuery();
    }
}
