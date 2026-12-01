# GameLingo – zbývající přejímka a budoucí vývoj

Tento přehled odděluje dosavadní implementaci od skutečně ověřeného chování. Neznamená, že jsou níže uvedené experimenty hotové nebo připravené k veřejnému vydání.

## OCR a přenos titulků

- **PC-001:** Ověřit víceřádkový text, postupné objevování řádků, kratší OCR výpadky, skutečnou změnu obrazu a zmizení textu. Porovnat vstupní snímek, výsledek OCR, překlad, přenesený paket a zobrazení. Původní reprodukovaný výpadek na shodném obrazu byl pokryt regresí; herní ověření nenahrazovat syntetickým testem.
- **PC-007:** Případné další úpravy skládání vět v příběhovém režimu posuzovat podle reálných dialogů. Ověřit prodlevy, chybné spoje, oddělení interaktivních voleb a zachování standardního režimu. Původní omezený experiment je popsán v archivu.
- U přenosu ověřit oddělení kanálů, pořadí a revize zpráv, restart a chování při výpadku zdroje. Nepovažovat přenos UDP za potvrzení vykreslení.
- Ověřit zdrojově řízené skrytí titulků při ztrátě původního textu; pevné časování vypnout pro tento test.

## Android TV – přejímka OCR workeru

Samostatné TV OCR používá neveřejný proces s 15sekundovým watchdogem a hlavní 30sekundovou pojistkou. Ověřit zablokované nativní volání, ukončení pouze workeru, obnovení vazby bez ztráty MediaProjection, nepřekrývající se OCR, odmítnutí opožděného výsledku, opakované selhání, zrušení, změnu zdroje a 4K režii. Zahrnout modrou/žlutou i automatickou oblast, sdílenou paměť jen pro čtení od API 27 a fallback přes pipe na API 26. Ověřit, že mobilní a konzolové OCR nemění chování.

## Budoucí přijímače LG a Samsung

Obě platformy ponecháváme pro pozdější vývoj. Zatím nejsou součástí aktuálního vydání.

- **PC-002:** [LG webOS](webos/README.md) – vizuální a protokolová shoda, dialogové volby, delší texty, ovládání a herní přejímka; viz [testování](webos/TESTOVANI.md).
- **PC-003 až PC-006:** Při budoucí integraci přetestovat instalaci a aktualizaci IPK bez odinstalování, profily konkrétních TV, průvodce přípravou, bezpečné spárování a stav Developer Mode. Dřívější implementace a dílčí fyzické testy nejsou důkazem funkčnosti aktuálního GameLingo.
- [Samsung Tizen](tizen/README.md) – zachovat zdroj přijímače, synchronizaci společného kódu a samostatné testy. Při integraci prověřit certifikáty, instalaci, HDMI a kompatibilitu současného párování.

[Archiv původního backlogu PC-001 až PC-007](https://github.com/CaseyCZ/GameLingo/blob/d2593ad085dfc5b4875606a06c1b3cf82eb31fca/android/common/BACKLOG.md) obsahuje původní scénáře, výsledky, omezení a podrobnou historii. Nemazat testovací důkazy ani autorská oznámení.
