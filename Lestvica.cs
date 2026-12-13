public static class Lestvica
{
    internal const string Razvrstitev = $"""
        SELECT e.id AS ekipaId, e.naziv, {TockeEkip.Povzetek}
        FROM ekipa e LEFT JOIN nastopi n ON n.ekipaId=e.id AND n.tekmovanjeId=@p0
        WHERE e.id IN (SELECT ekipa_id FROM prijava_ekipe WHERE tekmovanje_id=@p0 AND status='Potrjeno'
                       UNION SELECT ekipaId FROM nastopi WHERE tekmovanjeId=@p0)
        GROUP BY e.id ORDER BY tocke DESC, razlika DESC, dani DESC, e.id
        """;

    internal static Task<List<Dictionary<string, object?>>> Ekipe(long id, Baza baza) =>
        ZakljuceneTekme.Preberi(baza, Razvrstitev, id);
}
