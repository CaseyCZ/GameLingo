# GameLingo – osamostatnění

Tato větev je oddělena od stabilizačního vydání. Nemění veřejná application ID ani podpisové klíče a nesmí publikovat release.

### Současná příprava Androidu a Google TV

Příkaz `python tools/prepare_android_project.py mobile CESTA` připraví mobilní projekt do nové složky. Pro Google TV použij `tv`. Zdrojové soubory, manifesty, Gradle wrapper, přijímače webOS a Tizen i přibalené nativní knihovny jsou součástí GameLingo. Příprava funguje bez sítě. Gradle při prvním sestavení potřebuje Android SDK a závislosti z běžných distribučních serverů.

Společné soubory jsou v `android/common`, rozdíly v `android/mobile` a `android/tv`. Mapa `android/source-files.json` přiřazuje již existující zdroje v `tools` k jejich místu v projektu. Lokalizace a sdílené rozhraní se dál aktualizují z `shared`. Číslo sestavení pochází z `shared/version.json` a z čísla běhu CI.

Původní strom v `vendor/playcaption` slouží k doložení původu licencí a nativních souborů. Staré transformační skripty používají historické regresní kontroly. Sestavení aplikací používá přímo připravený projekt. Namespace aplikace je `cz.caseycz.gamelingo`; třída `cz.titulky.tv.PametObraz` zachovává jméno, které vyžaduje přibalená JNI knihovna.

### Historie převodu

1. **Microsoft OAuth:** vlastní veřejný klient registrovaný v Microsoft Entra, bez client secret v aplikaci. Ověřit přihlášení, XSTS, výpis konzolí, xHome Remote Play a obnovení tokenu. Změna client ID vyžaduje nové přihlášení, starý refresh token není přenositelný.
2. **Android a Google TV:** přesný snapshot 633a847400b6c4bac1e7f034463e7847a53a9590, strom 1adb6b336bc5c22122844e9c26af3783d4344ecf, pod vendor/playcaption. Zachovat původní zdroj, režimy souborů, binárky, licence a atribuci. Jednorázový import smí zapisovat pouze do feature/independence.
3. **CI:** obě Android sestavení používají lokální ověřený strom; stávající patch pipeline je zatím zachována pro srovnání s referenčním buildem. Žádný automatický fallback na původní repozitář. Po ověření postupně integrovat patche přímo do zdrojů a odstranit generování.
4. **Identifikátory:** stabilní veřejná ID, namespace a interní názvy měnit postupně. Protokol TV vyžaduje kompatibilní přechod a test starý telefon/nová TV i opačně.
5. **Migrace:** zachovat profily, QR párování, předvolby, původní podpisy. Keychain bezpečně číst starý klíč, přenést po úspěšném zápisu a validaci. OAuth nové přihlášení.
6. **PlayStation:** nejprve doložit úplný odpovídající zdroj a licence, sestavit Chiaki/shim ze zdroje, prověřit aktuální podporovanou kryptografii, ABI a 16KB kompatibilitu. Nativní výměnu oddělit od importu.

Brány před merge: úspěšné CI všech tří aplikací, shoda zdrojového stromu a licencí, fyzický test párování a Xbox/PS Remote Play. Žádná změna vydání ani Masteru během této etapy.

### Xbox OAuth – 29. 11. 2026

Vlastní veřejný klient 920f5337-cc81-4e3f-a391-cd9ec926c2b9 prošel ručními testy device code, OAuth tokenů, refresh, Xbox Live, XSTS, xHome a načtení konzole. Legacy xCloud transfer scope nebyl předautorizován. Testovací iOS/Android xHome flow pokračuje na ReadyToConnect nebo Provisioned bez žádosti o tento scope. Nejde o potvrzenou kompatibilitu skutečného streamování. Nové přihlášení je nutné; staré credential záznamy se při upgradu nepoužijí. TV pairing, application ID, podpisy a ostatní profily se nemění. Před merge vyžadujeme fyzické testy alespoň 30 minut včetně reconnectu a obnovení aplikace.

### CI – stav importu

Jednorázový import zdrojů úspěšně skončil v běhu 46262128013. Odstraňujeme již nepotřebný import workflow s oprávněním contents:write; zachováváme původní kontrolu, která povoluje pouze build a publish workflow. První nezávislé CI 46265898030 zastavila tato kontrola (186 strukturálních testů, jediný neúspěšný test). Nový běh musí ověřit všechny tři balíčky. Master beze změny.

