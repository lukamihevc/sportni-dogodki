public static class StatistikaEkipe
{
    internal static async Task<IResult> Prikazi(long id, Baza baza)
    {
        var vrstice = await ZakljuceneTekme.Preberi(baza, $"""
            SELECT e.id AS ekipaId, e.naziv, {TockeEkip.Povzetek}
            FROM ekipa e LEFT JOIN nastopi n ON n.ekipaId=e.id WHERE e.id=@p0 GROUP BY e.id
            """, id);
        return vrstice.Count == 0 ? Results.NotFound() : Results.Ok(vrstice[0]);
    }
}
