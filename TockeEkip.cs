public static class TockeEkip
{
    // Nastopi vsebujejo po eno vrstico za vsako stran tekme.
    internal const string Povzetek = """
        COUNT(n.ekipaId) AS tekme,
        TOTAL(n.dani>n.prejeti) AS zmage, TOTAL(n.dani=n.prejeti) AS remiji,
        TOTAL(n.dani<n.prejeti) AS porazi, TOTAL(n.dani) AS dani, TOTAL(n.prejeti) AS prejeti,
        TOTAL(n.dani-n.prejeti) AS razlika,
        TOTAL(CASE WHEN n.dani>n.prejeti THEN 3 WHEN n.dani=n.prejeti THEN 1 ELSE 0 END) AS tocke
        """;
}
