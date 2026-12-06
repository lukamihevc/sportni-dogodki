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

            CREATE TABLE IF NOT EXISTS zahteva_za_vlogo (
              uporabnik_id INTEGER PRIMARY KEY REFERENCES uporabnik(id) ON DELETE CASCADE,
              vloga TEXT NOT NULL CHECK (vloga IN ('vodja', 'organizator'))
            );

            CREATE TABLE IF NOT EXISTS ekipa (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              naziv TEXT NOT NULL,
              vodja_id INTEGER NOT NULL REFERENCES uporabnik(id)
            );

            CREATE TABLE IF NOT EXISTS igralec_ekipe (
              ekipa_id INTEGER NOT NULL REFERENCES ekipa(id) ON DELETE CASCADE,
              uporabnik_id INTEGER NOT NULL REFERENCES uporabnik(id) ON DELETE CASCADE,
              dodan_utc TEXT NOT NULL,
              PRIMARY KEY (ekipa_id, uporabnik_id)
            );

            CREATE INDEX IF NOT EXISTS ix_igralec_ekipe_uporabnik
              ON igralec_ekipe(uporabnik_id);

            CREATE TABLE IF NOT EXISTS tekmovanje (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              naziv TEXT NOT NULL,
              max_ekip INTEGER NOT NULL CHECK (max_ekip > 0),
              status TEXT NOT NULL DEFAULT 'odprto'
                CHECK (status IN ('odprto', 'zaprto'))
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

        await using var transakcija = connection.BeginTransaction();
        command.Transaction = transakcija;
        command.CommandText = "PRAGMA table_info(ekipa);";
        var stolpci = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var vrstice = await command.ExecuteReaderAsync())
        {
            while (await vrstice.ReadAsync())
                stolpci.Add(vrstice.GetString(1));
        }

        if (!stolpci.Contains("sport"))
        {
            command.CommandText = "ALTER TABLE ekipa ADD COLUMN sport TEXT;";
            await command.ExecuteNonQueryAsync();
        }
        if (!stolpci.Contains("logotip"))
        {
            command.CommandText = "ALTER TABLE ekipa ADD COLUMN logotip TEXT;";
            await command.ExecuteNonQueryAsync();
        }
        await transakcija.CommitAsync();
    }
}
