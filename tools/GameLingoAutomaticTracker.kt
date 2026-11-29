package cz.titulky.tv

import kotlin.math.max
import kotlin.math.min
import java.util.UUID

internal data class AutoRect(val left: Float, val top: Float, val right: Float, val bottom: Float) {
    val width get() = right-left
    val height get() = bottom-top
    val center get() = (left+right)/2
    fun valid() = listOf(left,top,right,bottom).all { it.isFinite() && it in 0f..1f } && width >= .07999f && height >= .03999f
    fun overlaps(b: AutoRect): Boolean {
        val i = max(0f,min(right,b.right)-max(left,b.left))*max(0f,min(bottom,b.bottom)-max(top,b.top))
        val union = width*height+b.width*b.height-i
        return union > 0 && i/union >= .35f
    }
}
internal data class AutoZone(val id: String, val name: String, val enabled: Boolean, val rect: AutoRect, val centered: Boolean) {
    fun restoreArea(): AutoZone = if(id=="dialogue") copy(rect=AutoRect(0f,.65f,1f,1f),centered=true)
        else copy(rect=AutoRect(.2f,.2f,.8f,.45f),centered=false)
}
internal data class AutoBlock(val text: String, val rect: AutoRect, val background: Int? = null, val ink: Int? = null) {
    fun output(translated: String): GameLingoZoneBlock {
        // Use the source box for replacement; the old protocol expands tiny labels on encode.
        return GameLingoZoneBlock(translated,rect.center,rect.bottom,rect.width,rect.height,background,ink)
    }
}
internal class GameLingoAutomaticTracker {
    data class Track(val id: String, val zone: String, val block: AutoBlock, val confirmations: Int, val seen: Long, val missingSince: Long? = null)
    private var current = emptyList<Track>()
    val tracks: List<Track> get() = current
    fun clear() { current = emptyList() }
    fun expire(now: Long) {
        current = current.filter { track ->
            now >= track.seen && now-track.seen <= 5000L &&
                (track.missingSince?.let { now >= it && now-it < 800L } ?: true)
        }
    }
    fun observe(zone: String, blocks: List<AutoBlock>, now: Long) {
        expire(now)
        // Brief blur must not flicker a confirmed translation. Unconfirmed
        // noise is removed immediately; missing tracks cannot start OCR output.
        if (blocks.isEmpty()) {
            current = current.filter { it.zone != zone || it.confirmations >= 2 }.map {
                if (it.zone == zone && it.missingSince == null) it.copy(missingSince=now) else it
            }
            return
        }
        val previous = current.filter { it.zone == zone }.toMutableList()
        val next = current.filter { it.zone != zone }.toMutableList()
        for (raw in blocks.take(8)) {
            val text = normalize(raw.text)
            if (text.isEmpty()) continue
            val block = raw.copy(text=text)
            if (next.size >= 64) break
            if (next.any { it.zone == zone && same(it.block,block) }) continue
            val index = previous.indexOfFirst { same(it.block,block) }
            next += if(index >= 0) previous.removeAt(index).let { it.copy(block=stabilized(it.block,block),confirmations=min(2,it.confirmations+1),seen=now,missingSince=null) }
                else Track(UUID.randomUUID().toString(),zone,block,1,now)
        }
        current=next
    }
    companion object {
        private fun stableColor(a:Int?,b:Int?):Int? {
            if(a==null||b==null)return b
            val delta=listOf(16,8,0).maxOf { kotlin.math.abs((a shr it and 255)-(b shr it and 255)) }
            return if(delta<=20)a else b
        }
        private fun stabilized(old:AutoBlock,new:AutoBlock):AutoBlock {
            val a=old.rect;val b=new.rect
            val delta=maxOf(kotlin.math.abs(a.left-b.left),kotlin.math.abs(a.top-b.top),
                kotlin.math.abs(a.right-b.right),kotlin.math.abs(a.bottom-b.bottom))
            return new.copy(rect=if(delta<=.002f)a else b,
                background=stableColor(old.background,new.background),ink=stableColor(old.ink,new.ink))
        }
        fun normalize(text: String) = text.replace(Regex("[\\s\\p{Z}]+")," ").trim()
        fun same(a: AutoBlock,b: AutoBlock) = normalize(a.text)==normalize(b.text) && a.rect.overlaps(b.rect)
    }
}
