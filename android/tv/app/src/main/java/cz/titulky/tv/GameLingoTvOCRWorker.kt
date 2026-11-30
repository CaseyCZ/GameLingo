package cz.caseycz.gamelingo

import android.app.Service
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.ServiceConnection
import android.graphics.Bitmap
import android.graphics.Rect
import android.os.Bundle
import android.os.Build
import android.os.SharedMemory
import android.system.OsConstants
import com.google.mlkit.common.MlKit
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.Message
import android.os.Messenger
import android.os.ParcelFileDescriptor
import android.os.Process
import android.os.SystemClock
import com.google.mlkit.vision.common.InputImage
import com.google.mlkit.vision.text.TextRecognition
import com.google.mlkit.vision.text.latin.TextRecognizerOptions
import java.io.DataInputStream
import java.io.File
import java.nio.ByteBuffer
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean

private object TvOCRWire {
    const val DIALOG=1
    const val YELLOW=2
    const val RAW=3
    const val REPLY=4
    const val MAX_BYTES=32*1024*1024
    const val DEADLINE=15_000L
    fun validSize(w:Int,h:Int,bytes:Int)=w in 1..4096 && h in 1..4320 &&
        w.toLong()*h*4==bytes.toLong() && bytes in 4..MAX_BYTES
}

/** One private same-UID worker. The watchdog is independent of the ML Kit
 * executor and main looper. Killing only this process releases its native
 * work; the projection, overlays, translator and settings stay in the app. */
