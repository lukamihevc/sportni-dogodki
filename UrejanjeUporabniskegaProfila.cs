using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;

public static class UrejanjeUporabniskegaProfila
{
    private const int NajvecjaSlika = 5 * 1024 * 1024;
    private const int NajvecjiObrazec = NajvecjaSlika + 64 * 1024;

    public static IEndpointRouteBuilder MapUrejanjeUporabniskegaProfila(this IEndpointRouteBuilder app)
    {
        var skupina = app.MapGroup("/api/uporabniki/profil").RequireAuthorization();
        skupina.MapGet("", PreberiProfilAsync);
        skupina.MapPut("", PosodobiProfilAsync).WithMetadata(new RequestSizeLimitAttribute(NajvecjiObrazec));
        skupina.MapDelete("/slika", OdstraniSlikoAsync);
        return app;
    }

    private static async Task<IResult> OdstraniSlikoAsync(ClaimsPrincipal uporabnik, Baza baza, CancellationToken ct)
    {
        var id = long.Parse(uporabnik.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = "UPDATE uporabnik SET slika = NULL WHERE id = @id;";
        ukaz.Parameters.AddWithValue("@id", id);

        return await ukaz.ExecuteNonQueryAsync(ct) == 0 ? Results.NotFound() : Results.NoContent();
    }

    internal static async Task<IResult> PreberiProfilAsync(ClaimsPrincipal uporabnik, Baza baza, CancellationToken ct)
    {
        var id = long.Parse(uporabnik.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = "SELECT ime, priimek, email, vloga, slika FROM uporabnik WHERE id = @id;";
        ukaz.Parameters.AddWithValue("@id", id);
        await using var vrstica = await ukaz.ExecuteReaderAsync(ct);
        if (!await vrstica.ReadAsync(ct))
            return Results.NotFound();

        return Results.Ok(new TrenutniUporabnikOdgovor(id, vrstica.GetString(0), vrstica.GetString(1),
            vrstica.GetString(2), vrstica.GetString(3), vrstica.IsDBNull(4) ? null : vrstica.GetString(4)));
    }

    private static async Task<IResult> PosodobiProfilAsync(HttpContext kontekst, Baza baza, CancellationToken ct)
    {
        var zahteva = kontekst.Request;
        if (!zahteva.HasFormContentType)
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);

        IFormCollection obrazec;
        try
        {
            // Nekaj prostora za meje v obrazcu in zaznavo datoteke tik nad dovoljeno velikostjo.
            kontekst.Features.Set<IFormFeature>(new FormFeature(zahteva, new FormOptions
            {
                MultipartBodyLengthLimit = NajvecjiObrazec
            }));
            obrazec = await zahteva.ReadFormAsync(ct);
        }
        catch (InvalidDataException)
        {
            return Results.BadRequest(new { sporocilo = "Neveljaven obrazec ali slika presega 5 MB." });
        }

        var ime = obrazec["ime"].ToString().Trim();
        var priimek = obrazec["priimek"].ToString().Trim();
        var email = obrazec["email"].ToString().Trim().ToLowerInvariant();
        var napake = new Dictionary<string, string[]>();
        if (ime.Length is 0 or > 100)
            napake["ime"] = ["Ime mora imeti od 1 do 100 znakov."];
        if (priimek.Length is 0 or > 100)
            napake["priimek"] = ["Priimek mora imeti od 1 do 100 znakov."];
        if (!RegistracijaUporabnika.JeVeljavenEmail(email))
            napake["email"] = ["Vnesite veljaven e-poštni naslov."];
        if (napake.Count > 0)
            return Results.ValidationProblem(napake);

        string? slika = null;
        if (obrazec.Files.Count > 0)
        {
            var datoteka = obrazec.Files.GetFile("slika");
            if (obrazec.Files.Count != 1 || datoteka is null)
                return Results.BadRequest(new { sporocilo = "Dodate lahko eno datoteko v polju slika." });
            if (datoteka.Length > NajvecjaSlika)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            using var vsebina = new MemoryStream((int)datoteka.Length);
            await datoteka.CopyToAsync(vsebina, ct);
            var tip = TipSlike(datoteka.FileName, vsebina.GetBuffer().AsSpan(0, (int)vsebina.Length));
            if (tip is null)
                return Results.BadRequest(new { sporocilo = "Slika mora biti v formatu JPG ali PNG." });
            slika = $"data:{tip};base64,{Convert.ToBase64String(vsebina.GetBuffer(), 0, (int)vsebina.Length)}";
        }

        var id = long.Parse(kontekst.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var povezava = await baza.OdpriAsync(ct);
        await using var ukaz = povezava.CreateCommand();
        ukaz.CommandText = """
            UPDATE uporabnik
            SET ime = @ime, priimek = @priimek, email = @email,
                slika = COALESCE(@slika, slika),
                zeton_gesla = CASE WHEN email = @email THEN zeton_gesla END,
                zeton_velja_do = CASE WHEN email = @email THEN zeton_velja_do END
            WHERE id = @id;
            """;
        ukaz.Parameters.AddWithValue("@id", id);
        ukaz.Parameters.AddWithValue("@ime", ime);
        ukaz.Parameters.AddWithValue("@priimek", priimek);
        ukaz.Parameters.AddWithValue("@email", email);
        ukaz.Parameters.AddWithValue("@slika", (object?)slika ?? DBNull.Value);

        try
        {
            if (await ukaz.ExecuteNonQueryAsync(ct) == 0)
                return Results.NotFound();
        }
        catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == 2067)
        {
            return Results.Conflict(new { sporocilo = "E-poštni naslov je že v uporabi." });
        }

        return Results.NoContent();
    }

    internal static string? TipSlike(string ime, ReadOnlySpan<byte> vsebina) =>
        Path.GetExtension(ime).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" when vsebina.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }) => "image/jpeg",
            ".png" when vsebina.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) => "image/png",
            _ => null
        };
}
