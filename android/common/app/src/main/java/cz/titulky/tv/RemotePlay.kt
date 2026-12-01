package cz.caseycz.gamelingo

import android.content.Context
import android.util.Base64
import com.metallic.chiaki.lib.ChiakiLog
import com.metallic.chiaki.lib.CreateError
import com.metallic.chiaki.lib.Regist
import com.metallic.chiaki.lib.RegistEvent
import com.metallic.chiaki.lib.RegistEventCanceled
import com.metallic.chiaki.lib.RegistEventFailed
import com.metallic.chiaki.lib.RegistEventSuccess
import com.metallic.chiaki.lib.RegistInfo
import com.metallic.chiaki.lib.Target

/**
 * Uložené údaje pro Remote Play (PSN Account ID, IP konzole, klíče z párování).
 * Klíče z párování jsou citlivé – zůstávají jen v televizi, v soukromém úložišti aplikace.
 */
class RemotePlayUdaje(context: Context) {
    private val prefs = context.getSharedPreferences("remote_play", Context.MODE_PRIVATE)

    var accountId: String?
        get() = GameLingoCredentialStore.read(prefs, "ps", "account_id")
        set(v) { check(GameLingoCredentialStore.write(prefs, "ps", mapOf("account_id" to v?.trim()))) }

    /** Přihlášení potvrdit až po zápisu na disk; volat mimo hlavní vlákno. */
    fun ulozAccountId(id: String): Boolean = GameLingoCredentialStore.write(prefs, "ps", mapOf("account_id" to id))

    var ipKonzole: String?
        get() = prefs.getString("ip", null)
        set(v) = prefs.edit().putString("ip", v).apply()

    var consoleTarget: Target
        get() = Target.values().firstOrNull { it.value == prefs.getInt("ps_target", Target.PS5_1.value) }
            ?: Target.PS5_1
        set(value) { prefs.edit().putInt("ps_target", value.value).apply() }

    val isPS5: Boolean get() = consoleTarget.value >= 1_000_000
    val consoleType: String get() = if (isPS5) "PS5" else "PS4"

    var registKey: ByteArray?
        get() = GameLingoCredentialStore.read(prefs, "ps", "regist_key")?.let { Base64.decode(it, Base64.NO_WRAP) }
        set(v) { check(GameLingoCredentialStore.write(prefs, "ps", mapOf("regist_key" to v?.let { Base64.encodeToString(it, Base64.NO_WRAP) }))) }

    var rpKey: ByteArray?
        get() = GameLingoCredentialStore.read(prefs, "ps", "rp_key")?.let { Base64.decode(it, Base64.NO_WRAP) }
        set(v) { check(GameLingoCredentialStore.write(prefs, "ps", mapOf("rp_key" to v?.let { Base64.encodeToString(it, Base64.NO_WRAP) }))) }

    val sparovano get() = ipKonzole != null && registKey != null && rpKey != null

    /** Account ID je 8 bajtů zakódovaných v base64 (např. "AbCdEfGhIjk="). */
    fun accountIdBajty(): ByteArray? = accountId?.let {
        runCatching { Base64.decode(it, Base64.DEFAULT) }.getOrNull()
            ?.takeIf { b -> b.size == RegistInfo.ACCOUNT_ID_SIZE }
    }
}

/** Spárování televize s PS5 pomocí 8místného PIN kódu z PS5. */
object Parovani {

    fun sparuj(
        context: Context,
        ip: String,
        pin: Int,
        target: Target = Target.PS5_1,
        log: (String) -> Unit,
        hotovo: (uspech: Boolean, zprava: String) -> Unit
    ) {
        val udaje = RemotePlayUdaje(context)
        val accountId = udaje.accountIdBajty()
        if (accountId == null) {
            hotovo(false, "Chybí PSN Account ID – nejdřív spusť v počítači skript psn-account-id.ps1.")
            return
        }
        val info = RegistInfo(
            target = target,
            host = ip,
            broadcast = false,
            psnOnlineId = null,
            psnAccountId = accountId,
            pin = pin
        )
        val chiakiLog = ChiakiLog(ChiakiLog.Level.ALL.value and ChiakiLog.Level.VERBOSE.value.inv()) { _, text -> log(text) }
        var regist: Regist? = null
        try {
            regist = Regist(info, chiakiLog) { udalost: RegistEvent ->
                when (udalost) {
                    is RegistEventSuccess -> {
                        udaje.consoleTarget = udalost.host.target
                        udaje.ipKonzole = ip
                        val stored = runCatching {
                            udaje.registKey = udalost.host.rpRegistKey
                            udaje.rpKey = udalost.host.rpKey
                        }.isSuccess
                        if (!stored) hotovo(false, "PlayStation: secure storage unavailable")
                        else hotovo(true, "Spárováno s ${udalost.host.serverNickname} ✔")
                    }
                    is RegistEventFailed -> hotovo(false, "Párování selhalo ✘ (špatný PIN, nebo PIN vypršel?)")
                    is RegistEventCanceled -> hotovo(false, "Párování zrušeno.")
                }
                // uvolnění nativního objektu mimo jeho vlastní callback
                Thread { regist?.dispose() }.start()
            }
        } catch (e: CreateError) {
            hotovo(false, "Párování nešlo spustit ✘ (${e.errorCode})")
        }
    }
}
