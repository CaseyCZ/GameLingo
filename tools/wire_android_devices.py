#!/usr/bin/env python3
"""Wire GameLingo's device library into the existing Android/TV Remote Play core.

This moves device management to GameLingo-owned Kotlin views. It preserves the
actual Sony/Microsoft login, Chiaki PS5 keys, Xbox WebRTC, TV discovery/receiver.
"""
from pathlib import Path
import sys
from patch_xbox_identity import apply as patch_xbox_identity
from tv_translation_policy import tv_variant

SRC = Path("app/src/main/java/cz/titulky/tv")

def one(data, before, after, file):
    count=data.count(before)
    if count!=1:
        raise RuntimeError(f"{file}: expected one device UI anchor, found {count}: {before[:110]}")
    return data.replace(before,after,1)

def main():
    if len(sys.argv)!=2:
        raise SystemExit("Usage: wire_android_devices.py <upstream>")
    upstream=Path(sys.argv[1])
    folder=upstream/SRC
    for name in ("GameLingoDeviceCenter.kt","GameLingoPlayStationConsoles.kt","GameLingoFirstRun.kt","GameLingoAbout.kt","GameLingoNavigation.kt","GameLingoUIContract.kt","GameLingoVisualKit.kt","GameLingoLanguages.kt","GameLingoTVUi.kt","GameLingoTVPairing.kt","GameLingoWireCrypto.kt","GameLingoPSLoginPIN.kt"):
        original=Path(__file__).with_name(name)
        (folder/name).write_text(original.read_text(encoding="utf-8"),encoding="utf-8")

    xbox_file = folder / "XboxSpojeni.kt"
    xbox_code = one(xbox_file.read_text(encoding="utf8"),
        "RtpTransceiver.RtpTransceiverDirection.SEND_RECV",
        "RtpTransceiver.RtpTransceiverDirection.RECV_ONLY", "Xbox receive-only audio")
    xbox_file.write_text(xbox_code, encoding="utf8")

    mobile_dashboard = not tv_variant(upstream)
    # P2.1 QR parser shared; scanner dependency restricted to mobile.
    (folder/"GameLingoPairingQR.kt").write_text(Path(__file__).with_name("GameLingoPairingQR.kt").read_text(encoding="utf8"),encoding="utf8")
    scanner = "GameLingoQRScanner.kt" if mobile_dashboard else "GameLingoQRScannerTV.kt"
    (folder/"GameLingoQRScanner.kt").write_text(Path(__file__).with_name(scanner).read_text(encoding="utf8"),encoding="utf8")
    if not mobile_dashboard:
        (folder/"GameLingoQRDisplay.kt").write_text(Path(__file__).with_name("GameLingoQRDisplay.kt").read_text(encoding="utf8"),encoding="utf8")
    if mobile_dashboard:
        gradle=upstream/"app/build.gradle.kts"
        g=gradle.read_text(encoding="utf8")
        g=one(g,'dependencies {','dependencies {\n    implementation("com.journeyapps:zxing-android-embedded:4.3.0")',"mobile QR scanner dependency")
        # Standalone camera is compiled only into the mobile APK.
        g=one(g,'dependencies {','dependencies {\n    implementation("androidx.activity:activity:1.8.2")\n    implementation("androidx.camera:camera-core:1.5.2")\n    implementation("androidx.camera:camera-camera2:1.5.2")\n    implementation("androidx.camera:camera-lifecycle:1.5.2")\n    implementation("androidx.camera:camera-view:1.5.2")',"mobile camera dependencies")
        gradle.write_text(g,encoding="utf8")
        module=Path(__file__).with_name("GameLingoCameraActivity.kt")
        (folder/module.name).write_text(module.read_text(encoding="utf8"),encoding="utf8")
        manifest=upstream/"app/src/main/AndroidManifest.xml"
        m=manifest.read_text(encoding="utf8")
        if 'android.permission.CAMERA' not in m:
            m=one(m,'    <application','    <uses-permission android:name="android.permission.CAMERA"/>\n    <application',"mobile camera permission")
        m=one(m,'    <application','    <uses-feature android:name="android.hardware.camera" android:required="false"/>\n    <application',"optional camera hardware")
        m=one(m,'    </application>','        <activity android:name=".GameLingoCameraActivity" android:exported="false" android:screenOrientation="portrait"/>\n    </application>',"mobile camera activity")
        manifest.write_text(m,encoding="utf8")
    unit_dir=folder.parents[4]/"test/java/cz/titulky/tv"
    unit_dir.mkdir(parents=True,exist_ok=True)
    (unit_dir/"GameLingoPairingQRTest.kt").write_text(Path(__file__).with_name("GameLingoPairingQRTest.kt").read_text(encoding="utf8"),encoding="utf8")
    # The Android TV pairing code may select 41990-41993, but the
    # upstream mobile subtitle sender independently used 41989 for ALL
    # PCT1/PCV1 data. Route caption, choices, preview and clear through
    # the asynchronously refreshed GameLingoTVPairing port cache.
    transport = folder/"Propojeni.kt"
    src = transport.read_text(encoding="utf-8")
    sender_marker = "    object Vysilac {"
    if src.count(sender_marker) != 1:
        raise RuntimeError("Android TV subtitle sender anchor changed")
    prefix, sender = src.split(sender_marker, 1)
    for old, new, label in (
        (
            'data.forEach { s.send(DatagramPacket(it, it.size, kam, PORT_TITULKY)) }',
            'data.forEach { GameLingoTVPairing.sendSigned(s, ip, kam, it, GameLingoTVPairing.portFor(ip)) }',
            "Android subtitle clear",
        ),
        (
            's.send(DatagramPacket(cil.third, cil.third.size, kam, PORT_TITULKY))',
            'GameLingoTVPairing.sendSigned(s, cil.first, kam, cil.third, GameLingoTVPairing.portFor(cil.first))',
            "Android caption immediate delivery",
        ),
        (
            's.send(DatagramPacket(data, data.size, kam, PORT_TITULKY))',
            'GameLingoTVPairing.sendSigned(s, ip, kam, data, GameLingoTVPairing.portFor(ip))',
            "Android caption repeat",
        ),
        (
            's.send(DatagramPacket(v, v.size, kam, PORT_TITULKY))',
            'GameLingoTVPairing.sendSigned(s, ip, kam, v, GameLingoTVPairing.portFor(ip))',
            "Android game text/choices repeat",
        ),
    ):
        sender = one(sender, old, new, label)
    # Do not replay an expired subtitle when the TV receiver restarts.
    # Keep the expiry monotonic, and send an explicit clear with a new sequence.
    sender = one(sender,
        '        @Volatile private var doba = 0L',
        '        @Volatile private var doba = 0L\n        private var captionDeadline = 0L',
        "caption monotonic deadline")
    sender = one(sender,
        'text = t; ukazkaText = t; doba = 15_000;',
        'text = t; ukazkaText = t; doba = 15_000; captionDeadline = android.os.SystemClock.elapsedRealtime() + 15_000L;',
        "preview caption deadline")
    sender = one(sender,
        '                text = t; doba = d; napoveda = n; barvy = b',
        '''                if (t != text) {
                    captionDeadline = if (t.isEmpty()) 0L else android.os.SystemClock.elapsedRealtime() +
                        (if (d > 0L) d.coerceAtMost(15_000L) else 6_000L)
                }
                text = t; doba = d; napoveda = n; barvy = b''',
        "caption deadline only for new text")
    sender = one(sender,
        '        private fun zprava(): ByteArray = synchronized(zamek) {',
        '''        private fun zprava(): ByteArray = synchronized(zamek) {
            val remaining = (captionDeadline - android.os.SystemClock.elapsedRealtime()).coerceAtLeast(0L)
            if (text.isNotEmpty() && remaining == 0L) {
                text = ""; doba = 0L; barvy = null; captionDeadline = 0L
                cislo++
            } else if (text.isNotEmpty()) {
                doba = remaining
            } else {
                doba = 0L; captionDeadline = 0L
            }''',
        "expire caption before serializing")
    # Stop idle heartbeat traffic from retaining the receiver's source lease.
    # Keep the selected TV and its profile so a later Start can reuse them.
    sender = one(sender,
        '        /** Každou sekundu aktuální stav; stará smyčka nesmí po změně cíle ožít. */',
        '''        /** Same authenticated TV, new network address; retain current source-driven caption state. */
        fun obnovOverenyCil(old: String, new: String, expected: Long): Boolean = synchronized(zamek) {
            if (cilIp != old || generace != expected || old == new || !RemotePlayService.aktivni) return@synchronized false
            generace++
            prenos.reset(generace)
            cilIp = new
            spustOpakovani(generace)
            true
        }

        fun stopGameData() = synchronized(zamek) {
            if (cilIp == null) return@synchronized
            // Invalidate already queued senders, then send a new clear snapshot.
            generace++
            prenos.reset(generace)
            text = ""; napoveda = ""; doba = 0L; barvy = null
            ukazkaText = ""; upravaDo = 0L
            volbyText = ""; vybrana = -1; volbyUpravaDo = 0L
            trvaleOblast = false; pribehRidi = false
            cislo++; cisloVoleb++
            posliTed()
            posliData { zpravaVoleb() }
            oblastTitulku(floatArrayOf(0f, 0f, 1f, 1f), false)
            spustOpakovani(generace)
        }

        /** Každou sekundu aktuální stav; stará smyčka nesmí po změně cíle ožít. */''',
        "stop game data while retaining receiver selection")
    sender = one(sender,
        '''                                    if (!pribehRidi) {
                                        val data = zprava()''',
        '''                                    val live = RemotePlayService.aktivni
                                    if (live) GameLingoTVPairing.verifyActive(ip, relace)
                                    val now = System.currentTimeMillis()
                                    val repeatDialogue = !pribehRidi && (live || now < upravaDo)
                                    val repeatChoices = cisloVoleb > 0 && (live || now < volbyUpravaDo)
                                    if (repeatDialogue) {
                                        val data = zprava()''',
        "bound idle dialogue preview repeats")
    sender = one(sender,
        '                                    if (cisloVoleb > 0) {',
        '                                    if (repeatChoices) {',
        "bound idle choices preview repeats")
    sender = one(sender,
        '                                    if (!pribehRidi || cisloVoleb > 0) prenos.vysledek(relace, null)',
        '                                    if (repeatDialogue || repeatChoices) prenos.vysledek(relace, null)',
        "report actual repeats only")
    if mobile_dashboard:
        # Camera caption refresh uses the existing authenticated sender,
        # but never overrides an active console or receiver session.
        sender = one(sender, '        fun stopGameData() = synchronized(zamek) {',
            '''        fun cameraCaption(value: String, duration: Long) = synchronized(zamek) {
            val ip = cilIp ?: return@synchronized
            if (RemotePlayService.aktivni || PrijemService.bezi) return@synchronized
            if (value.isNotEmpty() && !GameLingoTVPairing.connected(ip)) return@synchronized
            text = value; doba = duration.coerceIn(0L, 6000L); napoveda = ""; barvy = null
            captionDeadline = if (value.isEmpty()) 0L else android.os.SystemClock.elapsedRealtime() + doba
            cislo++
            posliTed()
        }

        fun stopGameData() = synchronized(zamek) {''',
            "authenticated mobile camera caption refresh")
        # PCV1 already accepts these optional fields on GameLingo TV.
        # Keep the legacy yellow ROI, selected item and text positions unchanged.
        module = Path(__file__).with_name("GameLingoOrangeOutput.kt")
        (folder/module.name).write_text(module.read_text(encoding="utf-8"), encoding="utf-8")
        sender = one(sender,
            '        @Volatile private var volbyUpravaDo = 0L',
            '''        private var orangeOutput = GameLingoOrangeOutput.defaults()
        private var orangePreview: String? = null
        private var orangePreviewUntil = 0L
        private val orangePreviewHandler = android.os.Handler(android.os.Looper.getMainLooper())
        private val clearOrangePreview = Runnable {
            synchronized(zamek) {
                if (orangePreview != null && android.os.SystemClock.elapsedRealtime() >= orangePreviewUntil) {
                    orangePreview = null; orangePreviewUntil = 0L; cisloVoleb++
                    posliData { zpravaVoleb() }
                }
            }
        }

        fun nastavOranzovyVystup(rect: FloatArray, preview: String? = null) {
            if (!GameLingoOrangeOutput.valid(rect)) return
            synchronized(zamek) {
                orangeOutput = rect.copyOf()
                orangePreviewHandler.removeCallbacks(clearOrangePreview)
                orangePreview = preview?.takeIf { cilIp != null && volbyText.isBlank() }
                orangePreviewUntil = if (orangePreview != null) android.os.SystemClock.elapsedRealtime() + 3000 else 0L
                cisloVoleb++
                if (orangePreview != null) orangePreviewHandler.postDelayed(clearOrangePreview, 3000)
                posliData { zpravaVoleb() }
            }
        }

        @Volatile private var volbyUpravaDo = 0L''', "orange sender state")
        sender = one(sender,
            '                if (t == volbyText && vyb == vybrana) return',
            '''                if (t.isNotBlank() && orangePreview != null) {
                    orangePreviewHandler.removeCallbacks(clearOrangePreview)
                    orangePreview = null; orangePreviewUntil = 0L
                }
                if (t == volbyText && vyb == vybrana) return''', "real choices take precedence")
        sender = one(sender,
            '            "$VOLBY\\t$cisloVoleb\\t$ramecek\\t${o[0]}\\t${o[1]}\\t${o[2]}\\t${o[3]}\\t$vybrana\\t${escapuj(volbyText)}".toByteArray(Charsets.UTF_8)',
            '''            val preview = orangePreview?.takeIf {
                volbyText.isBlank() && android.os.SystemClock.elapsedRealtime() < orangePreviewUntil
            }
            val displayText = preview ?: volbyText
            val selection = if (preview != null) -2 else vybrana
            val r = orangeOutput
            val suffix = r.joinToString(separator = "\\t", prefix = "\\t")
            "$VOLBY\\t$cisloVoleb\\t$ramecek\\t${o[0]}\\t${o[1]}\\t${o[2]}\\t${o[3]}\\t$selection\\t${escapuj(displayText)}$suffix".toByteArray(Charsets.UTF_8)''',
            "PCV1 orange suffix")
        reset = 'volbyText = ""; vybrana = -1; volbyUpravaDo = 0L'
        if sender.count(reset) != 2:
            raise RuntimeError("Expected target change and stop choice resets")
        sender = sender.replace(reset, reset + '''
                orangePreviewHandler.removeCallbacks(clearOrangePreview)
                orangePreview = null; orangePreviewUntil = 0L''')
        sender = one(sender,
            'val repeatChoices = cisloVoleb > 0 && (live || now < volbyUpravaDo)',
            'val repeatChoices = cisloVoleb > 0 && (live || now < volbyUpravaDo || android.os.SystemClock.elapsedRealtime() < orangePreviewUntil)',
            "bounded orange preview repeats")

    # SEC-02: remove the account migration implementation, including the
    # credential-bearing DATA response and its client. This is independent
    # of the signed subtitle receiver and of console registration/login.
    start = prefix.index('    /**\n     * „+ Přidat Android zařízení“')
    end = prefix.index('    // ================================================================ TELEVIZE', start)
    prefix = prefix[:start] + prefix[end:]
    start = prefix.index('        // převzetí spárování telefonem')
    end = prefix.index('        private fun odpovez(', start)
    prefix = prefix[:start] + prefix[end:]
    start = prefix.index('        private fun sparovani(s: DatagramSocket')
    end = prefix.index('\n        }', start) + len('\n        }')
    prefix = prefix[:start] + '''        private fun sparovani(s: DatagramSocket, p: DatagramPacket, casti: List<String>) {
            // Reject legacy clients without ever accessing console credentials.
            odpovez(s, p, "$SPAROVANI\\tCHYBA\\tzakazano")
        }''' + prefix[end:]
    start = prefix.index('    fun sparovaniDotaz(')
    end = prefix.index('\n    }', start) + len('\n    }')
    prefix = prefix[:start] + prefix[end:]
    for forbidden in ('Propojeni.Pridani', 'sparovaniDotaz(', 'XboxUcet.prevezmi(', 'XboxUcet.proPredani('):
        if forbidden in prefix:
            raise RuntimeError("Legacy account transfer remains: " + forbidden)
    # The old exporter/importer is not merely unreachable: remove it.
    xbox = folder / "XboxUcet.kt"
    xbox_source = xbox.read_text(encoding="utf-8")
    start = xbox_source.index('    /**\n     * Pro „Vyhledat televizi“ v telefonu:')
    end = xbox_source.index('    fun ulozKonzoli(', start)
    xbox_source = xbox_source[:start] + xbox_source[end:]
    if 'fun proPredani(' in xbox_source or 'fun prevezmi(' in xbox_source:
        raise RuntimeError("Obsolete Xbox account migration remains")
    xbox.write_text(xbox_source, encoding="utf-8")

    transport.write_text(prefix + sender_marker + sender, encoding="utf-8")

    registration=folder/"RemotePlay.kt"
    source=registration.read_text(encoding="utf-8")
    source=one(source,
        "    var registKey: ByteArray?",
        "    var consoleTarget: Target\n        get() = Target.values().firstOrNull { it.value == prefs.getInt(\"ps_target\", Target.PS5_1.value) }\n            ?: Target.PS5_1\n        set(value) { prefs.edit().putInt(\"ps_target\", value.value).apply() }\n\n    val isPS5: Boolean get() = consoleTarget.value >= 1_000_000\n    val consoleType: String get() = if (isPS5) \"PS5\" else \"PS4\"\n\n    var registKey: ByteArray?",
        "persist actual target")
    source=one(source,
        "        pin: Int,\n        log: (String) -> Unit,",
        "        pin: Int,\n        target: Target = Target.PS5_1,\n        log: (String) -> Unit,",
        "explicit registration target parameter")
    source=one(source,
        "target = Target.PS5_1,",
        "target = target,",
        "native registration target")
    source=one(source,
        "                        udaje.ipKonzole = ip",
        "                        udaje.consoleTarget = udalost.host.target\n                        udaje.ipKonzole = ip",
        "record successful registration target")
    registration.write_text(source, encoding="utf-8")

    # Story-mode packets bypass Vysilac. Protect the independent socket too.
    story=folder/"PribehSpojeni.kt"
    source=story.read_text(encoding="utf-8")
    source=one(source, 'sit.connect(InetAddress.getByName(ip), port)',
        'sit.connect(InetAddress.getByName(ip), GameLingoTVPairing.storyPort(ip))', "story port")
    source=one(source, 'runCatching { sit.send(DatagramPacket(data, data.size)) }',
        'runCatching { val signed = GameLingoTVPairing.signedPacket(ip, data); sit.send(DatagramPacket(signed, signed.size)) }',
        "signed story messages")
    source=one(source, 'repeat(3) { runCatching { socket?.send(DatagramPacket(data, data.size)) } }',
        'repeat(3) { runCatching { val signed = GameLingoTVPairing.signedPacket(ip, data); socket?.send(DatagramPacket(signed, signed.size)) } }',
        "signed story clear")
    story.write_text(source, encoding="utf-8")
    service=folder/"RemotePlayService.kt"
    source=service.read_text(encoding="utf-8")
    source=one(source, "        super.onCreate()",
        "        super.onCreate()\n        GameLingoTVPairing.initialize(this)", "background sender context")
    source=one(source,
        '        if (pripojeno()) zastav("Remote Play zastaveno.")\n        ukonciStareSpojeni()',
        '        if (pripojeno()) zastav("Remote Play zastaveno.")\n'
        '        if (telefon) Propojeni.Vysilac.stopGameData()\n'
        '        ukonciStareSpojeni()',
        "clear queued TV game data on service destruction")
    source=one(source,
        "                val ps5 = seznam.firstOrNull { it.ip == ip } ?: seznam.firstOrNull { it.typ == \"PS5\" }\n                if (ps5 != null && ps5.ip != ip) udaje.ipKonzole = ps5.ip\n                ps5?.stav == \"zapnutá\"",
        "                val selected = seznam.firstOrNull { it.ip == ip && it.typ == udaje.consoleType }\n                selected?.stav == \"zapnutá\"",
        "do not substitute another console")
    source=one(source,
        "val hevc = telefon && !prefsObraz.getBoolean(\"bezHevc\", false) && umiHevc()",
        "val hevc = udaje.isPS5 && telefon && !prefsObraz.getBoolean(\"bezHevc\", false) && umiHevc()",
        "PS4 H264")
    source=one(source,
        "ConnectInfo(ps5 = true, host = ip,",
        "ConnectInfo(ps5 = udaje.isPS5, host = ip,",
        "native PS4 or PS5 stream")
    source=one(source,
        "HledacPS.hledej(1500, primaIp = udaje.ipKonzole).any { it.typ == \"PS5\" && it.stav == \"zapnutá\" }",
        "HledacPS.hledej(1500, primaIp = udaje.ipKonzole).any { it.ip == udaje.ipKonzole && it.typ == udaje.consoleType && it.stav == \"zapnutá\" }",
        "selected console switch availability")
    # Scope PS4/PS5 delayed work to the native session that scheduled it.
    # The existing event guard alone cannot protect delayed warmups.
    start = source.index("    private fun onUdalost(udalost: Event) {")
    end = source.index("    /** Ukončit všechna spojení", start)
    ps_events = source[start:end]
    ps_events = one(ps_events,
        '                hlidaniPs5.pripojeno(session)',
        '                val connectedSession = session ?: return\n                val connectedGeneration = relaceCteni.get()\n                hlidaniPs5.pripojeno(session)',
        "PS session identity for delayed tasks")
    ps_events = one(ps_events,
        '                ui.postDelayed({ if (session != null) runCatching { AutoStart.uspech(this) } }, 60_000)',
        '                ui.postDelayed({\n                    if (session === connectedSession && connectedGeneration == relaceCteni.get() && bezi)\n                        runCatching { AutoStart.uspech(this) }\n                }, 60_000)',
        "PS delayed success belongs to current session")
    ps_events = one(ps_events,
        '                ui.postDelayed({ zahrejCtecku() }, 1500)',
        '                ui.postDelayed({\n                    if (session === connectedSession && connectedGeneration == relaceCteni.get() && bezi) zahrejCtecku()\n                }, 1500)',
        "PS delayed OCR warmup belongs to current session")
    ps_events = one(ps_events,
        '''            is LoginPinRequestEvent -> {
                automat = false
                val duvod = "PS5 chce PIN pro přihlášení – zatím nepodporováno ✘"
                zastav(duvod)
                obrazStav.ukonciChybou(duvod)
                stopSelf()
            }''',
        '''            is LoginPinRequestEvent -> {
                val requesting = session ?: return
                stav = GameLingoLanguages.ui(this, "Zadej přihlašovací PIN PlayStation")
                GameLingoPSLoginPIN.request(this,
                    submit = { pin ->
                        if (session === requesting && !zanikla) {
                            runCatching { requesting.setLoginPin(pin) }.onFailure {
                                automat = false
                                zastav(GameLingoLanguages.ui(this, "PlayStation odpojen"))
                                stopSelf()
                            }
                        }
                    },
                    cancel = {
                        if (session === requesting && !zanikla) {
                            automat = false
                            zastav(GameLingoLanguages.ui(this, "PlayStation odpojen"))
                            stopSelf()
                        }
                    })
            }''', "support native PlayStation login PIN")
    ps_events = one(ps_events, "                val connectedSession = session ?: return",
        "                GameLingoPSLoginPIN.clear(this)\n                val connectedSession = session ?: return", "clear login PIN after connection")
    source = source[:start] + ps_events + source[end:]
    source = one(source, "    private fun zastav(zprava: String, ukazat: Boolean = true) {",
        "    private fun zastav(zprava: String, ukazat: Boolean = true) {\n        GameLingoPSLoginPIN.clear(this)", "clear login PIN on stop")
    source = one(source, "            session = null\n            ukonciStareSpojeni()\n            val s = Session(info, logSoubor, false)",
        "            GameLingoPSLoginPIN.clear(this)\n            session = null\n            ukonciStareSpojeni()\n            val s = Session(info, logSoubor, false)", "clear PIN before new native session")
    source = one(source, "        zanikla = true\n        ui.removeCallbacks(pribehHlidac)",
        "        zanikla = true\n        GameLingoPSLoginPIN.clear(this)\n        ui.removeCallbacks(pribehHlidac)", "clear login PIN on destroy")
    service.write_text(source, encoding="utf-8")

    profiles=folder/"TvProfily.kt"
    text=profiles.read_text(encoding="utf-8")
    insert='''    fun odeber(id: String) {
        val entry = najdi(id) ?: return
        val k = klic(id)
        val ids = prefs.getStringSet("ids", emptySet()).orEmpty() - id
        val editor = prefs.edit()
            .putStringSet("ids", ids)
            .remove("$k.jmeno").remove("$k.ip").remove("$k.platforma")
        if (posledniId == id) editor.remove("posledni")
        editor.apply()
        if (aktivniId == id) aktivniId = null
    }

'''
    text=one(text,"    fun vyber(id: String) {",insert+"    fun vyber(id: String) {","TvProfily device removal")
    if mobile_dashboard:
        text=one(text, 'private val KLICE = setOf("tvX",',
            'private val KLICE = setOf("orangeL", "orangeT", "orangeR", "orangeB", "orangeFont", "orangeLocked", "tvX",',
            "migrate first receiver orange preferences")
    profiles.write_text(text,encoding="utf-8")
    from console_credential_security import install_console_security
    install_console_security(folder)
    patch_xbox_identity(folder)
    print("GameLingo Android/TV: independent device center + secure multi-PS5 saved console switching installed")

if __name__=="__main__":
    main()
