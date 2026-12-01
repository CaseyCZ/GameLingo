# Windows – přejímka před stabilním vydáním

Fyzické herní testování není uzavřeno. U každého testu zaznamenej commit, běh CI, SHA-256 instalačního souboru, verzi Windows, GPU a ovladač, rozlišení, DPI, HDR/VRR, hru a výsledek (PROŠLO / SELHALO / BLOKOVÁNO).

## Herní funkce a výkon

- Standardní OCR v ručních oblastech; automatické OCR z celého zdroje; DXGI s nativním vyloučením překryvu a záložní čisté GDI snímání při odmítnutí vyloučení.
- Stabilní úkoly, změny počtů, zmizení textu, rychlé dialogy, rekonstrukce pozadí. Prověř zejména blikání při překrytí, návrat vlastního překladu do OCR a skutečné zmizení původního textu.
- Latence p50/p95, přímé BGRA OCR proti BMP (text a geometrie řádků, GDI i DXGI), opakované použití nezměněného snímku a invalidace při změně zdroje, latence a alokace ve 4K.
- Dvacet cyklů Alt+Tab/minimalizace; změny velikosti, DPI a různé monitory; 4K HDR/VRR; NVIDIA, AMD a Intel; Windows 10/11; okno, bezokrajové celé okno a omezení exkluzivního režimu.
- Výpadek sítě a omezování požadavků. Hodinová relace s měřením paměti a počtu handle každých pět minut; porovnání FPS bez překladu a s překladem.

## Instalace, data a rozhraní

- Aktualizace při spuštění, práce offline, zrušené a poškozené stažení, souhlas před stažením i spuštěním instalátoru, skutečná aktualizace přes Setup.exe.
- Nabídka Start, zachování profilů a nastavení, odmítnutí varování Windows a znovuotevření aplikace po zrušené instalaci.
- Převod starších pixelových profilů: známé souřadnice, odmítnutí chybných hranic beze změny původních bajtů, ověření zálohy, výběru profilu, jazyka, stylu a oblastí po převodu. Různé konfigurace monitorů testovat samostatně.
- České, anglické a slovenské rozhraní; zkratka zastavení; skutečné stavy a oznámení.

## Podmínky distribuce

Ověřit skutečné nativní závislosti, kompletní oznámení, odpovídající zdroje a práva k distribuci. CI ani SHA-256 nenahrazují fyzickou nebo licenční přejímku. Bez tichého spouštění nepodepsaného kódu; ověřený podpis vydavatele zatím není k dispozici. Instalátor je testovací.

Přejímka TV OCR je přesunuta do [Android backlogu](../android/common/BACKLOG.md), nikoli odstraněna.
