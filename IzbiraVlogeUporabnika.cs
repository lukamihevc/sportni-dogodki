using Microsoft.Data.Sqlite;

internal static class IzbiraVlogeUporabnika
{
    internal const string PrivzetaVloga = "tekmovalec";

    internal static bool PoskusiIzbrati(string? vloga, out string? zahtevanaVloga)
    {
        zahtevanaVloga = null;
        switch (vloga?.Trim().ToLowerInvariant())
        {
            case null:
            case PrivzetaVloga:
                return true;
            case "vodja":
                zahtevanaVloga = "vodja";
                return true;
            case "organizator":
                zahtevanaVloga = "organizator";
                return true;
            default:
                return false;
        }
    }

    internal static async Task ShraniZahtevoAsync(
        SqliteTransaction transakcija, long uporabnikId, string? zahtevanaVloga, CancellationToken ct)
    {
        if (zahtevanaVloga is null)
            return;

        await using var ukaz = transakcija.Connection!.CreateCommand();
        ukaz.Transaction = transakcija;
        ukaz.CommandText = """
            INSERT INTO zahteva_za_vlogo (uporabnik_id, vloga)
            VALUES (@uporabnik, @vloga);
            """;
        ukaz.Parameters.AddWithValue("@uporabnik", uporabnikId);
        ukaz.Parameters.AddWithValue("@vloga", zahtevanaVloga);
        await ukaz.ExecuteNonQueryAsync(ct);
    }
}
