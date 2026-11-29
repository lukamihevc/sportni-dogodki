using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;

public record PozabljenoGesloZahteva(string? Email);
public record PonastavitevGeslaZahteva(string? Zeton, string? Geslo);

public static class PonastavitevGesla
{
    public static IEndpointRouteBuilder MapPonastavitevGesla(this IEndpointRouteBuilder app)
    {
        var skupina = app.MapGroup("/api/uporabniki");
        skupina.MapPost("/pozabljeno-geslo", ZahtevajAsync);
        skupina.MapPost("/ponastavitev-gesla", PonastaviAsync);
        skupina.MapGet("/ponastavitev-gesla", () =>
            Results.Content(Obrazec, "text/html; charset=utf-8"));
        return app;
    }

    private static async Task<IResult> ZahtevajAsync(
        PozabljenoGesloZahteva zahteva,
        Baza baza,
        PosiljateljPonastavitve posiljatelj,
        TimeProvider ura,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(zahteva.Email))
            return Results.BadRequest(new { sporocilo = "E-pošta je obvezna." });

        var email = zahteva.Email.Trim().ToLowerInvariant();
        var zeton = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        int posodobljeni;
        await using (var povezava = await baza.OdpriAsync(ct))
        await using (var ukaz = povezava.CreateCommand())
        {
            ukaz.CommandText = """
                UPDATE uporabnik
                SET zeton_gesla = @zeton, zeton_velja_do = @veljaDo
                WHERE email = @email;
                """;
            ukaz.Parameters.AddWithValue("@zeton", ZgostiZeton(zeton));
            ukaz.Parameters.AddWithValue("@veljaDo", ura.GetUtcNow().AddHours(24).ToString("O"));
            ukaz.Parameters.AddWithValue("@email", email);
            posodobljeni = await ukaz.ExecuteNonQueryAsync(ct);
        }

        if (posodobljeni == 1)
            await posiljatelj.PosljiAsync(email, zeton, ct);

        return Results.Ok(new { sporocilo = "Če je naslov registriran, boste prejeli povezavo za ponastavitev gesla." });
    }

    private static async Task<IResult> PonastaviAsync(
        PonastavitevGeslaZahteva zahteva,
        Baza baza,
        TimeProvider ura,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(zahteva.Zeton))
            return Results.BadRequest(new { sporocilo = "Žeton je obvezen." });

        if (string.IsNullOrWhiteSpace(zahteva.Geslo) ||
            zahteva.Geslo.Length < RegistracijaUporabnika.MinDolzinaGesla)
            return Results.BadRequest(new { sporocilo = $"Geslo mora imeti vsaj {RegistracijaUporabnika.MinDolzinaGesla} znakov." });

        await using var povezava = await baza.OdpriAsync(ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = """
            UPDATE uporabnik
            SET geslo = @geslo, zeton_gesla = NULL, zeton_velja_do = NULL
            WHERE zeton_gesla = @zeton AND zeton_velja_do > @zdaj;
            """;
        ukaz.Parameters.AddWithValue("@geslo", GesloHasher.Zgosti(zahteva.Geslo));
        ukaz.Parameters.AddWithValue("@zeton", ZgostiZeton(zahteva.Zeton));
        ukaz.Parameters.AddWithValue("@zdaj", ura.GetUtcNow().ToString("O"));

        if (await ukaz.ExecuteNonQueryAsync(ct) != 1)
            return Results.BadRequest(new { sporocilo = "Povezava je neveljavna ali je potekla." });

        return Results.Ok(new { sporocilo = "Geslo je bilo ponastavljeno." });
    }

    private static string ZgostiZeton(string zeton) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(zeton)));

    private const string Obrazec = """
        <!doctype html>
        <html lang="sl">
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Ponastavitev gesla</title>
        <h1>Ponastavitev gesla</h1>
        <form>
            <label for="geslo">Novo geslo</label>
            <input id="geslo" type="password" autocomplete="new-password" minlength="8" required>
            <button>Ponastavi geslo</button>
        </form>
        <p role="status"></p>
        <script>
            const zeton = new URLSearchParams(location.hash.slice(1)).get('zeton');
            history.replaceState(null, '', location.pathname);
            const obrazec = document.querySelector('form');
            const geslo = document.querySelector('#geslo');
            const stanje = document.querySelector('[role=status]');
            const gumb = document.querySelector('button');
            obrazec.addEventListener('submit', async dogodek => {
                dogodek.preventDefault();
                gumb.disabled = true;
                try {
                    const odgovor = await fetch(location.pathname, {
                        method: 'POST',
                        headers: { 'Content-Type': 'application/json' },
                        body: JSON.stringify({ zeton, geslo: geslo.value })
                    });
                    stanje.textContent = (await odgovor.json()).sporocilo ??
                        'Ponastavitev trenutno ni mogoča.';
                    if (odgovor.ok) obrazec.remove();
                } catch {
                    stanje.textContent = 'Ponastavitev trenutno ni mogoča.';
                } finally {
                    gumb.disabled = false;
                }
            });
        </script>
        </html>
        """;
}

internal sealed class PosiljateljPonastavitve(SmtpClient smtp, IConfiguration konfiguracija)
{
    public async Task PosljiAsync(string email, string zeton, CancellationToken ct)
    {
        var izvor = new Uri(konfiguracija["PonastavitevGesla:JavniUrl"]
            ?? throw new InvalidOperationException("Manjka PonastavitevGesla:JavniUrl."));
        var povezava = new Uri(izvor, $"api/uporabniki/ponastavitev-gesla#zeton={zeton}");
        using var sporocilo = new MailMessage(
            konfiguracija["PonastavitevGesla:Posiljatelj"]
                ?? throw new InvalidOperationException("Manjka PonastavitevGesla:Posiljatelj."),
            email,
            "Ponastavitev gesla",
            $"Za nastavitev novega gesla odprite povezavo, ki velja 24 ur:{Environment.NewLine}{povezava.AbsoluteUri}");
        await smtp.SendMailAsync(sporocilo, ct);
    }
}
