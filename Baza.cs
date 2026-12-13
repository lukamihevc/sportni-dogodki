using Microsoft.Data.Sqlite;

public sealed class Baza(string connectionString)
{
    public async Task<SqliteConnection> OdpriAsync(
        CancellationToken ct = default
    )
    {
        var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    public async Task InicializirajAsync()
    {
        // SQLite sam ustvari datoteko, mape pa ne
        var pot = new SqliteConnectionStringBuilder(connectionString)
            .DataSource;
        Directory.CreateDirectory(
            Path.GetDirectoryName(Path.GetFullPath(pot))!
        );

        await using var connection = await OdpriAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS uporabnik (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              ime TEXT NOT NULL,
              priimek TEXT NOT NULL,
              email TEXT NOT NULL UNIQUE COLLATE NOCASE,
              geslo TEXT NOT NULL,
              slika TEXT,
              vloga TEXT NOT NULL
                CHECK (vloga IN ('organizator', 'vodja', 'tekmovalec')),
              zeton_gesla TEXT,
              zeton_velja_do TEXT
            );

            CREATE TABLE IF NOT EXISTS ekipa (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              naziv TEXT NOT NULL,
              vodja_id INTEGER NOT NULL REFERENCES uporabnik(id)
            );

            CREATE TABLE IF NOT EXISTS tekmovanje (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              naziv TEXT NOT NULL,
              max_ekip INTEGER NOT NULL CHECK (max_ekip > 0),
              status TEXT NOT NULL DEFAULT 'odprto'
                CHECK (status IN ('odprto', 'zaprto')),
              sport TEXT NOT NULL DEFAULT '',
              vrsta_tekmovanja TEXT NOT NULL DEFAULT '',
              datum TEXT NOT NULL DEFAULT '',
              ura TEXT NOT NULL DEFAULT '',
              lokacija TEXT NOT NULL DEFAULT '',
              pravila TEXT NOT NULL DEFAULT '',
              pogoji TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS prijava_ekipe (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              ekipa_id INTEGER NOT NULL REFERENCES ekipa(id),
              tekmovanje_id INTEGER NOT NULL REFERENCES tekmovanje(id),
              status TEXT NOT NULL
                CHECK (status IN ('V obdelavi', 'Potrjena', 'Zavrnjena')),
              datum_prijave TEXT NOT NULL,
              UNIQUE (ekipa_id, tekmovanje_id)
            );
            """;
        await command.ExecuteNonQueryAsync();
        var stolpci = new Dictionary<string, string>
{
    ["sport"] = "TEXT NOT NULL DEFAULT ''",
    ["vrsta_tekmovanja"] = "TEXT NOT NULL DEFAULT ''",
    ["datum"] = "TEXT NOT NULL DEFAULT ''",
    ["ura"] = "TEXT NOT NULL DEFAULT ''",
    ["lokacija"] = "TEXT NOT NULL DEFAULT ''",
    ["pravila"] = "TEXT NOT NULL DEFAULT ''",
    ["pogoji"] = "TEXT NOT NULL DEFAULT ''"
};

foreach (var stolpec in stolpci)
{
    await using var preveri = connection.CreateCommand();
    preveri.CommandText = "PRAGMA table_info(tekmovanje);";

    var obstaja = false;

    await using (var reader = await preveri.ExecuteReaderAsync())
    {
        while (await reader.ReadAsync())
        {
            if (reader.GetString(1) == stolpec.Key)
            {
                obstaja = true;
                break;
            }
        }
    }

    if (!obstaja)
    {
        await using var dodaj = connection.CreateCommand();
        dodaj.CommandText =
            $"ALTER TABLE tekmovanje ADD COLUMN {stolpec.Key} {stolpec.Value};";

        await dodaj.ExecuteNonQueryAsync();
    }
}
    }
}