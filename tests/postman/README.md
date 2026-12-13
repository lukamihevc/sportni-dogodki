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

## UZ-31 do UZ-40

Uporabi novo, prazno lokalno bazo. Skripta za testne podatke ustvari sedem
testnih računov z znanim geslom. Zaženi jo samo v izoliranem testnem okolju.
V prvem terminalu PowerShell iz korena projekta zaženi API.

```powershell
$mapa = Join-Path ([IO.Path]::GetTempPath()) "rezultati-$([Guid]::NewGuid())"
$testnaBaza = Join-Path $mapa "uz31-test.db"
Write-Output $testnaBaza
dotnet run --no-launch-profile -- --urls http://127.0.0.1:8080 "--ConnectionStrings:DefaultConnection=Data Source=$testnaBaza"
```

Po zagonu API-ja v drugem terminalu vnesi izpisano pot in zaženi zbirko.

```powershell
$testnaBaza = Read-Host "Pot do uz31-test.db"
python tests/postman/pripravi.py $testnaBaza
npx --yes newman@6.2.1 run tests/postman/Rezultati.postman_collection.json --ignore-redirects
```

Zbirko zaženi enkrat v navedenem vrstnem redu. Za ponovitev ustavi API in
začni z novo mapo. GitHub Actions pripravi začasno bazo za vsak zagon.
Obstoječa zbirka SportniDogodki preverja tudi DELETE.

Organizator potrdi odigrano tekmo s PUT /api/tekme/{id}/odigrana po začetku
termina. Nato vpiše rezultat s POST ali ga popravi s PUT na /api/tekme/{id}/rezultat.
Sprememba izida razveljavi seznam strelcev, ki ga je treba ponovno potrditi.
Tabela popravek beleži osebo, čas in oba izida. Tekmovanje je končano, ko
imajo vse tekme razen prostih krogov rezultat. Ligo razvrstimo po točkah,
gol razliki, danih golih in nazadnje ID-ju. Pri izločanju morajo biti pari
naslednjih krogov določeni prek obstoječega urejanja tekem.
