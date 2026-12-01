# GameLingo pro Windows – rozhraní a technický přehled

Aktuální nativní aplikace vychází z vlastního modro-fialového vzhledu GameLingo. WPF šablony, vektorové dekorace a přizpůsobitelné okno sjednocují hlavní nabídku, režim, rychlost, nastavení, profily a diagnostiku. Nejde již o původní nefunkční vizuální náhled.

## Ovládání

Standardní i automatický režim mají funkční spuštění, výběr zdroje a zastavení. Automatické volby rychlosti, porovnávání textu, ochrany proti výpadku, rekonstrukce a stabilizace umístění odpovídají aktuálnímu režimu. Nastavení vzhledu, která automatická rekonstrukce nepoužívá, se podle režimu přizpůsobují. Stavové údaje vycházejí ze skutečného zachytávání, OCR a překladu. Neplatný zdroj či chybějící oprávnění nesmějí vypadat jako spuštěný překlad.

Profily ukládají nastavení pouze po výslovném uložení; zdroj snímání a online souhlas nejsou trvale ukládány. Zkratku zastavení lze změnit. Ikona aplikace je stejná v okně, nabídce Start, na hlavním panelu a v oznamovací oblasti.

## Lokalizace

Čeština, angličtina a slovenština pokrývají statické XAML popisky, nápovědu, dynamické stavy, oznamovací oblast a volby. Názvy her, oken a technické názvy se nepřekládají. Systémová tlačítka dialogů se řídí jazykem Windows. Neznámé technické chyby mohou obsahovat původní podrobnosti za lokalizovaným vysvětlením.

## Snímání a stabilita

Standardní režim stabilizuje čtení textu při nejistém OCR a potvrzuje změnu či zmizení. Automatický režim používá sledování textových bloků, omezenou rekonstrukci okolního pozadí a opakované použití OCR pouze pro odpovídající snímek a hranice zdroje. Při změně zdroje invaliduje snímek i související data. DXGI využívá generaci snímku, aby se zbytečně neopakovaly otisky; záložní čisté snímání přes GDI otisk čerstvého obrazu znovu vypočítá. Ochrana proti vlastnímu překladu zůstává aktivní. Rekonstrukce pouze přibližuje pozadí, neobnovuje původní textury. Diagnostické čítače neukládají rozpoznaný text ani pixely.

## Ověření

CI sestavuje skutečnou aplikaci a otevírá WPF okno, prochází stránky, ověřuje režimy, ovládání a lokalizace, pořizuje skutečné snímky rozhraní. Testuje OCR na syntetickém obrazu, skrytí a obnovení překryvu při záložním snímání a běžný instalátor. Samotné UI testy nenahrazují herní výkon, kompatibilitu ovladačů, latenci ani dlouhodobou stabilitu překryvu. Viz [přejímka](ACCEPTANCE.md) a [instalace](README.md).

[Historie původních etap vývoje rozhraní](https://github.com/CaseyCZ/GameLingo/blob/d2593ad085dfc5b4875606a06c1b3cf82eb31fca/windows/NATIVE_UI.md).
