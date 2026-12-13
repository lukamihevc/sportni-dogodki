public static class ZgodovinaTekem
{
    internal static Task<List<Dictionary<string, object?>>> Prikazi(long id, long? tekmovanjeId, Baza baza) =>
        ZakljuceneTekme.Preberi(baza, """
            SELECT * FROM izidi WHERE @p0 IN (domacaId,gostujocaId)
            AND (@p1 IS NULL OR tekmovanjeId=@p1)
            ORDER BY julianday(zacetek) DESC, tekmaId DESC
            """, id, (object?)tekmovanjeId ?? DBNull.Value);
}
