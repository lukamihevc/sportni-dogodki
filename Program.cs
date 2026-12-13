using Microsoft.AspNetCore.Authentication.Cookies;
using System.Net;
using System.Net.Mail;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "Manjka povezovalni niz DefaultConnection."
    );

builder.Services.AddSingleton(new Baza(connectionString));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<PosiljateljPonastavitve>();
builder.Services.AddScoped(_ =>
{
    var nastavitve = builder.Configuration.GetSection("PonastavitevGesla");
    var smtp = new SmtpClient(nastavitve["SmtpHost"] ?? "localhost", nastavitve.GetValue("SmtpPort", 587))
    {
        EnableSsl = nastavitve.GetValue("SmtpTls", true)
    };
    if (nastavitve["SmtpUporabnik"] is { } uporabnik)
        smtp.Credentials = new NetworkCredential(uporabnik, nastavitve["SmtpGeslo"]);
    return smtp;
});

// Avtentikacija in avtorizacija
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "SportniDogodki.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Events.OnRedirectToLogin = context =>
        {
            // Za API klice vrnemo 401 namesto HTML preusmeritve na /Account/Login
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            // Prijavljen uporabnik brez ustrezne vloge dobi 403 namesto preusmeritve
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

await app.Services.GetRequiredService<Baza>().InicializirajAsync();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(errorApp =>
    {
        errorApp.Run(async context =>
        {
            context.Response.StatusCode =
                StatusCodes.Status500InternalServerError;

            await context.Response.WriteAsJsonAsync(
                new { error = "Prislo je do napake na strezniku." }
            );
        });
    });

    app.UseHsts();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapGet(
    "/",
    () => Results.Text(
        """
        Sportni dogodki API

        Razpolozljive povezave:

        /health                           - Preverjanje delovanja aplikacije
        POST /api/uporabniki/registracija - Registracija uporabnika
        POST /api/uporabniki/prijava      - Prijava uporabnika
        POST /api/uporabniki/pozabljeno-geslo   - Zahteva za povezavo po e-posti
        POST /api/uporabniki/ponastavitev-gesla - Nastavitev novega gesla
        GET  /api/uporabniki/profil      - Podatki lastnega profila
        PUT  /api/uporabniki/profil      - Urejanje lastnega profila
        DELETE /api/uporabniki/profil/slika - Odstranitev lastne profilne slike
        POST /api/uporabniki/odjava       - Odjava uporabnika
        GET  /api/uporabniki/trenutni     - Podatki prijavljenega uporabnika (zaščiteno)
        POST /api/tekmovanja/{id}/prijave - Prijava ekipe na tekmovanje (vodja ekipe)
        DELETE /api/tekmovanja/{id}/prijave/{prijavaId} - Preklic prijave (vodja ekipe)
        GET  /api/obvestila               - Obvestila prijavljenega uporabnika (zaščiteno)
        GET  /api/tekmovanja/{id}/prijave - Pregled prijavljenih ekip (organizator)
        PUT  /api/tekmovanja/{id}/prijave/{prijavaId}/odlocitev - Potrditev/zavrnitev prijave (organizator)
        PUT  /api/tekmovanja/{id}/rok-prijav - Nastavitev roka prijav (organizator)
        PUT  /api/tekmovanja/{id}/sistem  - Sistem tekmovanja: liga / izlocanje (organizator)
        POST /api/tekmovanja/{id}/razpored - Samodejno ustvarjanje razporeda (organizator)
        GET  /api/tekmovanja/{id}/razpored - Razpored tekem (javno)
        PUT  /api/tekme/{id}              - Ročno urejanje tekme (organizator)
        GET  /api/tekme/{id}              - Podrobnosti tekme (javno)
        GET  /api/ekipe/{id}/tekme        - Prihajajoče tekme ekipe (zaščiteno)
        POST /api/ekipe                  - Ustvarjanje ekipe (vodja ekipe)
        PUT  /api/ekipe/{id}             - Urejanje podatkov ekipe (vodja ekipe)
        POST /api/ekipe/{id}/igralci     - Dodajanje igralca (vodja ekipe)
        GET  /api/ekipe/{id}/igralci     - Seznam članov lastne ekipe
        GET  /ekipe/{id}/igralci         - Upravljanje igralcev (vodja ekipe)
        DELETE /api/ekipe/{id}/igralci/{igralecId}?potrjeno=true - Odstranitev igralca
        GET  /api/uporabniki/obvestila   - Obvestila o članstvu v ekipah
        """,
        "text/plain; charset=utf-8"
    )
);

app.MapGet("/health", () => Results.Ok("OK"));

app.MapRegistracijaUporabnika();
app.MapAvtentikacijaUporabnika();
app.MapPonastavitevGesla();
app.MapUrejanjeUporabniskegaProfila();
app.MapPrijavaEkipe();
app.MapPreklicPrijave();
app.MapObvestila();
app.MapPregledPrijav();
app.MapOdlocitevPrijave();
app.MapRokPrijav();
app.MapSistemTekmovanja();
app.MapRazpored();
app.MapUrejanjeTekme();
app.MapTekme();
app.MapUstvarjanjeEkipe();
app.MapUrejanjePodatkovEkipe();
app.MapDodajanjeIgralcevVEkipo();
app.MapOdstranjevanjeIgralcevVEkipo();
app.MapPregledClanovEkipe();

app.Run();

public partial class Program { }