CI 46266193546: regresní testy prošly, Android/TV selhaly kvůli pořadí transformací zabezpečeného úložiště. Oprava zachovává šifrování Android Keystore, přejmenovává klíče až po bezpečnostní transformaci a izoluje expiraci nového klienta. Regresní test nyní ověřuje jejich skutečnou kombinaci.

### Audit identifikátorů a migrace (body 4–6)

Rozdělení podle kompatibility, nikoli globální nahrazování názvů:

| Identifikátor | Rozhodnutí |
|---|---|
| iOS cz.caseycz.gamelingo.ios, Android cz.caseycz.gamelingo.mobile, TV cz.caseycz.gamelingo.tv | Zachovat přesně; aktualizace existujících instalací. |
| iOS PlayCaptionTV / PlayCaptionDevice, label cz.caseycz.playcaption.udp | Přejmenovat v samostatném čistě refaktorovacím commitu po zeleném baseline CI. Projít všechny Swift reference, testy, XcodeGen a build skripty. |
| iOS Keychain cz.caseycz.playcaption.tvpairing | Migrovat jednotlivé účty bez ztráty tajemství. Nejprve nový záznam, legacy číst jen při errSecItemNotFound. Potvrdit zápis před smazáním starého. Odpojení musí odstranit oba záznamy a zabránit obnovení odvolaného párování. Nepřejmenovávat naslepo. |
| TV SharedPreferences playcaption_iphone_receiver | Zachovat do samostatné transakční migrace; AES-GCM alias cz.caseycz.gamelingo.tv.pairing.v1 již patří GameLingo. Prověřit AAD, reset a revokaci. |
| Android gamelingo_tv_receiver a alias cz.caseycz.gamelingo.receiver.v1 | Již vlastní; neměnit. |
| Android namespace cz.titulky.tv | Blokováno nativním ABI: vendor/playcaption/native/pcobraz.c exportuje Java_cz_titulky_tv_PametObraz_zapni, _stav, _barvy. Přesunout namespace až s kompatibilním vlastním shimem a kontrolou exportů pro arm64-v8a i armeabi-v7a. |
| Chiaki com.metallic.chiaki.lib | Zachovat JNI kontrakt a původní atribuci; nesouvisí s veřejným applicationId. |
| PLAYCAPTION_TV, PC* wire identifikátory | Zachovat jako verzované kompatibilní síťové identifikátory; změna není nutná pro vlastnictví aplikace. |

Bod 5: nový OAuth klient má izolované klíče a vyžaduje nové přihlášení; žádný přenos starého refresh tokenu. Ostatní profily a párování migrovat samostatně. Fyzické akceptační testy: aktualizace bez odinstalování, starý telefon/nová TV a opačně, restart, odpojení a revokace, profily více konzolí. Při selhání zápisu nebo dešifrování nesmí být uživatel považován za úspěšně spárovaného.

Bod 6: původní zdrojová dokumentace a build_chiaki.py jsou nyní ve vendor/playcaption/native. Lock uvádí NDK r21e; před výměnou je třeba ověřit přesný zdroj, licenční pokrytí, podporované kryptografické závislosti, JNI exporty a 16KB ELF/ZIP alignment. Staré binárky zatím neměnit.

Pořadí: zelený nezávislý build → neperzistentní iOS názvy → migrace pairing storage s testy → vlastní nativní build a ABI → případná migrace Android namespace. Neoslabovat testy ani neměnit podpisové klíče.

### Rozhodnutí uživatele – pouze nové párování

Uživatel zatím používá aplikaci sám a výslovně nepožaduje migraci původního TV párování. Nová úložiště iOS/Android/TV proto začínají prázdná, staré záznamy se nečtou ani nekopírují. Nové QR párování je povinné. Neměníme aplikační ID, podpisy, síťový protokol, uložené profily ani OCR nastavení. Staré izolované záznamy nejsou aktivně mazány (pro případ návratu ke starší testovací verzi); v nové verzi nemohou autorizovat spojení. Doplňujeme test odmítnutí starých záznamů a revokace. Fyzická akceptace stále nutná.

### Bod 6 – oddělené kandidátní sestavení PS jádra

