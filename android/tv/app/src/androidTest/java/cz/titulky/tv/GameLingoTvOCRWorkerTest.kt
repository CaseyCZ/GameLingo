package cz.caseycz.gamelingo

import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.ServiceConnection
import android.os.Bundle
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.Message
import android.os.Messenger
import android.os.ParcelFileDescriptor
import android.os.Process
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import org.junit.Assert.*
import org.junit.Test
import org.junit.runner.RunWith
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicInteger
import java.util.concurrent.atomic.AtomicReference

/** No production fault-injection command: a real private pipe is left blocked,
 * forcing the independent worker deadline to fire. Test runs only on TV device/emulator. */
@RunWith(AndroidJUnit4::class)
class GameLingoTvOCRWorkerTest {
    @Test fun stalledWorkerDiesAndReconnectsWithoutKillingClient(){
        val instrumentation=InstrumentationRegistry.getInstrumentation()
        val context=instrumentation.targetContext
        val first=CountDownLatch(1)
        val died=CountDownLatch(1)
        val reconnected=CountDownLatch(1)
        val completed=CountDownLatch(1)
        val connections=AtomicInteger()
        val remote=AtomicReference<Messenger>()
        val firstBinder=AtomicReference<IBinder>()
        val result=AtomicReference<Bundle>()
        val replies=Messenger(Handler(Looper.getMainLooper()){ message ->
            result.set(message.data);completed.countDown();true
        })
        val connection=object:ServiceConnection {
            override fun onServiceConnected(name:ComponentName,binder:IBinder){
                remote.set(Messenger(binder))
                if(connections.incrementAndGet()==1){firstBinder.set(binder);first.countDown()}
                else reconnected.countDown()
            }
            override fun onServiceDisconnected(name:ComponentName){died.countDown()}
        }
        val blocked=ParcelFileDescriptor.createReliablePipe()
        try{
            assertTrue(context.bindService(Intent(context,GameLingoTvOCRWorker::class.java),connection,Context.BIND_AUTO_CREATE))
            assertTrue("Worker did not bind",first.await(30,TimeUnit.SECONDS))
            fun request(id:Long,fd:ParcelFileDescriptor){
                remote.get().send(Message.obtain(null,3).apply{
                    replyTo=replies
                    data=Bundle().apply{
                        putLong("id",id);putInt("ownerPid",Process.myPid())
                        putInt("width",32);putInt("height",32);putInt("bytes",4096)
                        putParcelable("frame",fd)
                    }
                })
            }
            request(1,blocked[0]);blocked[0].close()
            // Writer remains open and sends no bytes; the worker's read blocks.
            assertTrue("Worker watchdog did not kill the blocked worker",died.await(35,TimeUnit.SECONDS))
            assertTrue("Worker did not reconnect",reconnected.await(45,TimeUnit.SECONDS))
            assertFalse("Old worker binder still alive",firstBinder.get().isBinderAlive)
            assertFalse("Timed-out request returned OCR",completed.await(100,TimeUnit.MILLISECONDS))
            val fresh=ParcelFileDescriptor.createReliablePipe()
            try{
                request(2,fresh[0]);fresh[0].close()
                ParcelFileDescriptor.AutoCloseOutputStream(fresh[1]).use { it.write(ByteArray(4096)) }
                assertTrue("New worker did not answer",completed.await(25,TimeUnit.SECONDS))
                assertEquals(2L,result.get().getLong("id"))
                assertTrue("New worker could not recognize",result.get().getBoolean("ok"))
            }finally{runCatching { fresh[0].close() };runCatching { fresh[1].close() }}
        }finally{
            runCatching { blocked[0].close() };runCatching { blocked[1].close() }
            runCatching { context.unbindService(connection) }
        }
    }
}
