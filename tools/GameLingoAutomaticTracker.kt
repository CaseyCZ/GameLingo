package cz.caseycz.gamelingo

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
        // No lifetime limit for visible text; source loss is handled by the frame watchdog.
        current = current.filter { now >= it.seen && (it.missingSince?.let { since -> now >= since } ?: true) }
    }
    fun observe(zone: String, blocks: List<AutoBlock>, now: Long) {
        expire(now)
        val priorOrder = current.mapIndexed { index, track -> track.id to index }.toMap()
        val previous = current.filter { it.zone == zone }.toMutableList()
        val next = current.filter { it.zone != zone }.toMutableList()
        for (raw in blocks.take(32)) {
            val text = normalize(raw.text)
            if (text.isEmpty()) continue
            val block = raw.copy(text=text)
            if (next.size >= 64) break
            if (next.any { it.zone == zone && same(it.block,block) }) continue
            val index = previous.indexOfFirst { same(it.block,block) }
            next += if(index >= 0) previous.removeAt(index).let { it.copy(block=stabilized(it.block,block),confirmations=min(2,it.confirmations+1),seen=now,missingSince=null) }
                else Track(UUID.randomUUID().toString(),zone,block,1,now)
        }
        // Missing blocks are retired only by a later successful OCR observation
        // of the same zone, not by an elapsed timer or another zone's update.
        val observed = next.filter { it.zone == zone }
        for (old in previous) {
            if (next.size >= 64) break
            if (old.confirmations < 2) continue
            val conflicting = observed.filter { it.block.rect.overlaps(old.block.rect) }
            if (conflicting.any { it.confirmations >= 2 }) continue
            if (conflicting.isNotEmpty()) {
                next += old.copy(missingSince=old.missingSince ?: now)
                continue
            }
            val since = old.missingSince
            if (since != null && now-since >= 800L) continue
            next += old.copy(missingSince=since ?: now)
        }
        current=next.sortedBy { priorOrder[it.id] ?: Int.MAX_VALUE }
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
            val tolerance=(min(a.height,a.width)*.12f).coerceIn(.002f,.005f)
            return new.copy(rect=if(delta<=tolerance)a else b,
                background=stableColor(old.background,new.background),ink=stableColor(old.ink,new.ink))
        }
        fun normalize(text: String) = text.replace(Regex("[\\s\\p{Z}]+")," ").trim()
        fun same(a: AutoBlock,b: AutoBlock) = normalize(a.text)==normalize(b.text) && a.rect.overlaps(b.rect)
    }
}


/** Match the iOS layout rules instead of relying on ML Kit block segmentation.
 * All input/output geometry is in the original normalized frame. */
internal object GameLingoAutomaticLayout {
    data class Line(val text: String, val rect: AutoRect)
    fun startsTurn(text: String): Boolean {
        val value = text.trim()
        if (value.startsWith("— ") || value.startsWith("– ") || value.startsWith("- ")) return true
        val colon = value.indexOfFirst { it == ':' || it == '：' }
        if (colon < 0) return false
        val name = value.substring(0,colon).trim()
        return name.length in 1..24 && name.split(Regex("[\\s\\p{Z}]+")).size <= 3 &&
            name.any { it.isLetter() } &&
            name.all { it.isLetter() || it.isWhitespace() || it in "'’.-" } &&
            name.firstOrNull()?.isLowerCase() == false && value.substring(colon+1).isNotBlank()
    }

    fun blocks(lines: List<Line>, centered: Boolean): List<AutoBlock> {
        val candidates = lines.take(128).filter {
            val r = it.rect
            listOf(r.left,r.top,r.right,r.bottom).all { p -> p.isFinite() && p in 0f..1f } &&
                r.width > 0f && r.height > 0f && it.text.isNotBlank() &&
                (!centered || kotlin.math.abs(r.center-.5f) <= .20f)
        }.sortedWith(compareBy<Line> { it.rect.top }.thenBy { it.rect.left })
        val groups = mutableListOf<MutableList<Line>>()
        for (line in candidates) {
            val index = if (startsTurn(line.text)) -1 else groups.indexOfLast { group ->
                val a = group.last().rect; val b = line.rect
                val overlap = min(a.right,b.right)-max(a.left,b.left)
                group.size < 8 && overlap >= .5f*min(a.width,b.width) &&
                    kotlin.math.abs(a.height-b.height) <= .6f*max(a.height,b.height) &&
                    b.top >= (a.top+a.bottom)/2 && b.top-a.bottom <= max(a.height,b.height)
            }
            if (index >= 0) groups[index].add(line) else groups.add(mutableListOf(line))
        }
        return groups.map { group ->
            val r = AutoRect(group.minOf { it.rect.left }, group.minOf { it.rect.top },
                group.maxOf { it.rect.right }, group.maxOf { it.rect.bottom })
            AutoBlock(group.joinToString(" ") { it.text },r)
        }.sortedWith(compareByDescending<AutoBlock> {
            (it.rect.top+it.rect.bottom)/2-kotlin.math.abs(it.rect.center-.5f)
        }.thenBy { it.rect.top }.thenBy { it.rect.left }).take(if(centered) 1 else 32)
    }
}
