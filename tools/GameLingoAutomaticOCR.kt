package cz.caseycz.gamelingo

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Color
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import com.google.mlkit.vision.common.InputImage
import com.google.mlkit.vision.text.TextRecognition
import com.google.mlkit.vision.text.latin.TextRecognizerOptions
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicLong
import kotlin.math.max

/** One native OCR call and one provider request at a time. Frame buffers are
 * copied only for the scheduled region, never queued or retained by this class. */
internal data class GameLingoRawOCRLine(val text: String, val boundingBox: android.graphics.Rect?, val confidence: Float)

internal class GameLingoAutomaticOCR(
    private val context: Context,
    private val zones: List<AutoZone>,
    private val valid: () -> Boolean,
    private val output: (GameLingoZonePacket) -> Unit,
    private val remoteRead: ((Bitmap, (List<GameLingoRawOCRLine>?) -> Unit) -> Unit)? = null,
    private val remoteReady: () -> Boolean = { true }
) {
    private val ui=Handler(Looper.getMainLooper())
    private val closed=AtomicBoolean(false)
    private val busy=AtomicBoolean(false)
    private val frameAt=AtomicLong(0)
    private val lastAttempt=AtomicLong(0)
    private val baseIntervalMs = GameLingoOCRCadence.automaticZones(GameLingoOCRConfig.mode, !GameLingoTVUi.isTV(context))
    private val pressure = GameLingoOCRDevicePressure(context)
    @Volatile private var recentCostMs = 0L
    private fun intervalMs(now: Long) = GameLingoOCRAdaptiveBudget.interval(
        baseIntervalMs, recentCostMs, pressure.level(now), enabled.size)
    private val source=GameLingoLanguages.game(context)
    private val target=GameLingoLanguages.target(context)
    private val translator=Prekladac(context,target,source)
    private val reader=if(remoteRead==null)TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS) else null
    private fun recognize(bitmap: Bitmap, completed: (List<GameLingoRawOCRLine>?) -> Unit) {
        val remote=remoteRead
        if(remote!=null){remote(bitmap,completed);return}
        requireNotNull(reader).process(InputImage.fromBitmap(bitmap,0)).addOnCompleteListener { task ->
            completed(if(task.isSuccessful)task.result.textBlocks.flatMap { it.lines }.map { GameLingoRawOCRLine(it.text,it.boundingBox,it.confidence) } else null)
        }
    }
    private val enabled=zones.filter { it.enabled && it.rect.valid() }.take(10)
    private val tracker=GameLingoAutomaticTracker()
    private val stability=GameLingoAutomaticConfig.stability(context)
    private val matchBackground=GameLingoAutomaticConfig.matchBackground(context)
    private val translations=mutableMapOf<String,String>()
    private val retries=mutableMapOf<String,Long>()
    private var translating=false
    private var next=0
    @Volatile private var aspect=16f/9f
    private var lastPacket: GameLingoZonePacket?=null
    private var publishedAt=0L
    private data class Lane(val gate: GameLingoFrameGate = GameLingoFrameGate(1000L), @Volatile var confirming: Boolean=true)
    private val lanes=enabled.associate { it.id to Lane() }
    private val tick=object:Runnable {
        override fun run() {
            if(closed.get())return
            if(!valid()){close();return}
            val now=SystemClock.elapsedRealtime()
            if(now-frameAt.get()>(if(busy.get()) 5000L else 2000L))tracker.clear()
            publish(now)
            translate(now)
            ui.postDelayed(this,350L)
        }
    }
    init { ui.post(tick) }
    fun alive()=!closed.get() && valid()
    // The service may stop the entire session; never unlock busy from a timer.
    fun stalled(now: Long) = alive() && GameLingoCaptureWatchdog.mustStop(busy.get(), now-lastAttempt.get())
    fun readyForFrame() = alive() && remoteReady() && enabled.isNotEmpty() && !busy.get() &&
        SystemClock.elapsedRealtime().let { it-lastAttempt.get() >= intervalMs(it) }
    fun close() {
        if(!closed.compareAndSet(false,true))return
        ui.removeCallbacks(tick)
        ui.post { tracker.clear();translations.clear();retries.clear();runCatching{reader?.close()};runCatching{translator.zavri()} }
    }
    /** Called on a decoder/capture thread; readPixels must return a top-left ARGB crop. */
    fun offer(w: Int,h: Int,readPixels: (Int,Int,Int,Int)->IntArray) {
        if(!alive()||w<32||h<32)return
        val now=SystemClock.elapsedRealtime()
        frameAt.set(now)
        aspect=(w.toFloat()/h).coerceIn(.5f,4f)
        if(!remoteReady()||enabled.isEmpty()||now-lastAttempt.get()<intervalMs(now)||!busy.compareAndSet(false,true))return
        lastAttempt.set(now)
        var bitmap:Bitmap?=null
        try {
            val zone=enabled[next%enabled.size];next=(next+1)%enabled.size
            val r=zone.rect
            val x=kotlin.math.ceil(r.left*w).toInt().coerceIn(0,w-1)
            val y=kotlin.math.ceil(r.top*h).toInt().coerceIn(0,h-1)
            val cw=(r.right*w).toInt().coerceAtMost(w)-x
            val ch=(r.bottom*h).toInt().coerceAtMost(h)-y
            if(cw<16||ch<16){busy.set(false);return}
            val pixels=readPixels(x,y,cw,ch)
            require(pixels.size==cw*ch)
            var hash=GameLingoFrameGate.seed(cw,ch)
            // Bound sampling to the selected region, using the last successful read.
            for(row in 0 until ch step max(1,ch/64))for(col in 0 until cw step max(1,cw/192))
                hash=GameLingoFrameGate.mix(hash,pixels[row*cw+col])
            val lane=lanes.getValue(zone.id)
            if(!lane.confirming&&lane.gate.canSkip(hash,now)){busy.set(false);return}
            val image=Bitmap.createBitmap(pixels,cw,ch,Bitmap.Config.ARGB_8888)
            bitmap=image
            recognize(image) primary@{ lines ->
                fun finish(refined: String? = null) {
                try {
                    if(!alive()||lines==null)return
                    val ignored = GameLingoOCRConfig.ignoredBlueEntries
                    val filterMenus = GameLingoOCRConfig.filterMenuText
                    val minimumHeight = GameLingoOCRConfig.minBlueHeight
                    // Filter individual lines before geometry grouping, even
                    // when ML Kit places neighbouring text in separate blocks.
                    val candidates = lines.asSequence()
                        .filter {
                            GameLingoYellowOCRFilter.keepsAutomaticDialogue(refined ?: it.text, filterMenus, ignored) &&
                                GameLingoYellowOCRFilter.meetsMinimumHeight(it.boundingBox?.height() ?: 0, ch, minimumHeight)
                        }.take(128).mapNotNull { line ->
                            val box = line.boundingBox ?: return@mapNotNull null
                            val text = refined ?: line.text
                            val rect = AutoRect(((x+box.left).toFloat()/w).coerceIn(0f,1f),
                                ((y+box.top).toFloat()/h).coerceIn(0f,1f),
                                ((x+box.right).toFloat()/w).coerceIn(0f,1f),
                                ((y+box.bottom).toFloat()/h).coerceIn(0f,1f))
                            GameLingoAutomaticLayout.Line(text,rect)
                        }.toList()
                    val blocks = GameLingoAutomaticLayout.blocks(candidates,zone.centered).map { block ->
                        val rect = block.rect
                        val box = android.graphics.Rect(
                            kotlin.math.floor(rect.left*w-x).toInt(),
                            kotlin.math.floor(rect.top*h-y).toInt(),
                            kotlin.math.ceil(rect.right*w-x).toInt(),
                            kotlin.math.ceil(rect.bottom*h-y).toInt())
                        val colors = palette(pixels,cw,ch,box)
                        block.copy(background=colors.first,ink=colors.second)
                    }
                    tracker.observe(zone.id,blocks,SystemClock.elapsedRealtime(),stability)
                    lane.confirming=tracker.tracks.any { it.zone==zone.id&&(!it.confirmed||it.missingSince!=null) }
                    lane.gate.record(hash,now)
                    publish(SystemClock.elapsedRealtime())
                    translate(SystemClock.elapsedRealtime())
                } catch (_: Exception) {
                    // A malformed or failed recognition never replaces a zone.
                } finally {
                    recentCostMs = GameLingoOCRAdaptiveBudget.record(recentCostMs,SystemClock.elapsedRealtime()-now)
                    image.recycle();busy.set(false)
                }
                }
                // At most one retry per selected zone; retain original geometry.
                // Busy remains set and the original bitmap remains live until
                // the retry completes, including failure and cancellation.
                if (alive() && lines != null &&
                    SystemClock.elapsedRealtime()-now < 150L &&
                    GameLingoOCRAdaptiveBudget.allowsRetry(pressure.level(SystemClock.elapsedRealtime()),recentCostMs)) {
                    val line = lines.singleOrNull()
                        ?.takeIf { GameLingoYellowOCRFilter.keepsAutomaticDialogue(it.text,
                            GameLingoOCRConfig.filterMenuText, GameLingoOCRConfig.ignoredBlueEntries) }
                    val box = line?.boundingBox
                    if (line != null && box != null) {
                        val original = GameLingoOCRPreprocessor.OCRQuality(line.text, line.confidence.toDouble())
                        val candidate = runCatching {
                            GameLingoOCRPreprocessor.retryBitmap(image, pixels, cw, ch, box.height(), original.confidence)
                        }.getOrNull()
                        if (candidate != null) {
                            if (SystemClock.elapsedRealtime()-now < 200L && alive()) {
                                try {
                                    recognize(candidate) { retry ->
                                        val refined = try {
                                            if (retry != null) {
                                                val revised = retry.singleOrNull()
                                                revised?.takeIf {
                                                    GameLingoOCRPreprocessor.shouldAcceptRetry(original,
                                                        GameLingoOCRPreprocessor.OCRQuality(it.text,it.confidence.toDouble()))
                                                }?.text
                                            } else null
                                        } catch (_: Exception) { null }
                                        finally { candidate.recycle() }
                                        finish(refined)
                                    }
                                    return@primary
                                } catch (_: Exception) { candidate.recycle() }
                            } else candidate.recycle()
                        }
                    }
                }
                finish()
            }
        } catch(e:Exception) {
            bitmap?.recycle();busy.set(false)
        }
    }

    // Bounded edge histogram: dominant background, then high-contrast ink.
    private fun palette(pixels:IntArray,w:Int,h:Int,box:android.graphics.Rect):Pair<Int?,Int?> {
        val l=box.left.coerceIn(0,w-1);val r=(box.right-1).coerceIn(l,w-1)
        val t=box.top.coerceIn(0,h-1);val b=(box.bottom-1).coerceIn(t,h-1)
        fun sample(x:Int,y:Int)=pixels[y*w+x] and 0xffffff
        fun key(c:Int)=((c shr 21) and 7)*64+((c shr 13) and 7)*8+((c shr 5) and 7)
        val edges=ArrayList<Int>(48)
        for(i in 0 until 12){
            val x=l+(r-l)*i/11;val y=t+(b-t)*i/11
            edges+=sample(x,t);edges+=sample(x,b);edges+=sample(l,y);edges+=sample(r,y)
        }
        fun dominant(colors:List<Int>):Int? {
            val group=colors.groupBy(::key).values.maxByOrNull{it.size} ?: return null
            if(group.size<maxOf(3,colors.size/4))return null
            return (group.map{it shr 16 and 255}.average().toInt() shl 16) or
                (group.map{it shr 8 and 255}.average().toInt() shl 8) or group.map{it and 255}.average().toInt()
        }
        val bg=dominant(edges) ?: return null to null
        val light=Color.luminance(bg or 0xff000000.toInt())
        val candidates=ArrayList<Int>(192)
        for(y in 0 until 8)for(x in 0 until 24){
            val c=sample(l+(r-l)*x/23,t+(b-t)*y/7)
            val v=Color.luminance(c or 0xff000000.toInt())
            if((maxOf(v,light)+.05f)/(minOf(v,light)+.05f)>=4.5f)candidates+=c
        }
        return bg to dominant(candidates)
    }
    private fun publish(now:Long) {
        if(!alive())return
        tracker.expire(now)
        val ids=tracker.tracks.map{it.id}.toSet()
        translations.keys.retainAll(ids);retries.keys.retainAll(ids)
        val chosen=mutableListOf<Pair<AutoBlock,GameLingoZoneBlock>>()
        for(zone in enabled)for(track in tracker.tracks.filter{it.zone==zone.id}) {
            val value=translations[track.id]?:continue
            if(chosen.any{GameLingoAutomaticTracker.same(it.first,track.block)})continue
            if(chosen.size<32)chosen+=track.block to (if(matchBackground) track.block else track.block.copy(background=null,ink=null)).output(value)
        }
        val font=if(GameLingoTVUi.isTV(context)) context.getSharedPreferences("gamelingo",Context.MODE_PRIVATE).getFloat("directGreen3",1f)
            else if(Propojeni.Vysilac.cilIp!=null) TvProfily.nastaveni(context).getFloat("tvPismo",1f)
            else GameLingoPhoneSubtitleStyle.scale(context)
        val scale=if(font.isFinite())font.coerceIn(.1f,2f) else 1f
        val packet=GameLingoZonePacket(aspect,scale,chosen.map{it.second})
        if(packet!=lastPacket||(packet.blocks.isNotEmpty()&&now-publishedAt>=800L)){
            output(packet);lastPacket=packet;publishedAt=now
        }
    }
    private fun translate(now:Long) {
        if(!alive()||translating)return
        val t=tracker.tracks.firstOrNull{it.confirmed&&it.missingSince==null&&it.id !in translations&&now>=(retries[it.id]?:0L)}?:return
        translating=true
        fun completed(value:String?) {
            ui.post {
                translating=false
                if(!alive())return@post
                val at=SystemClock.elapsedRealtime()
                if(tracker.tracks.any{it.id==t.id&&it.missingSince==null}){
                    if(!value.isNullOrBlank()) {
                        val corrected = GameLingoGlossaryStore.apply(context,t.block.text,value,source,target)
                        translations[t.id] = corrected
                        GameLingoTranslationHistory.append("Automatický",source,target,t.block.text,corrected)
                    } else retries[t.id]=at+2000L
                }
                publish(at)
            }
        }
        try{translator.preloz(t.block.text,{completed(it)},{completed(null)})}catch(e:Exception){completed(null)}
    }
}
