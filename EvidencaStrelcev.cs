using System.Security.Claims;
using static VnosRezultatov;

public record Strelec(long EkipaId, long IgralecId, int Goli);

public static class EvidencaStrelcev
{
    internal static async Task<IResult> Vpisi(long id, Strelec[] strelci, ClaimsPrincipal user, Baza baza)
    {
        await using var db = await baza.OdpriAsync();
        using var tx = db.BeginTransaction();
        using var cmd = Ukaz(db, tx, """
            SELECT v.organizator_id,i.domacaId,i.gostujocaId,i.domaci,i.gosti
            FROM izidi i JOIN tekmovanje v ON v.id=i.tekmovanjeId WHERE i.tekmaId=@p0
            """, id);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return Results.NotFound();
        if (r.GetInt64(0) != Pomoc.UporabnikId(user)) return Results.Forbid();
        long d = r.GetInt64(1), g = r.GetInt64(2);
        if (strelci.Any(s => s == null || s.Goli <= 0 || (s.EkipaId != d && s.EkipaId != g))
            || strelci.DistinctBy(s => s.IgralecId).Count() != strelci.Length
            || strelci.Where(s => s.EkipaId == d).Sum(s => (long)s.Goli) != r.GetInt64(3)
            || strelci.Where(s => s.EkipaId == g).Sum(s => (long)s.Goli) != r.GetInt64(4))
            return Results.BadRequest();
        r.Close();
        using var brisi = Ukaz(db, tx, "DELETE FROM strelec WHERE tekma_id=@p0", id);
        brisi.ExecuteNonQuery();
        foreach (var s in strelci)
        {
            using var dodaj = Ukaz(db, tx, """
                INSERT INTO strelec SELECT @p0,@p1,@p2,@p3 FROM igralec_ekipe
                WHERE ekipa_id=@p1 AND uporabnik_id=@p2
                """, id, s.EkipaId, s.IgralecId, s.Goli);
            if (dodaj.ExecuteNonQuery() != 1) return Results.BadRequest();
        }
        tx.Commit();
        return Results.NoContent();
    }

    internal static Task<List<Dictionary<string, object?>>> Seznam(long id, Baza baza) =>
        ZakljuceneTekme.Preberi(baza, """
            SELECT u.id AS igralecId, u.ime,u.priimek,SUM(s.goli) AS goli FROM strelec s
            JOIN uporabnik u ON u.id=s.igralec_id JOIN izidi i ON i.tekmaId=s.tekma_id
            WHERE i.tekmovanjeId=@p0 GROUP BY u.id ORDER BY goli DESC,u.id
            """, id);
}
