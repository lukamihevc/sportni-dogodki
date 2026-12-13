using static VnosRezultatov;

public static class ZakljuceneTekme
{
    internal static async Task<List<Dictionary<string, object?>>> Preberi(Baza baza, string sql, params object[] p)
    {
        await using var db = await baza.OdpriAsync();
        using var cmd = Ukaz(db, null, sql, p);
        using var reader = cmd.ExecuteReader();
        var rows = new List<Dictionary<string, object?>>();
        while (reader.Read())
            rows.Add(Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName,
                i => reader.IsDBNull(i) ? null : reader.GetValue(i)));
        return rows;
    }

    internal static Task<List<Dictionary<string, object?>>> Seznam(long id, Baza baza) =>
        Preberi(baza, "SELECT * FROM izidi WHERE tekmovanjeId=@p0 ORDER BY julianday(zacetek) DESC,tekmaId DESC", id);
}