class GameLingoTvOCRWorker:Service() {
    private val ui=Handler(Looper.getMainLooper())
    private val io=Executors.newSingleThreadExecutor()
    private val watchdog=Executors.newSingleThreadScheduledExecutor()
    private var busy=false
    private var confirmedWorkerProcess=false
    private var failures=0
    private val dialogue by lazy { Ctecka() }
    private val raw by lazy { TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS) }
    private val messenger=Messenger(Handler(Looper.getMainLooper()){ msg ->
        if(msg.sendingUid==Process.myUid())handle(msg)
        true
    })
    override fun onCreate(){
        super.onCreate()
        val name=if(Build.VERSION.SDK_INT>=28)android.app.Application.getProcessName()
            else File("/proc/self/cmdline").readText().substringBefore('\u0000')
        check(name==packageName+":ocr_worker") { "OCR worker must run separately." }
        confirmedWorkerProcess=true
        val timer=watchdog.schedule({Process.killProcess(Process.myPid())},TvOCRWire.DEADLINE,TimeUnit.MILLISECONDS)
        // The default ML Kit content provider runs in the main app process.
        try{MlKit.initialize(applicationContext)}finally{timer.cancel(false)}
    }
    override fun onBind(intent:Intent):IBinder=messenger.binder
    override fun onDestroy(){
        super.onDestroy()
        // A fresh bind must never inherit an abandoned native operation or executor.
        // onCreate verifies this is the dedicated worker process.
        if(confirmedWorkerProcess)Process.killProcess(Process.myPid())
    }
    private fun handle(msg:Message) {
        val reply=msg.replyTo ?: return
        // The framework recycles Message after dispatch; retain only copied metadata.
        val kind=msg.what
        val data=msg.data
        val id=data.getLong("id")
        @Suppress("DEPRECATION")
        val fd=data.getParcelable<ParcelFileDescriptor>("frame")
        @Suppress("DEPRECATION")
        val shared=if(Build.VERSION.SDK_INT>=27)data.getParcelable<SharedMemory>("shared") else null
        fun reject(){
            runCatching { fd?.close() }
            if(Build.VERSION.SDK_INT>=27)runCatching { shared?.close() }
            runCatching { reply.send(Message.obtain(null,TvOCRWire.REPLY).apply { this.data=Bundle().apply { putLong("id",id);putBoolean("ok",false) } }) }
        }
        // Never allow this watchdog to kill the capture process even if the manifest is wrong.
        if(data.getInt("ownerPid")<=0||data.getInt("ownerPid")==Process.myPid()||
            busy||((fd==null)==(shared==null))||kind !in TvOCRWire.DIALOG..TvOCRWire.RAW){reject();return}
        val w=data.getInt("width");val h=data.getInt("height");val n=data.getInt("bytes")
        if(!TvOCRWire.validSize(w,h,n)){reject();return}
        busy=true
        val completed=AtomicBoolean(false)
        var bitmap:Bitmap?=null
        val timer=watchdog.schedule({
            if(completed.compareAndSet(false,true))Process.killProcess(Process.myPid())
        },TvOCRWire.DEADLINE,TimeUnit.MILLISECONDS)
        fun finish(result:Bundle?){
            if(!completed.compareAndSet(false,true))return
            timer.cancel(false)
            bitmap?.recycle();bitmap=null
            busy=false
            if(result==null) {
                if(++failures>=3){Process.killProcess(Process.myPid());return}
            } else failures=0
            val out=result?:Bundle()
            out.putLong("id",id);out.putBoolean("ok",result!=null)
            runCatching { reply.send(Message.obtain(null,TvOCRWire.REPLY).apply { this.data=out }) }
        }
        io.execute {
            try{
                val image=Bitmap.createBitmap(w,h,Bitmap.Config.ARGB_8888)
                try{
                    require(image.byteCount==n)
                    if(Build.VERSION.SDK_INT>=27&&shared!=null){
                        shared.use { memory ->
                            require(memory.size==n)
                            val buffer=memory.mapReadOnly()
                            try{image.copyPixelsFromBuffer(buffer)}finally{SharedMemory.unmap(buffer)}
                        }
                    }else{
                        val bytes=ByteArray(n)
                        try{
                            DataInputStream(ParcelFileDescriptor.AutoCloseInputStream(requireNotNull(fd))).use { it.readFully(bytes) }
                            image.copyPixelsFromBuffer(ByteBuffer.wrap(bytes))
                        }finally{bytes.fill(0)}
                    }
                }catch(e:Exception){image.recycle();throw e}
                finally{
                    runCatching { fd?.close() }
                    if(Build.VERSION.SDK_INT>=27)runCatching { shared?.close() }
                }
                ui.post {
                    bitmap=image
                    try{
                        GameLingoOCRConfig.installWorkerSnapshot(data.getBoolean("menu",true),data.getBoolean("controls"),
                            data.getInt("blue"),data.getInt("yellow"),data.getString("ignored").orEmpty())
                        when(kind){
                            TvOCRWire.DIALOG -> {
                                dialogue.cilovyJazyk=data.getString("target")?:"cs"
                                dialogue.prectiPosledniTitulek(image,hotovo={ result ->
                                    finish(Bundle().apply {
                                        putStringArrayList("text",ArrayList(result.repliky.take(32).map { it.take(4096) }))
                                        putParcelable("box",result.box);putInt("rows",result.radku)
                                        putString("hint",result.napoveda?.take(4096));putParcelable("hintBox",result.napovedaBox)
                                    })
                                },chyba={finish(null)},sourceLanguage=data.getString("source")?:"en",standaloneScreen=true)
                            }
                            TvOCRWire.YELLOW -> dialogue.prectiVolby(image,{ lines ->
                                finish(Bundle().apply { putParcelableArrayList("lines",ArrayList(lines.take(128).map { (text,box) ->
                                    Bundle().apply { putString("text",text.take(500));putParcelable("box",box) }
                                })) })
                            },{finish(null)})
                            TvOCRWire.RAW -> raw.process(InputImage.fromBitmap(image,0)).addOnCompleteListener { task ->
                                if(!task.isSuccessful)finish(null)
                                else finish(Bundle().apply { putParcelableArrayList("lines",ArrayList(task.result.textBlocks
                                    .flatMap { it.lines }.take(256).map { line -> Bundle().apply {
                                        putString("text",line.text.take(500));putParcelable("box",line.boundingBox);putFloat("confidence",line.confidence)
                                    } })) })
                            }
                        }
                    }catch(_:Exception){finish(null)}
                }
            }catch(_:Exception){
                runCatching { fd?.close() }
                if(Build.VERSION.SDK_INT>=27)runCatching { shared?.close() }
                ui.post { finish(null) }
            }
        }
    }
}

