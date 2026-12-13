public static class Zmagovalec
{
    internal static async Task<IResult> Prikazi(long id, Baza baza)
    {
        // Prosti krogi ne potrebujejo izida. Vsi ostali pari morajo imeti rezultat.
        var vrstice = await ZakljuceneTekme.Preberi(baza, $"""
            WITH liga AS ({Lestvica.Razvrstitev} LIMIT 1),
            finale AS (SELECT CASE WHEN domaci>gosti THEN domacaId ELSE gostujocaId END AS zmagal
                       FROM izidi WHERE tekmovanjeId=@p0 ORDER BY krog DESC LIMIT 1)
            SELECT e.id AS ekipaId, e.naziv FROM tekmovanje v JOIN ekipa e
            ON e.id=CASE WHEN v.sistem='liga' THEN (SELECT ekipaId FROM liga)
                         ELSE (SELECT zmagal FROM finale) END
            WHERE v.id=@p0 AND EXISTS (SELECT 1 FROM izidi WHERE tekmovanjeId=@p0)
              AND NOT EXISTS (SELECT 1 FROM tekma t LEFT JOIN rezultat r ON r.tekma_id=t.id
                  WHERE t.tekmovanje_id=@p0 AND t.prost_krog=0 AND r.tekma_id IS NULL)
            """, id);
        return vrstice.Count == 0 ? Results.NoContent() : Results.Ok(vrstice[0]);
    }
}
