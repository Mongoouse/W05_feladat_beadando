# W05 – Megbeszélés-statisztikai irányítópult

Webalkalmazás-fejlesztés beadandó, 2026. Választott feladat: **W05 Megbeszélés-statisztikai irányítópult**.

A MeetingNotes HTML5 kliens új **Statisztika** menüpontot kapott. A bejelentkezett felhasználó egy választott időszakra napi, heti vagy havi bontásban látja a saját megbeszéléseit: számkártyákon (összes, elkészült, folyamatban, hibás/megszakított, sikerességi arány) és egy státusz szerint egymásra rakott oszlopdiagramon. Az adatokat egy új, hitelesített REST-végpont összesíti a szerveren, kizárólag a saját rekordokból.

![A felhasználó, havi bontás](kepernyokepek/1_A_felhasznalo_havi.png)

## Telepítés és indítás

A kiinduló rendszer telepítése változatlan (GDE MeetingNotes kézikönyv, 3–4. fejezet). Röviden, helyi Windows gépen:

1. OmegaAI: `C:\OmegaAI\INDITAS_QWEN_8B.bat` (a statisztikához nem kötelező, lásd lent).
2. API: `GDE_MeetingNotes_OmegaAI\MeetingNotesAPI_NET10\MeetingNotesAPI` mappában `dotnet run --urls http://localhost:5200`.
   Első induláskor az API magától hozzáadja a `MeetingJobs` táblához az új `LastStatus` oszlopot; meglévő adat nem vész el.
3. Két tesztfelhasználó: `09_UJ_FELHASZNALO.bat` kétszer (pl. `teszt.a@pelda.hu`, `teszt.b@pelda.hu`).
4. Tesztadat: `11_W05_TESZTADAT.bat` → `1`, majd a két e-mail-cím. (Törlés: ugyanez → `2`.)
5. Weboldal: `GDE_MeetingNotes_OmegaAI\MeetingNotes_HTML5\START_HTML5.bat`, majd `http://localhost:5500` → belépés → **Statisztika**.

Automatikus tesztek: `GDE_MeetingNotes_OmegaAI\MeetingNotesAPI_NET10` mappában `dotnet test` → **32 sikeres teszt**.

## Technológiák és függőségek

