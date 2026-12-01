# GameLingo – struktura a sestavování

GameLingo má společnou hlavní větev `Master` pro iOS, Android, Google TV a Windows. Větev `backup/pre-cleanup-2026-12-01` je záloha původní historie, nikoli vývojová či vydávací větev.

## Zdrojové soubory

| Cesta | Účel |
| --- | --- |
| `ios/` | Aplikace iOS a její konfigurace. |
| `android/common/` | Společný Android projekt, výchozí nativní knihovny a zdrojové podklady. |
| `android/mobile/`, `android/tv/` | Soubory specifické pro telefon a Google TV. |
| `android/source-files.json` | Přesná mapa dalších souborů z `tools/` pro jednotlivé varianty. |
| `windows/` | WPF/.NET aplikace, OCR, testy a instalátor Inno Setup. |
| `shared/` | Společná verze, lokalizace, novinky a sdílené kontrakty. |
| `tools/`, `tests/` | Příprava sestavení, kontrola balíčků, generování a regresní testy. |
| `vendor/playcaption/` | Původní snapshot PlayCaption 633a847400b6c4bac1e7f034463e7847a53a9590 (strom 1adb6b336bc5c22122844e9c26af3783d4344ecf) pro původ zdrojů, licenční a nativní kontroly. |
| `vendor/ps-sources/`, `licenses/` | Připnuté zdroje PlayStation, jejich submoduly a licenční texty. |

**Budoucí platformy:** `android/common/webos/` (LG) a `android/common/tizen/` (Samsung) jsou zachované experimentální přijímače. Nejsou samostatnými vydávanými platformami současného čtyřplatformového vydání. Jejich zdrojové soubory, návody ani protokoly se při úklidu nemění.

## Kde upravovat Android

`python tools/prepare_android_project.py mobile CESTA` připraví telefonní projekt do dosud neexistujícího adresáře. Pro Google TV použij variantu `tv`. Příprava zkopíruje společný a variantní strom a doplní přesně soubory z mapy `android/source-files.json`; odmítá přepis duplicitní cílové cesty. Nevyžaduje stažení původního PlayCaption. Gradle potřebuje SDK a své závislosti.

Při opravě nejprve ověř, zda výsledný soubor vzniká z mapy, nebo je přímo v příslušném Android stromu. Soubory stejného jména v `tools/` a ve variantách Androidu mohou mít odlišný obsah a účel. Nejsou automaticky zaměnitelné.

Dřívější transformační skripty (např. `wire_android_devices.py`, `wire_gamelingo_languages.py`, `redesign_gamelingo.py`, `direct_tv_mode.py`) už netvoří produkční sestavení z upstream projektu. Některé stále používají regresní testy a navzájem se importují. Neprováděj je nad aktuálním projektem a neodstraňuj je bez náhrady testů kontrolami skutečných zdrojů.

## Sestavení a vydání

- [Kompletní test a sestavení](.github/workflows/audit-0.5-ci.yml) vybírá dotčené platformy, umožňuje ruční volbu jedné platformy či `all` a provádí kontroly sestavení. Android a TV používají ověřené lokální zdroje; `stage_ps_native.py` nahrazuje v připraveném projektu ARM Chiaki knihovny pouze po kontrole manifestu, hashů a zarovnání 16 KB. Původní knihovny a shim zůstávají referencí.
- [Publikování vydání](.github/workflows/publish-gamelingo-current.yml) je určeno pro Master. Připraví novou společnou verzi, ověří lokalizované novinky, vyžádá čerstvé sestavení všech čtyř platforem a ověří přesnou revizi, kontrolní součty a publikované soubory. Teprve poté uklízí předchozí vydání a nepotřebné tagy.
- Zdrojem verze je `shared/version.json`; novinky jsou v `shared/release-notes.json`. Windows se vydává jako Setup.exe, Android a Google TV jako APK, iOS jako IPA k vlastnímu podpisu.
- Pro Windows viz [sestavení a instalace](windows/README.md). Podpisové klíče aplikací nesmějí být v repozitáři. `tools/setup-tv-signing.ps1` je jednorázový nástroj přípravy podpisu, nikoli běžný krok sestavení; existující klíč nenahrazuj.

## Kompatibilita a ochrana uživatelských dat

Zachovat ID `cz.caseycz.gamelingo.ios`, `cz.caseycz.gamelingo.mobile` a `cz.caseycz.gamelingo.tv`, existující podpisové klíče, názvy používaných úložišť a migrační postupy. Kotlin namespace GameLingo nesmí narušit JNI třídu `cz.titulky.tv.PametObraz`, její callback `snimek` a rozhraní `com.metallic.chiaki.lib`. Identifikátory `PLAYCAPTION_TV` a `PC*` jsou kompatibilní síťový protokol, nikoli veřejný název aplikace.

Přechod na vlastní OAuth klienta vyžadoval nové přihlášení; dřívější rozhodnutí používat nové QR párování neznamená smazat současné profily a párování při aktualizaci. Při změnách bezpečnostních úložišť ověř restart, odpojení, revokaci a aktualizaci bez odinstalování. Staré izolované údaje se nesmějí omylem stát platným oprávněním.

## Co musí projít před stabilním vydáním

Fyzická přejímka Xbox/PlayStation Remote Play, párování a revokace, kompatibilita starého a nového telefonu/TV, Android na 4KB i 16KB zařízeních, Windows OCR a stabilita překryvu. Automatické testy nenahrazují fyzické testování. Původní licence, autorská oznámení, důkazy nativních zdrojů a otevřené licenční otázky jsou v [ATTRIBUTION.md](ATTRIBUTION.md), [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) a v licenčních adresářích; nelze je odstranit jen kvůli menšímu repozitáři.

[Archiv původního vývojového deníku](https://github.com/CaseyCZ/GameLingo/blob/d2593ad085dfc5b4875606a06c1b3cf82eb31fca/INDEPENDENCE.md). Historické výsledky, čísla již odstraněných CI běhů a podrobnosti jednorázového importu jsou zachovány v záložní historii.
