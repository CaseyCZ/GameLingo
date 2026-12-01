package cz.caseycz.gamelingo

import android.util.Base64
import org.json.JSONObject
import java.math.BigInteger
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * Získání PSN Account ID přímo v televizi (bez počítače).
 * Stejný postup jako skript psn-account-id.ps1 / Chiaki (AGPL-3.0):
 * přihlášení v prohlížeči → adresa "redirect?code=…" → výměna kódu za token → user_id.
 */
object PsnPrihlaseni {
    private const val KLIENT = "ba495a24-818c-472b-b12d-ff231c1b5745"
    private const val TAJNE = "mvaiZkRsAsI1IBkY"
    const val PRESMEROVANI = "https://remoteplay.dl.playstation.net/remoteplay/redirect"
    private const val TOKEN = "https://auth.api.sonyentertainmentnetwork.com/2.0/oauth/token"

    const val ADRESA_PRIHLASENI =
        "https://auth.api.sonyentertainmentnetwork.com/2.0/oauth/authorize?service_entity=urn:service-entity:psn" +
            "&response_type=code&client_id=$KLIENT&redirect_uri=$PRESMEROVANI&scope=psn:clientapp" +
            "&request_locale=en_US&ui=pr&service_logo=ps&layout_type=popup&smcid=remoteplay&prompt=always&PlatformPrivacyWs1=minimal&"

    /** Vytáhne z adresy kód přihlášení, nebo null. */
    fun kodZAdresy(adresa: String): String? {
        return runCatching {
            val uri = android.net.Uri.parse(adresa.trim())
            if (uri.scheme != "https" || uri.host != "remoteplay.dl.playstation.net" ||
                uri.encodedPath != "/remoteplay/redirect" || uri.userInfo != null ||
                uri.port !in listOf(-1, 443) || uri.fragment != null ||
                uri.getQueryParameter("error") != null) return null
            uri.getQueryParameters("code").singleOrNull()?.takeIf { it.isNotBlank() && it.length <= 4096 }
        }.getOrNull()
    }

    /** Vymění kód za Account ID (base64 z 8 bajtů). Volat mimo hlavní vlákno. */
    fun accountId(kod: String): String {
        val basic = "Basic " + Base64.encodeToString("$KLIENT:$TAJNE".toByteArray(), Base64.NO_WRAP)

        val s1 = URL(TOKEN).openConnection() as HttpURLConnection
        s1.requestMethod = "POST"
        s1.doOutput = true
        s1.instanceFollowRedirects = false
        s1.useCaches = false
        s1.connectTimeout = 8000; s1.readTimeout = 8000
        s1.setRequestProperty("Authorization", basic)
        s1.setRequestProperty("Content-Type", "application/x-www-form-urlencoded")
        val token = try {
            val telo = "grant_type=authorization_code&code=" + URLEncoder.encode(kod, "UTF-8") + "&redirect_uri=$PRESMEROVANI&"
            s1.outputStream.use { it.write(telo.toByteArray()) }
            if (s1.responseCode != 200) throw PsnHttpChyba("token", s1.responseCode)
            JSONObject(s1.inputStream.bufferedReader().use { it.readText() }).getString("access_token")
                .also { require(it.isNotBlank()) }
        } finally { s1.disconnect() }

        val s2 = URL(TOKEN + "/" + URLEncoder.encode(token, "UTF-8")).openConnection() as HttpURLConnection
        s2.instanceFollowRedirects = false
        s2.useCaches = false
        s2.connectTimeout = 8000; s2.readTimeout = 8000
        s2.setRequestProperty("Authorization", basic)
        val userId = try {
            if (s2.responseCode != 200) throw PsnHttpChyba("info", s2.responseCode)
            BigInteger(JSONObject(s2.inputStream.bufferedReader().use { it.readText() }).getString("user_id"))
                .also { require(it.signum() >= 0 && it.bitLength() <= 64) }
        } finally { s2.disconnect() }

        val bajty = ByteBuffer.allocate(8).order(ByteOrder.LITTLE_ENDIAN).putLong(userId.toLong()).array()
        return Base64.encodeToString(bajty, Base64.NO_WRAP)
    }
}
