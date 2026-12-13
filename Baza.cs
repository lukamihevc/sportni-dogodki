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
                CHECK (status IN ('odprto', 'zaprto')),

                           sport TEXT NOT NULL DEFAULT '',
              vrsta_tekmovanja TEXT NOT NULL DEFAULT '',
              datum TEXT NOT NULL DEFAULT '',
              ura TEXT NOT NULL DEFAULT '',
              lokacija TEXT NOT NULL DEFAULT '',
              pravila TEXT NOT NULL DEFAULT '',
              pogoji TEXT NOT NULL DEFAULT '',
              rok_prijav TEXT NOT NULL,
              datum_zacetka TEXT NOT NULL,
              sistem TEXT NOT NULL DEFAULT 'liga'
                CHECK (sistem IN ('liga', 'izlocanje')),
              organizator_id INTEGER NOT NULL REFERENCES uporabnik(id)

            );

            CREATE TABLE IF NOT EXISTS prijava_ekipe (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              ekipa_id INTEGER NOT NULL REFERENCES ekipa(id),
              tekmovanje_id INTEGER NOT NULL REFERENCES tekmovanje(id),
              status TEXT NOT NULL
                CHECK (status IN ('V obdelavi', 'Potrjeno', 'Zavrnjeno')),
              datum_prijave TEXT NOT NULL,
              razlog_zavrnitve TEXT,
              UNIQUE (ekipa_id, tekmovanje_id)
            );

            CREATE TABLE IF NOT EXISTS obvestilo (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              uporabnik_id INTEGER NOT NULL REFERENCES uporabnik(id),
              vsebina TEXT NOT NULL,
              ustvarjeno TEXT NOT NULL,
              prebrano INTEGER NOT NULL DEFAULT 0
            );

            -- prost_krog = 1: ekipa v tem krogu ne igra (gostujoca_ekipa_id je NULL)
            -- domaca/gostujoca NULL v kasnejsih krogih izlocanja: ekipa se ni znana
            CREATE TABLE IF NOT EXISTS tekma (
              id INTEGER PRIMARY KEY AUTOINCREMENT,
              tekmovanje_id INTEGER NOT NULL REFERENCES tekmovanje(id),
              krog INTEGER NOT NULL,
              domaca_ekipa_id INTEGER REFERENCES ekipa(id),
              gostujoca_ekipa_id INTEGER REFERENCES ekipa(id),
              zacetek TEXT,
              lokacija TEXT,
              prost_krog INTEGER NOT NULL DEFAULT 0,
              odigrana INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS rezultat (
              tekma_id INTEGER PRIMARY KEY REFERENCES tekma(id),
              domaci INTEGER NOT NULL CHECK(domaci>=0),
              gosti INTEGER NOT NULL CHECK(gosti>=0)
            );
            CREATE TABLE IF NOT EXISTS popravek (
              id INTEGER PRIMARY KEY,
              tekma_id INTEGER NOT NULL REFERENCES rezultat(tekma_id),
              uporabnik_id INTEGER NOT NULL REFERENCES uporabnik(id),
              cas TEXT NOT NULL, prej TEXT NOT NULL, potem TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS strelec (
              tekma_id INTEGER NOT NULL REFERENCES rezultat(tekma_id),
              ekipa_id INTEGER NOT NULL REFERENCES ekipa(id),
              igralec_id INTEGER NOT NULL REFERENCES uporabnik(id),
              goli INTEGER NOT NULL CHECK(goli>0),
              PRIMARY KEY(tekma_id, igralec_id)
            );

            CREATE VIEW IF NOT EXISTS izidi AS
            SELECT t.id AS tekmaId, t.tekmovanje_id AS tekmovanjeId, t.zacetek, t.krog,
                   d.id AS domacaId, d.naziv AS domaca, g.id AS gostujocaId, g.naziv AS gostujoca,
                   r.domaci, r.gosti
            FROM tekma t JOIN rezultat r ON r.tekma_id=t.id
            JOIN ekipa d ON d.id=t.domaca_ekipa_id JOIN ekipa g ON g.id=t.gostujoca_ekipa_id
            WHERE t.odigrana=1 AND t.prost_krog=0;

            CREATE VIEW IF NOT EXISTS nastopi AS
            SELECT tekmovanjeId, domacaId AS ekipaId, domaci AS dani, gosti AS prejeti FROM izidi
            UNION ALL
            SELECT tekmovanjeId, gostujocaId, gosti, domaci FROM izidi;

            CREATE VIEW IF NOT EXISTS udelezeni AS
            SELECT id AS ekipa, vodja_id AS oseba FROM ekipa
            UNION SELECT ekipa_id, uporabnik_id FROM igralec_ekipe;
            """ + "\n" + ObvestilaTekem.Termin;
        await command.ExecuteNonQueryAsync();
        var stolpciTekmovanja = new Dictionary<string, string>
        {
            ["sport"] = "TEXT NOT NULL DEFAULT ''",
            ["vrsta_tekmovanja"] = "TEXT NOT NULL DEFAULT ''",
            ["datum"] = "TEXT NOT NULL DEFAULT ''",
            ["ura"] = "TEXT NOT NULL DEFAULT ''",
            ["lokacija"] = "TEXT NOT NULL DEFAULT ''",
            ["pravila"] = "TEXT NOT NULL DEFAULT ''",
            ["pogoji"] = "TEXT NOT NULL DEFAULT ''"
        };

        foreach (var stolpec in stolpciTekmovanja)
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
