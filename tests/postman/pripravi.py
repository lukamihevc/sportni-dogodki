"""Podatki za UZ-31–40. Samo za prazno, začasno bazo, ki jo je inicializiral API."""
import base64
import hashlib
import os
from pathlib import Path
import sqlite3
import sys

pot = Path(sys.argv[1])
if pot.name != "uz31-test.db" or not pot.is_file():
    sys.exit("Pričakovana je ločena testna baza uz31-test.db.")

with sqlite3.connect(pot) as db:
    db.execute("PRAGMA foreign_keys=ON")
    db.execute("BEGIN IMMEDIATE")
    if db.execute("SELECT COUNT(*) FROM uporabnik").fetchone()[0]:
        sys.exit("Uporabi novo, prazno testno bazo.")
    for i, vloga in enumerate(["organizator", "vodja", "vodja", "vodja",
                              "tekmovalec", "tekmovalec", "tekmovalec"], 1):
        salt = os.urandom(16)
        digest = hashlib.pbkdf2_hmac("sha256", b"Newman-test1234", salt, 100000)
        geslo = "100000." + ".".join(base64.b64encode(x).decode() for x in (salt, digest))
        db.execute("""INSERT INTO uporabnik(id,ime,priimek,email,geslo,vloga)
                      VALUES(?,?,'Test',?,?,?)""", (i, f"Oseba{i}", f"uz{i}@example.test", geslo, vloga))
    for i, sistem in enumerate(["liga", "izlocanje"], 1):
        db.execute("""INSERT INTO tekmovanje(id,naziv,max_ekip,rok_prijav,datum_zacetka,sistem,organizator_id)
                      VALUES(?,?,8,'2020-01-01T10:00:00Z','2020-02-01T10:00:00Z',?,1)""", (i, sistem, sistem))
    for i, ime in enumerate(["Alfa", "Beta", "Gama"], 1):
        db.execute("INSERT INTO ekipa(id,naziv,vodja_id) VALUES(?,?,?)", (i,ime,i+1))
        db.execute("INSERT INTO igralec_ekipe VALUES(?,?,'2020-01-01T00:00:00Z')", (i,i+4))
        for t in (1,2):
            db.execute("""INSERT INTO prijava_ekipe(ekipa_id,tekmovanje_id,status,datum_prijave)
                          VALUES(?,?,'Potrjeno','2019-12-01T00:00:00Z')""", (i,t))
    db.executemany("""INSERT INTO tekma(id,tekmovanje_id,krog,domaca_ekipa_id,gostujoca_ekipa_id,zacetek,odigrana)
                      VALUES(?,?,1,?,?,?,?)""", [
        (1,1,1,2,"2020-02-01T10:00:00Z",0),
        (2,1,3,2,"2020-02-02T10:00:00Z",1),
        (3,1,1,3,"2020-02-03T10:00:00Z",1),
        (4,2,1,2,"2020-02-04T10:00:00Z",1)])