| Réteg | Technológia |
|---|---|
| Backend | ASP.NET Core .NET 10, EF Core + SQLite (meglévő), új `StatsController` |
| Frontend | HTML5 + vanilla JavaScript (meglévő), új `js/stats.js` |
| Diagram | [Chart.js 4.4.7](https://www.chartjs.org) helyi másolatként (`js/vendor/`, MIT licenc) – internet nélkül is működik |
| Tesztek | xUnit, memóriabeli SQLite, hamis OmegaAI (`HttpMessageHandler`) |

## API-szerződés

`GET /api/stats/meetings?from=2026-10-01&to=2026-12-31&groupBy=month`

| Paraméter | Kötelező | Érték |
|---|---|---|
| `from`, `to` | igen | `ÉÉÉÉ-HH-NN`, budapesti naptári nap, mindkettő beleszámít; legfeljebb 366 nap |
| `groupBy` | nem | `day` (alapértelmezett), `week` (hétfőtől), `month` |

| Válasz | Mikor |
|---|---|
| 200 | Összesítés. Üres időszakra is 200, nullás értékekkel és nullás időszakokkal. |
| 400 | Hiányzó/hibás dátum, fordított időszak, túl hosszú időszak, ismeretlen `groupBy` – `{ "error": "…" }` |
| 401 | Nincs bejelentkezve |

```json
{
  "from": "2026-10-01", "to": "2026-12-31", "groupBy": "month", "timeZone": "Europe/Budapest",
  "totals": { "all": 10, "completed": 5, "failed": 2, "inProgress": 2, "cancelled": 1, "other": 0 },
  "successRatePercent": 62.5,
  "buckets": [
    { "start": "2026-10-01", "all": 2, "completed": 1, "failed": 1, "inProgress": 0, "cancelled": 0, "other": 0 },
    { "start": "2026-11-01", "all": 5, "completed": 3, "failed": 1, "inProgress": 0, "cancelled": 1, "other": 0 },
    { "start": "2026-12-01", "all": 3, "completed": 1, "failed": 0, "inProgress": 2, "cancelled": 0, "other": 0 }
  ],
  "statusIncomplete": false
}
```

## Aggregációs szabályok

1. Csak a bejelentkezett felhasználó rekordjai számítanak. A felhasználó azonosítója a munkamenetből jön, a kérésben nincs ilyen paraméter.
2. Az időpont a feltöltés ideje (`CreatedAtUtc`), UTC-ből budapesti időre váltva; a helyi naptári nap dönti el az időszakot.
3. A hét hétfőn, a hónap 1-jén kezdődik. Az első oszlop kezdete ezért a `from` előtt is lehet.
4. Státuszok: `completed` = kész; `failed` = hibás; `queued` + `running` = folyamatban; `canceled` = megszakítva; ami nem állapítható meg = ismeretlen (`other`).
5. Sikerességi arány = kész / (kész + hibás + megszakított), egy tizedesre. Lezárt feldolgozás nélkül nincs érték (nem 0%).

### Honnan jön a státusz?

A kiinduló `MeetingJobs` tábla nem tárolt státuszt, az csak az OmegaAI-ban létezett. Ezért új `LastStatus` oszlop került a táblába gyorsítótárként:

- a darabszám és a dátum mindig a SQLite-ból jön, ehhez nem kell az OmegaAI;
- a lezárt státuszt (kész, hibás, megszakított) a végpont már nem kérdezi újra;
- a nyitott vagy még ismeretlen státuszt lekérdezi az OmegaAI-tól (`GET /v1/jobs/{id}`, legfeljebb 50 db, 4 párhuzamos hívás, 5 s időkorlát), és elmenti;
- ha az OmegaAI nem válaszol, a statisztika ettől még elkészül: az érintett rekordok „Ismeretlen” jelölést kapnak, a felület figyelmeztetést mutat (`statusIncomplete: true`).

## Tesztadat és elvárt számok

A `11_W05_TESZTADAT.bat` **mesterséges tesztadatot** tölt be (nem valódi megbeszélés, nincs mögötte hangfájl). Azonosítójuk `e05e…` előtagú, így egy lépésben törölhetők. Mivel az OmegaAI-ban nincs ilyen feladat, az „Átiratok” nézetben megnyitva nem adnak átiratot.

| # | Felh. | Időpont (UTC) | Budapesti idő | Státusz | Mit tesztel |
|---|---|---|---|---|---|
| 1 | A | 2026-10-05 08:00 | okt. 5. 10:00 | kész | |
| 2 | A | 2026-10-20 13:00 | okt. 20. 15:00 | hibás | |
| 3 | A | 2026-11-02 09:00 | nov. 2. (hétfő) 10:00 | kész | hét első napja |
| 4 | A | 2026-11-04 15:30 | nov. 4. 16:30 | kész | |
| 5 | A | 2026-11-08 22:30 | nov. 8. (vasárnap) 23:30 | kész | hét utolsó napja |
| 6 | A | 2026-11-08 23:30 | **nov. 9. (hétfő) 00:30** | hibás | időzóna miatt új hét |
| 7 | A | 2026-11-18 10:00 | nov. 18. 11:00 | megszakítva | |
| 8 | A | 2026-11-30 23:30 | **dec. 1. 00:30** | kész | időzóna miatt új hónap |
| 9 | A | 2026-12-03 12:00 | dec. 3. 13:00 | folyamatban | |
| 10 | A | 2026-12-10 07:00 | dec. 10. 08:00 | sorban áll | |
| 11 | B | 2026-11-04 10:00 | nov. 4. 11:00 | kész | |
| 12 | B | 2026-11-20 10:00 | nov. 20. 11:00 | hibás | |
| 13 | B | 2026-12-02 10:00 | dec. 2. 11:00 | kész | |

**A felhasználó, 2026-10-01 – 2026-12-31, havi bontás:**

| Hónap | Összes | Kész | Hibás | Folyamatban | Megszakítva |
|---|---|---|---|---|---|
| 2026. október | 2 | 1 | 1 | 0 | 0 |
| 2026. november | 5 | 3 | 1 | 0 | 1 |
| 2026. december | 3 | 1 | 0 | 2 | 0 |
| **Összesen** | **10** | **5** | **2** | **2** | **1** |

Sikerességi arány: 5 / (5 + 2 + 1) = **62,5%**. A **B felhasználó** ugyanerre az időszakra: 3 összes, 2 kész, 1 hibás.

## Bemutatandó tesztek

| # | Teszt | Lépés | Elvárt eredmény | Bizonyíték |
|---|---|---|---|---|
| T1 | Ismert 10 rekordos adathalmaz | A-ként belépve 2026-10-01 – 2026-12-31, havi | A fenti táblázat számai | `T1_*` xUnit tesztek, [1. kép](kepernyokepek/1_A_felhasznalo_havi.png) |
| T2 | Dátumszűrő frissít | Bontás havi → heti, időszak módosítása | Új kérés, a diagram és a kártyák újratöltés nélkül frissülnek | [2. kép](kepernyokepek/2_A_felhasznalo_heti.png) |
| T3 | Más felhasználó adata | B-ként belépve ugyanaz az időszak | Csak B 3 rekordja; nincs paraméter A adataihoz | `T3_*` xUnit tesztek, [5. kép](kepernyokepek/5_B_felhasznalo_havi.png) |
| T4 | Hibás kérés | `from` > `to`, rossz formátum, `groupBy=year` | 400 + magyar hibaüzenet; a felület kérés nélkül jelzi | `T4_*` xUnit tesztek, [4. kép](kepernyokepek/4_hibas_datum.png) |
| T5 | Belépés nélkül | `GET /api/stats/meetings` süti nélkül | 401 | Swagger / curl |
| T6 | Üres időszak | 2026. szeptember | 200, nullás kártyák, „nincs megbeszélésed” üzenet | `T6_*` xUnit tesztek, [3. kép](kepernyokepek/3_ures_idoszak.png) |
| T7 | Hónap- és időzóna-határ | 8. rekord (UTC nov. 30. 23:30) | A decemberi oszlopba kerül | `T7_*` xUnit teszt |

## Módosított és új fájlok

Minden útvonal a `GDE_MeetingNotes_OmegaAI/` mappán belül értendő.

| Fájl | Változás | Miért |
|---|---|---|
| `MeetingNotesAPI_NET10/MeetingNotesAPI/Controllers/StatsController.cs` | új | A `GET /api/stats/meetings` végpont: validálás, saját rekordok lekérése, státuszfrissítés, aggregálás |
| `…/Statistics/MeetingStatsService.cs`, `StatsModels.cs`, `MeetingStatRecord.cs` | új | Állapotmentes aggregáló (időzóna, ISO-hét, hónap, üres időszakok) és a válasz típusai |
| `…/Statistics/MeetingStatusRefresher.cs` | új | A nyitott státuszok lekérdezése az OmegaAI-ból, korlátozott párhuzamossággal és időkorláttal |
| `…/Statistics/W05TestData.cs` | új | A 13 mesterséges tesztrekord, betöltés és törlés |
| `…/Identity/MeetingJob.cs` | módosított | Új `LastStatus` mező (státusz-gyorsítótár) |
| `…/Program.cs` | módosított | Szolgáltatások regisztrálása; `LastStatus` oszlop és index hozzáadása meglévő adatbázishoz; `--w05-testdata` parancssori mód |
| `…/11_W05_TESZTADAT.bat`, `…/scripts/11_W05_TESZTADAT.ps1` | új | Tesztadat betöltése/törlése a futó API leállítása nélkül |
| `MeetingNotesAPI_NET10/MeetingNotesAPI.Tests/` | új | 32 xUnit teszt (aggregáló + végpont + jogosultság + gyorsítótár) |
| `MeetingNotesAPI_NET10/MeetingNotesAPI.slnx` | módosított | A tesztprojekt felvétele |
| `MeetingNotes_HTML5/index.html` | módosított | Új menüpont és Statisztika nézet, új szkriptek betöltése |
| `MeetingNotes_HTML5/js/app.js` | módosított (3 sor) | A menü ismeri a `stats` nézetet; a meglévő `api()` GET-hívás elérhető a `stats.js` számára |
| `MeetingNotes_HTML5/js/stats.js`, `css/stats.css` | új | A Statisztika nézet logikája és stílusa |
| `MeetingNotes_HTML5/js/vendor/chart-4.4.7.*` | új | Chart.js helyi másolata és licence |

A meglévő végpontok, a bejelentkezés és az OmegaAI-kapcsolat működése nem változott.

## Adatvédelem

- A végpont a felhasználót a munkamenetből azonosítja; a lekérdezés már az adatbázisban a saját rekordokra szűr.
- Az OmegaAI-t a felhasználó saját azonosítójával hívja (`X-Owner-Id`), ahogy a meglévő végpontok.
- A felület minden szerverről jövő szöveget `textContent`-tel jelenít meg, `innerHTML` nélkül.
- A repó nem tartalmaz kulcsot, jelszót, SQLite-fájlt vagy hangfelvételt. A képernyőképek mesterséges tesztadatot mutatnak.