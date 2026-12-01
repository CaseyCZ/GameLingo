# GameLingo pro Windows

Aplikace `GameLingo.Windows.exe` je nativní WPF/.NET 10 pro x64. Běžná instalace používá nepodepsaný `GameLingo-Windows-x64-Setup.exe`, který obsahuje potřebné knihovny i .NET runtime. Instaluje se pro aktuálního uživatele, přidá položku do nabídky Start a do seznamu nainstalovaných aplikací. Volitelně vytvoří zástupce na ploše.

## Instalace a aktualizace

Nová vydání používají pouze Setup.exe. Aplikace vyhledá novější společné testovací vydání, požádá o souhlas se stažením, ověří velikost a SHA-256 a před spuštěním průvodce vyžádá další souhlas. Po spuštění instalátoru se GameLingo zavře. SHA-256 není ověřený podpis vydavatele a ochrany Windows zůstávají aktivní.

Profily, vybraný profil, klávesová zkratka a mezipaměť zůstávají oddělené od instalačního adresáře v `%LOCALAPPDATA%\GameLingo\Windows\`. Při přechodu ze starší rozbalené verze, která hledá pouze ZIP, jednou ručně spusť Setup.exe. Původní rozbalenou složku a data nemaž, dokud novou instalaci neověříš. Instalátor nemá automatický návrat na předchozí verzi jako dřívější ZIP mechanismus.

## OCR a překlad

- Standardní režim používá vybrané oblasti; automatický režim celý zvolený zdroj, stabilizaci a umístění překladu.
- Oba režimy podporují Windows OCR a místní Tesseract, s volitelným záložním OCR.
- Automatický režim začíná snímáním DXGI. Jestliže Windows neumí vyloučit překryv ze snímání, překryvy se krátce skryjí pro získání čerstvých pixelů přes GDI. Záloha může způsobovat blikání a nemusí fungovat v exkluzivním režimu celé obrazovky. Nutná fyzická přejímka.
- Automatická nastavení ochrany proti výpadku textu, rekonstrukce pozadí a umístění se ukládají do profilu. Zdroj snímání ani souhlas s překladem se neukládají. Výchozí zkratka zastavení je Ctrl+Alt+F8, lze ji změnit.
- Online překlad používá dosavadní rozhraní Google, Microsoft Edge a MyMemory, s nezávislými prodlevami po chybách a celkovým limitem požadavku osm sekund. Oprávnění k použití služeb není doloženo. Nepřidáváme placeného poskytovatele.
- Volitelná disková mezipaměť je ve stávajících i nových profilech výchozím nastavením vypnutá. Uchovává nejvýše 2 000 překladů s hashovanými vstupními klíči; přeložené texty jsou uloženy lokálně bez šifrování. Vymazání mezipaměti odstraní disková i paměťová data; samotné vypnutí stará data neodstraní. Nepřekládej citlivý obsah.

## Sestavení a testy

Na Windows s .NET SDK a Inno Setup 6 spusť z kořene repozitáře:

```powershell
dotnet run --project windows/GameLingo.Tests/GameLingo.Tests.csproj -c Release
.\windows\package-native-test.ps1
```

CI ověřuje OCR, skutečné okno ve třech jazycích, instalační soubory, registraci odinstalace, zástupce Start, přeinstalaci a odinstalování bez ztráty testovacích uživatelských dat. Příprava sestavení sama nepublikuje vydání.

## Starší profily

Soubor `profiles.json` se starým polem GameProfile může aplikace převést po výslovném potvrzení. Zadej původní společné X/Y/šířku/výšku zdroje v pixelech, které starý formát neobsahuje. Neplatnou geometrii odmítne a před nahrazením vytvoří úplnou zálohu `profiles.json.legacy-*.bak`. Nepodporované automatické přiřazení EXE, styl zarovnání a rozdíly rozsahu písma zůstanou v záloze. Profily z různých zdrojových obdélníků nepřeváděj hromadně.

[Rozhraní a technický přehled](NATIVE_UI.md) · [Přejímací testy](ACCEPTANCE.md) · [Licence a závislosti](THIRD_PARTY.md). CI nedokládá fyzický herní výkon, úplnou bezpečnost ani oprávnění k distribuci.
