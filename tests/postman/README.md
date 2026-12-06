# Funkcionalni testi REST API-ja

Ukaze zaženi iz korena repozitorija. Potrebuješ .NET 10 ter Node.js z npm.

V prvem terminalu zaženi API z ločeno testno bazo SQLite.

```powershell
$testnaBaza = Join-Path ([IO.Path]::GetTempPath()) "sportni-newman-$([Guid]::NewGuid()).db"
dotnet run --no-launch-profile -- --urls http://127.0.0.1:8080 "--ConnectionStrings:DefaultConnection=Data Source=$testnaBaza"
```

Ko je API dosegljiv, v drugem terminalu zaženi Newman.

```powershell
npx --yes newman@6.2.1 run tests/postman/SportniDogodki.postman_collection.json --env-var baseUrl=http://127.0.0.1:8080 --ignore-redirects
```

Newman uporabi testno sliko `tests/postman/profil.png`. Možnost
`--ignore-redirects` omogoči preverjanje odgovora `302` ob prijavi.
Zbirka pri vsakem zagonu registrira uporabnika z naključnim testnim e-poštnim
naslovom. Po koncu ustavi API in izbriši ločeno testno bazo, če je več ne potrebuješ.
