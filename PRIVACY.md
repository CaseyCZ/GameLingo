# GameLingo – Zásady ochrany osobních údajů / Privacy notice

Aktualizováno / Updated: 2026-11-28. Informace pro aktuální testovací distribuci z GitHubu. / Information for the current GitHub test distribution.

## Čeština

GameLingo je nezávislý open-source projekt CaseyCZ. Kontakt k projektu: [profil CaseyCZ](https://github.com/CaseyCZ) a [web projektu](https://caseycz.github.io/). Neposílejte osobní údaje, přihlašovací údaje ani snímky do veřejných Issues. Před vydáním v obchodech je nutné doplnit potvrzenou totožnost a neveřejný kontaktní kanál správce, právní základy, podmínky příjemců a případná mezinárodní předávání.

### Co aplikace zpracovává a proč

- Obraz z kamery, Remote Play nebo systémem povoleného snímání TV: místní OCR pro zjištění textu. Aplikace nepřekládá mikrofon ani zvuk. Diagnostický výřez může zůstat v paměti do vymazání nebo ukončení příslušné relace.
- Rozpoznaný text, zdrojový a cílový jazyk: podle režimu a dostupnosti se posílají přes HTTPS do Google, Microsoft nebo MyMemory pro překlad. Poskytovatelé při síťových požadavcích mohou získat IP adresu a provozní údaje; jejich skutečné doby uchování, právní role a případné předávání nejsou dosud ověřeny. Android mobil obsahuje také lokální ML Kit překlad, který může stahovat modely. TV offline překlad neobsahuje. Podle [dokumentace Google ML Kit](https://developers.google.com/ml-kit/android-data-disclosure) mohou SDK na Androidu a TV odesílat diagnostické a provozní údaje, například verzi aplikace a systému, údaje o zařízení, identifikátory instalace, konfiguraci funkcí, výkon a chyby. Přesný rozsah je nutné ověřit pro skutečně sestavené verze SDK; lokální zpracování obrazu samo o sobě neznamená nulovou telemetrii.
- Přihlášení Xbox/PlayStation: identifikátory účtu, autentizační a registrační údaje pro připojení ke konzoli. Nastavení, spárovaná zařízení a profily jsou uloženy místně; odpojení účtu a odebrání zařízení jsou dostupné v příslušných nabídkách. Přihlášení k externím účtům se řídí pravidly jejich poskytovatelů.
- Spárovaná TV: titulky, parametry zobrazení a údaje nutné k přenosu. Obsah titulků, oblastí a herních textů je při spárovaném přenosu autentizovaný a šifrovaný AES-GCM. Párování, síťové identifikátory, ověřovací zprávy a nastavení stylu nejsou šifrované. Volitelný starší nešifrovaný režim přijímače není určen pro bezpečný přenos; nové mobilní verze jej nepoužívají. Aktualizujte telefon i TV a používejte důvěryhodnou síť.
- Aktualizace: aplikace kontaktuje GitHub pro ověření a stažení vydání; GitHub při tom může zpracovávat síťové údaje.

### Místní uložení a ovládání

Překladová cache může uložit až 20 000 původních a přeložených textů; nejméně používané položky se postupně nahrazují. Není nastaven pevný časový limit. V Nastavení lze cache vypnout a odděleně vymazat. Vypnutí samo o sobě nemusí odstranit již uložené položky. Volitelná historie je ve výchozím stavu vypnutá, má nejvýše 200 záznamů a zůstává v paměti procesu. Vypnutí historie ji vymaže. Nastavení a profily zůstávají do změny či odstranění. Technická diagnostika je oddělená od historie a cache.

Snímání a překlad lze zastavit; používejte jen požadovanou oblast a vyhněte se citlivému obsahu. Pokud nechcete odeslat text externím službám, nepoužívejte online překlad. Místní mazání neodstraňuje případné záznamy u externích poskytovatelů.

### Externí služby a práva

[Google Privacy](https://policies.google.com/privacy) · [ML Kit terms](https://developers.google.com/ml-kit/terms) · [Microsoft Privacy](https://privacy.microsoft.com/privacystatement) · [MyMemory](https://mymemory.translated.net/) · [Sony privacy](https://www.playstation.com/legal/privacy-policy/) · [GitHub privacy](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement).

Podle použitelného práva můžete mít právo na přístup, opravu, výmaz, omezení, přenositelnost, námitku nebo odvolání souhlasu, pokud je zpracování založeno na souhlasu, a stížnost u dozorového úřadu ([ÚOOÚ](https://uoou.gov.cz/)). Pro údaje vedené externími poskytovateli využijte jejich kontakty. Tento dokument popisuje technicky zjištěné chování testovací verze, není potvrzením právní shody ani dokončenou store deklarací.

## English

GameLingo is an independent open-source project by CaseyCZ. Project contact: [CaseyCZ profile](https://github.com/CaseyCZ) and [project website](https://caseycz.github.io/). Do not post personal information, credentials or captures in public issues. Verified controller identity and private contact channel, legal bases, recipient terms and international transfer arrangements must be completed before store distribution.

- Camera, Remote Play and system-authorized TV capture: on-device OCR for text recognition. GameLingo does not translate microphone input or audio. A diagnostic crop may remain in memory until cleared or the relevant session ends.
- Online translation may send recognized text and language choices over HTTPS to Google, Microsoft and MyMemory. Network requests may expose IP addresses and operational metadata; provider retention, legal roles and transfers have not yet been verified. Android mobile also supports local ML Kit translation and may download models. The TV variant has no offline translation model. According to [Google ML Kit data disclosure documentation](https://developers.google.com/ml-kit/android-data-disclosure), Android and TV SDKs may transmit diagnostic and usage metadata such as app and OS versions, device information, installation identifiers, feature configuration, performance and errors. Verify the precise scope against the resolved SDK versions; local image processing does not imply zero telemetry.
- Xbox/PlayStation sign-in uses account identifiers, authentication and registration data to connect to consoles. Settings, paired devices and profiles are local; manage accounts and devices in their respective menus. External accounts are subject to their providers' terms.
- Paired TV subtitle transport carries subtitles and display/connection parameters. Paired subtitle, region and game-text payloads are authenticated and encrypted using AES-GCM. Pairing, network identifiers, verification messages and style settings are not encrypted. The optional legacy receiver mode is unencrypted and is not used by current mobile clients. Update both phone and TV and use a trusted local network.
- Update checks and downloads contact GitHub, which may process network data.

The persistent cache holds up to 20 000 original/translated text entries and evicts least recently used items; no fixed time limit is configured. It can be disabled and cleared separately in Settings; disabling alone does not necessarily delete existing entries. Optional history is off by default, limited to 200 entries in process memory, and cleared when disabled. Settings and profiles remain until changed or removed. Technical diagnostics are separate.

Stop capture at any time and avoid sensitive content. Do not use online translation if you do not want text sent to external services. Local deletion does not remove records external providers may hold. Provider links are listed above. Depending on applicable law, users may have rights of access, correction, deletion, restriction, portability, objection, withdrawal of consent when applicable, and complaint to a supervisory authority. This notice describes observed behavior of the test distribution, not verified legal compliance or a completed store declaration.

## Oprávnění / Permissions

- Mobil: kamera pro OCR a QR kódy, síť pro konzoli, překlad, TV a aktualizace. Telefon nemá požadovat přístup k historii využití aplikací ani přijímat událost startu systému.
- TV: překryv pro titulky, snímání obrazovky po systémovém souhlasu, volitelný přístup k využití aplikací pro rozpoznání aktivního vstupu. Název aplikace v popředí zůstává v místní paměti; bez oprávnění se nevyhledává. Automatické obnovení Remote Play po startu TV je povoleno až po explicitním uložení aktivního režimu; dříve uložená volba se zachová.
- Vlastní aktualizace nadále používají systémový instalátor. Mikrofon a široký přístup k souborům nejsou požadovány. Oznámení a služby v popředí slouží ke stavu relace.

Mobile: camera for OCR and QR pairing, network for consoles, translation, TV and updates; no usage-history or boot permission. TV: subtitle overlay, system-consented screen capture, optional usage access to identify the foreground input (local memory only), boot restoration only after a stored enabled state. Existing stored choices are preserved. The system package installer remains in use for updates. No microphone or broad file permissions are requested. Foreground services and notifications indicate session state.

## Windows / Windows x64

Windows zachytává uživatelem zvolený monitor nebo viditelné okno pomocí DXGI či GDI. Obraz a OCR se zpracovávají místně; aplikace neukládá snímky na disk. Rozpoznaný text a jazyky se po souhlasu posílají službě Google přes HTTPS. Překladová cache je omezena na 1 000 položek v paměti. Profily a slovníky se ukládají do LocalAppData. Aktualizační kontrola kontaktuje GitHub a stažený instalátor zůstává místně, dokud jej uživatel neodstraní. Vybraný monitor může zahrnovat jiné viditelné aplikace; nesnímejte citlivý obsah.

Windows captures a user-selected monitor or visible window via DXGI or GDI. Images and OCR are processed locally; screenshots are not saved to disk. With consent, recognized text and language codes are sent to Google via HTTPS. Translation cache is limited to 1,000 in-memory entries. Profiles and glossaries are saved in LocalAppData. Update checks contact GitHub; downloaded installers remain local until removed by the user. A selected monitor can include other visible applications; avoid sensitive content.
