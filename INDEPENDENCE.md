# GameLingo – osamostatnění

Tato větev je oddělena od stabilizačního vydání. Nemění veřejná application ID ani podpisové klíče a nesmí publikovat release.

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