Pro iOS již CI kompiluje TP Play/Chiaki ze zdrojů na přesné revizi 482611539977496cad047560c9bc1ebc5809a566. Android/TV zatím používají původní ARM binárky. Nový job pouze v feature/independence zkouší přestavět přesný Chiaki-TV zdroj a pcobraz shim pomocí NDK r28c 28.2.13676358 a OpenSSL 3.5.9 LTS (oficiální SHA-256), původní audio patche ověřuje proti locku. Obě ARM ABI mají kontrolu dynamických exportů, systémových závislostí a ELF 16KB PT_LOAD. Hostitelský protoc 3.20.3 je převzat z původního build kontraktu; archiv má ověřenou velikost, zaznamenaný SHA-256, nikoli ověřený předem známý digest. Kandidát nemá přístup k podpisovým klíčům a jeho binárky nejsou použity v APK. Případný rozdíl ABI zastaví kandidátní build. Licenci OpenSSL 3.5.9 přidáváme jako podklad pro kandidáta, nikoli tvrzení, že je již použita v aplikaci. Po úspěšném build testu následuje review licencí, zdrojových závislostí, fyzické PS4/PS5 a 16KB testy. Zdroje Chiaki/TP Play jsou stále stahované z připnutých upstream revizí; úplná lokální archivace je samostatný zbývající úkol.

První kandidátní CI 46267648561: host audio regrese, sestavení a kontrola ARM64 shimu a generování protobuf prošly až k OpenSSL Configure. OpenSSL 3.5.9 archiv byl ověřen proti očekávanému SHA-256. Configure selhal na hledání aarch64-linux-android-gcc: starý CMake exportoval ANDROID_NDK_HOME, zatímco OpenSSL 3.x používá ANDROID_NDK_ROOT/ANDROID_NDK a runner může mít jiný výchozí NDK. Nový patch explicitně předává vybraný NDK a CC=clang. Zatím bez změny produkčních binárek.

CI #528: OpenSSL 3.5.9 Configure nyní prošel. Kandidát selhal na chybějící deklaraci assert ve třech souborech Oboe. Oprava přidává pouze standardní hlavičku cassert, beze změny audio chování; diff submodulu bude samostatnou součástí kandidátního artefaktu. Produkční knihovny zůstávají beze změny.

Interní iOS názvy sjednoceny: GameLingoIOSApp.swift, GameLingoTVReceiver.swift, GameLingoTVReceiver a GameLingoDiscoveredTV; všechny nalezené reference a strukturální testy upraveny. Licenční atribuce, wire protokol, application ID a uživatelská data neměněny. Android JNI namespace zůstává do ověření vlastního nativního jádra.

### CI rozděleno na základě zpětné vazby

Push do feature/independence s úpravami nativního kandidáta spouští pouze GameLingo · PlayStation native candidate, vlastní rychlé testy a sestavení ARM knihoven. Automatický kompletní build zůstává na Master. Ve feature větvi lze ručně spustit Build & Test s platformou ios, android, tv nebo all; pouze all sestavuje kompletní balíček a zapisuje integrační status. Před integrací je nutné spustit all na přesné finální revizi. CI #529 odhalil další dva Oboe soubory bez cassert; doplněny stejné hlavičky a jejich test. Protoc archiv kontrolován proti digestu pozorovanému v předchozím CI (nikoli nezávisle publikovanému hashi). Žádná výměna produkčních nativních knihoven.

Master vždy provádí kompletní build i při ručním výběru platformy, aby publikátor nikdy nevybral částečný run jako release. Na testovací větvi je výběr jednotlivé platformy povolen.

### Identita Android aplikací – aktuální rozhodnutí

Aplikace zatím nemají uživatele se stávající instalací. Kompatibilita aktualizace takové instalace proto není podmínkou přepisu. Mobil a Google TV dostávají ID `cz.caseycz.gamelingo.mobile` a `cz.caseycz.gamelingo.tv` z vlastní konfigurace modulu GameLingo v `tools/android-resources/app.build.gradle.kts.in`. Obě aplikace používají Kotlin namespace `cz.caseycz.gamelingo`. Třída `cz.titulky.tv.PametObraz` zachovává vazbu na tři JNI exporty a statický callback `snimek` v nyní balené knihovně.

### Zdroje sestavení

Android a TV používají lokální import PlayCaption. Zdroje TP Play pro iOS a Chiaki-TV pro nativního kandidáta včetně použitých submodulů jsou přímo v [repozitáři GameLingo](vendor/ps-sources/README.md). CI je rozbalí z pracovní kopie i na čistém runneru. Ostatní nástroje a externí knihovny mají vlastní zdroje. Ověření APK, IPA a běhu na zařízeních patří do závěrečné integrace.