/** No image files or large Binder messages: transfer just the selected crop
 * through a pipe. One request at a time; failed/dead workers return no OCR result. */
internal class GameLingoTvOCRClient(context:Context) {
    private val app=context.applicationContext
    private val ui=Handler(Looper.getMainLooper())
    private val io=Executors.newSingleThreadExecutor()
    @Volatile private var remote:Messenger?=null
    @Volatile private var closed=false
    @Volatile private var disconnectedAt=SystemClock.elapsedRealtime()
    @Volatile private var failures=0
    @Volatile private var workerDeaths=0
    private var bound=false
    private var sequence=0L
    private data class Pending(val id:Long,val pipe:ParcelFileDescriptor?,val done:(Bundle?)->Unit)
    @Volatile private var pending:Pending?=null
    private val messenger=Messenger(Handler(Looper.getMainLooper()){ msg ->
        if(msg.what==TvOCRWire.REPLY && msg.sendingUid==Process.myUid()){
            val data=msg.data
            if(data.getLong("id")==pending?.id)finish(if(data.getBoolean("ok"))data else null)
        }
        true
    })
    private val connection=object:ServiceConnection {
        override fun onServiceConnected(name:ComponentName,binder:IBinder){
            if(!closed){remote=Messenger(binder);disconnectedAt=0L}
        }
        override fun onServiceDisconnected(name:ComponentName){disconnected()}
        override fun onBindingDied(name:ComponentName){
            disconnected()
            if(bound){runCatching { app.unbindService(this) };bound=false}
            if(!closed && failures<9 && workerDeaths<3)bind()
        }
        override fun onNullBinding(name:ComponentName){disconnected();failures=9}
    }
    init { bind() }
    private fun bind(){
        bound=runCatching { app.bindService(Intent(app,GameLingoTvOCRWorker::class.java),connection,Context.BIND_AUTO_CREATE) }.getOrDefault(false)
        if(!bound)failures=9
    }
    private fun disconnected(){
        if(!closed&&remote!=null)workerDeaths++
        remote=null
        if(disconnectedAt==0L)disconnectedAt=SystemClock.elapsedRealtime()
        finish(null)
    }
    fun ready()=!closed && failures<9 && workerDeaths<3 && remote!=null && pending==null
    fun unavailableTooLong()=failures>=9 || workerDeaths>=3 ||
        (remote==null && disconnectedAt!=0L && SystemClock.elapsedRealtime()-disconnectedAt>=30_000L)
    private fun finish(result:Bundle?){
        val job=pending?:return
        pending=null
        runCatching { job.pipe?.close() }
        if(result!=null){failures=0;workerDeaths=0} else failures++
        job.done(result)
    }
    private fun submit(kind:Int,bitmap:Bitmap,source:String="en",done:(Bundle?)->Unit){
        ui.post {
            val service=remote
            if(!ready()||service==null){done(null);return@post}
            if(bitmap.config!=Bitmap.Config.ARGB_8888||!TvOCRWire.validSize(bitmap.width,bitmap.height,bitmap.byteCount)){failures++;done(null);return@post}
            val id=++sequence
            val data=Bundle().apply {
                putLong("id",id);putInt("ownerPid",Process.myPid())
                putInt("width",bitmap.width);putInt("height",bitmap.height);putInt("bytes",bitmap.byteCount)
                putString("source",source);putString("target",GameLingoLanguages.target(app))
                putBoolean("menu",GameLingoOCRConfig.filterMenuText);putBoolean("controls",GameLingoOCRConfig.filterChoiceControls)
                putInt("blue",GameLingoOCRConfig.minBlueHeight);putInt("yellow",GameLingoOCRConfig.minYellowHeight)
                putString("ignored",GameLingoOCRConfig.ignoredYellowLines.take(25000))
            }
            fun send(){service.send(Message.obtain(null,kind).apply { this.data=data;replyTo=messenger })}
            // API 27+: one native copy into read-only shared memory, no large JVM byte arrays.
            if(Build.VERSION.SDK_INT>=27){
                val shared=runCatching { SharedMemory.create("gamelingo-ocr",bitmap.byteCount) }.getOrNull()
                if(shared!=null){
                    try{
                        val buffer=shared.mapReadWrite()
                        try{bitmap.copyPixelsToBuffer(buffer)}finally{SharedMemory.unmap(buffer)}
                        check(shared.setProtect(OsConstants.PROT_READ))
                        data.putParcelable("shared",shared)
                        pending=Pending(id,null,done)
                        send()
                    }catch(_:Exception){
                        if(pending!=null)finish(null) else {failures++;done(null)}
                    }finally{shared.close()}
                    return@post
                }
            }
            // API 26 or shared-memory allocation failure: RAM-only bounded pipe fallback.
            val bytes=try{ByteArray(bitmap.byteCount).also { bitmap.copyPixelsToBuffer(ByteBuffer.wrap(it)) }}
                catch(_:Exception){failures++;done(null);return@post}
            val pipe=try{ParcelFileDescriptor.createReliablePipe()}catch(_:Exception){bytes.fill(0);failures++;done(null);return@post}
            pending=Pending(id,pipe[1],done)
            try{
                data.putParcelable("frame",pipe[0])
                send()
                io.execute {
                    try{ParcelFileDescriptor.AutoCloseOutputStream(pipe[1]).use { it.write(bytes) }}
                    catch(_:Exception){runCatching { pipe[1].closeWithError("Frame transfer failed") }}
                    finally{bytes.fill(0)}
                }
            }catch(_:Exception){bytes.fill(0);finish(null)}
            finally{runCatching { pipe[0].close() }}
        }
    }
    @Suppress("DEPRECATION")
    fun prectiPosledniTitulek(bitmap:Bitmap,hotovo:(Ctecka.Titulek)->Unit,chyba:(String)->Unit,
                             sourceLanguage:String,standaloneScreen:Boolean) {
        submit(TvOCRWire.DIALOG,bitmap,sourceLanguage){ data ->
            if(data==null)chyba("Chyba OCR") else hotovo(Ctecka.Titulek(
                data.getStringArrayList("text").orEmpty(),data.getParcelable<Rect>("box"),data.getInt("rows"),
                emptyList(),data.getString("hint"),data.getParcelable<Rect>("hintBox")))
        }
    }
    @Suppress("DEPRECATION")
    fun prectiVolby(bitmap:Bitmap,hotovo:(List<Pair<String,Rect>>)->Unit,chyba:(String)->Unit){
        submit(TvOCRWire.YELLOW,bitmap){ data ->
            if(data==null)chyba("Chyba OCR") else hotovo(data.getParcelableArrayList<Bundle>("lines").orEmpty().mapNotNull { line ->
                line.getParcelable<Rect>("box")?.let { line.getString("text").orEmpty() to it }
            })
        }
    }
    @Suppress("DEPRECATION")
    fun raw(bitmap:Bitmap,done:(List<GameLingoRawOCRLine>?)->Unit){
        submit(TvOCRWire.RAW,bitmap){ data ->
            done(data?.getParcelableArrayList<Bundle>("lines")?.map { line ->
                GameLingoRawOCRLine(line.getString("text").orEmpty(),line.getParcelable<Rect>("box"),line.getFloat("confidence"))
            })
        }
    }
    fun close(){
        closed=true;remote=null
        if(bound){runCatching { app.unbindService(connection) };bound=false}
        finish(null);io.shutdown()
    }
}
