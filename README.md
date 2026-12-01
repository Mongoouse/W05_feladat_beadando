# GDE Webalkalmazás-fejlesztés – W05 megbeszélés-statisztika

Kiterjesztett projektforrás a W05 beadandóhoz.

| Mappa | Tartalom |
|---|---|
| `MeetingNotesAPI/` | A korábbi, tenant-alapú MeetingNotes API (referencia; a W05 nem ezt használja) |
| `GDE_MeetingNotes_OmegaAI/` | A teljes kiterjesztett projekt: MeetingNotes .NET API, HTML5 kliens, Android (Kotlin) kliens, OmegaAI telepítő |
| `W05_dokumentacio/` | **A W05 beadandó leírása** (telepítés, API-szerződés, tesztek, módosított fájlok) és képernyőképek |

## Futtatás

```powershell
cd GDE_MeetingNotes_OmegaAI\MeetingNotesAPI_NET10
dotnet test
```

A teljes leírás: [W05_dokumentacio/README_W05_HU.md](W05_dokumentacio/README_W05_HU.md).

Az API telepítése és konfigurálása: `MeetingNotesAPI/MeetingNotesAPI/docs/TELEPITES_ES_SWAGGER_HU.md`.

## Biztonság

A repository nem tartalmaz kulcsot, jelszót, `.sqlite` vagy MP3 fájlt. A titkos beállítások helyben, a `private/meetingnotes.secrets.json` fájlban keletkeznek, ezt a `.gitignore` kizárja.
