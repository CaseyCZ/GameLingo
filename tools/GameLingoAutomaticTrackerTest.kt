package cz.caseycz.gamelingo
import org.junit.Test
import org.junit.Assert.*
class GameLingoAutomaticTrackerTest {
    @Test fun ignoredHudAndExplicitPromptsDoNotSuppressDialogue(){
        val ignored = GameLingoIgnoredLines.entries("  Inventory  \nSPEED LIMIT")
        val lines = listOf("Inventory", "Press [A] to continue", "I need the inventory.", "No!")
        assertEquals(listOf("I need the inventory.", "No!"),
            lines.filter { GameLingoYellowOCRFilter.keepsAutomaticDialogue(it,true,ignored) })
        assertTrue(GameLingoYellowOCRFilter.keepsAutomaticDialogue("Press [A] to continue",false,ignored))
        assertFalse(GameLingoYellowOCRFilter.keepsAutomaticDialogue("speed limit",false,ignored))
        assertTrue(GameLingoYellowOCRFilter.keepsAutomaticDialogue("I pressed A to continue.",true,ignored))
    }
    @Test fun customMenuGeometryAndControllerLabels(){
        val block=AutoBlock("Play",AutoRect(.01f,.01f,.06f,.04f))
        val output=block.output("Hrát")
        assertEquals(.05f,output.width,.0001f)
        assertEquals(.03f,output.height!!,.0001f)
        assertEquals(.08f,output.legacyGeometry().width,.0001f)
        for (label in listOf("LT","RT","LB","R1")) {
            assertFalse(GameLingoYellowOCRFilter.keepsAutomaticDialogue(label,false,emptySet()))
        }
        assertTrue(GameLingoYellowOCRFilter.keepsAutomaticDialogue("PLAY",false,emptySet()))
    }
    @Test fun automaticMinimumHeightUsesCropAndPreservesDefault(){
        assertTrue(GameLingoYellowOCRFilter.meetsMinimumHeight(0, 0, 0))
        assertFalse(GameLingoYellowOCRFilter.meetsMinimumHeight(9, 500, 2))
        assertTrue(GameLingoYellowOCRFilter.meetsMinimumHeight(10, 500, 2))
        assertFalse(GameLingoYellowOCRFilter.meetsMinimumHeight(0, 500, 2))
        assertTrue(GameLingoYellowOCRFilter.meetsMinimumHeight(10, 500, 1))
        assertFalse(GameLingoYellowOCRFilter.meetsMinimumHeight(10, 500, 5))
    }
    @Test fun independentZonesAndStableTracks(){
        val t=GameLingoAutomaticTracker()
        val a=AutoBlock("One",AutoRect(.2f,.2f,.4f,.3f))
        val b=AutoBlock("Two",AutoRect(.5f,.5f,.8f,.6f))
        t.observe("A",listOf(a,b),100)
        val ids=t.tracks.map{it.id}.toSet()
        t.observe("A",listOf(b,a),200)
        assertEquals(ids,t.tracks.map{it.id}.toSet())
        assertTrue(t.tracks.all{it.confirmations==2})
        t.observe("B",listOf(a),210)
        t.observe("A",emptyList(),220)
        assertEquals(3,t.tracks.size)
        assertTrue(t.tracks.filter{it.zone=="A"}.all{it.missingSince==220L && it.seen==200L})
        t.observe("A",listOf(a,b),300)
        assertEquals(ids,t.tracks.filter{it.zone=="A"}.map{it.id}.toSet())
        assertTrue(t.tracks.all{it.missingSince==null})
        t.observe("A",emptyList(),400)
        t.observe("A",emptyList(),700)
        t.expire(1199);assertEquals(3,t.tracks.size)
        t.expire(1200);assertEquals(3,t.tracks.size)
        t.observe("A",emptyList(),1200)
        assertEquals(1,t.tracks.size);assertEquals("B",t.tracks.single().zone)
        t.expire(5300);assertEquals(1,t.tracks.size)
        t.clear();assertTrue(t.tracks.isEmpty())
    }
    @Test fun longLivedQuestAndPartialMisses(){
        val t=GameLingoAutomaticTracker()
        val a=AutoBlock("Collect 1/5",AutoRect(.02f,.1f,.3f,.15f))
        val b=AutoBlock("Other",AutoRect(.02f,.2f,.3f,.25f))
        t.observe("A",listOf(a,b),100)
        t.observe("A",listOf(a,b),200)
        val id=t.tracks.first{it.block.text==a.text}.id
        t.expire(1800200)
        assertEquals(2,t.tracks.size)
        t.observe("A",listOf(b),1800300)
        t.expire(1802000)
        assertTrue(t.tracks.any{it.id==id})
        t.observe("A",listOf(a,b),1802100)
        assertTrue(t.tracks.any{it.id==id&&it.missingSince==null})
        t.observe("A",listOf(b),1802200)
        t.observe("A",listOf(b),1803100)
        assertEquals(b,t.tracks.single().block)
        t.observe("A",listOf(a,b),1803200)
        t.observe("A",listOf(a,b),1803300)
        t.observe("A",listOf(a.copy(text="Collect 2/5"),b),1803400)
        assertTrue(t.tracks.any{it.block.text=="Collect 1/5"&&it.confirmations==2})
        t.observe("A",listOf(a.copy(text="Collect 2/5"),b),1803500)
        assertTrue(t.tracks.none{it.block.text=="Collect 1/5"})
        assertTrue(t.tracks.any{it.block.text=="Collect 2/5"&&it.confirmations==2})
    }
    @Test fun smallPositionAndColorChangesDoNotFlicker(){
        val t=GameLingoAutomaticTracker()
        val a=AutoBlock("Play",AutoRect(.2f,.2f,.4f,.3f),0xffcc00,0)
        val b=a.copy(rect=AutoRect(.201f,.2f,.401f,.3f),background=0xfbc900)
        t.observe("A",listOf(a),100)
        t.observe("A",listOf(b),200)
        assertEquals(a,t.tracks.single().block)
        t.observe("A",listOf(b.copy(rect=AutoRect(.22f,.2f,.42f,.3f))),300)
        assertEquals(.22f,t.tracks.single().block.rect.left,.0001f)
    }
    @Test fun restoreSelectedAreaPreservesIdentityAndEnabledState(){
        val a=AutoZone("dialogue","Renamed",false,AutoRect(0f,.02f,1f,.18f),false)
        val b=AutoZone("custom","Menu",true,AutoRect(.1f,.1f,.5f,.3f),false)
        val restored=listOf(a.restoreArea(),b)
        assertEquals(a.copy(rect=AutoRect(0f,.65f,1f,1f),centered=true),restored[0])
        assertEquals(b,restored[1])
        assertEquals(b.copy(rect=AutoRect(.2f,.2f,.8f,.45f)),b.restoreArea())
    }
    @Test fun whitespaceDuplicatesButNotCaseNumbersOrPunctuation(){
        val t=GameLingoAutomaticTracker()
        val r=AutoRect(.2f,.2f,.4f,.3f)
        fun block(s:String)=AutoBlock(s,r)
        t.observe("A",listOf(block("Let us go."),block("Let  us go.")),100)
        assertEquals(1,t.tracks.size)
        val id=t.tracks.single().id
        t.observe("A",listOf(block("Let us\n go.")),200)
        assertEquals(id,t.tracks.single().id)
        assertEquals(2,t.tracks.single().confirmations)
        t.observe("A",listOf(block("Let US go.")),300)
        assertTrue(t.tracks.any{it.id==id&&it.confirmations==2})
        t.observe("A",listOf(block("Let us go.")),310)
        assertEquals(id,t.tracks.single().id)
        t.observe("A",emptyList(),320)
        t.observe("A",emptyList(),1200)
        assertTrue(t.tracks.isEmpty())
        t.observe("A",listOf(block("Take 1!")),1300)
        val number=t.tracks.single().id
        t.observe("A",listOf(block("Take 2!")),1400)
        assertNotEquals(number,t.tracks.single().id)
        val punctuation=t.tracks.single().id
        t.observe("A",listOf(block("Take 2?")),1500)
        assertNotEquals(punctuation,t.tracks.single().id)
    }
    @Test fun multilineLayoutUsesGeometryAndExplicitSpeakerBoundaries() {
        val g = GameLingoAutomaticLayout
        val a = GameLingoAutomaticLayout.Line("Arthur: We need to",AutoRect(.25f,.73f,.75f,.76f))
        val b = GameLingoAutomaticLayout.Line("leave now!",AutoRect(.32f,.765f,.68f,.795f))
        val c = GameLingoAutomaticLayout.Line("John: Wait.",AutoRect(.32f,.80f,.68f,.83f))
        val blocks = g.blocks(listOf(c,b,a),false)
        assertEquals(2,blocks.size)
        assertTrue(blocks.any { it.text=="Arthur: We need to leave now!" })
        assertTrue(blocks.any { it.text=="John: Wait." })
        assertEquals("John: Wait.",g.blocks(listOf(c,b,a),true).single().text)
        assertTrue(g.startsTurn("Žofie: Ano."))
        assertTrue(g.startsTurn("太郎：はい"))
        assertTrue(g.startsTurn("— Stop!"))
        assertFalse(g.startsTurn("12:30"))
        assertFalse(g.startsTurn("at the time: now"))
        val separate = GameLingoAutomaticLayout.Line("HUD",AutoRect(.01f,.765f,.15f,.795f))
        assertEquals(2,g.blocks(listOf(a,b,separate),false).size)
    }
    @Test fun fullScreenMenuKeepsMoreThanEightBlocks(){
        val lines=(0 until 24).map { i ->
            val x=.04f+(i%4)*.24f;val y=.05f+(i/4)*.15f
            GameLingoAutomaticLayout.Line("Menu $i",AutoRect(x,y,x+.16f,y+.035f))
        }
        val blocks=GameLingoAutomaticLayout.blocks(lines,false)
        assertEquals(24,blocks.size)
        val t=GameLingoAutomaticTracker()
        t.observe("full",blocks,100);t.observe("full",blocks,200)
        assertEquals(24,t.tracks.size)
        assertTrue(t.tracks.all{it.confirmations==2})
    }
    @Test fun similarReadRequiresMoreEvidenceAndNumbersStayDistinct(){
        val a="Find the missing fragment of the treasure map"
        val b="Find the missing fragnent of the treasure map"
        assertTrue(GameLingoAutomaticTracker.similar(a,b))
        assertFalse(GameLingoAutomaticTracker.similar("Collect the missing fragments 1/5","Collect the missing fragments 2/5"))
        assertFalse(GameLingoAutomaticTracker.similar("No","Now"))
        val r=AutoRect(.2f,.2f,.8f,.3f)
        val t=GameLingoAutomaticTracker()
        t.observe("A",listOf(AutoBlock(a,r)),100)
        t.observe("A",listOf(AutoBlock(a,r)),200)
        val id=t.tracks.single().id
        t.observe("A",listOf(AutoBlock(b,r)),300)
        t.observe("A",listOf(AutoBlock(b,r)),400)
        assertTrue(t.tracks.any{it.id==id})
        t.observe("A",listOf(AutoBlock(a,r)),500)
        assertEquals(id,t.tracks.single().id)
        t.observe("A",listOf(AutoBlock(b,r)),600)
        t.observe("A",listOf(AutoBlock(b,r)),700)
        t.observe("A",listOf(AutoBlock(b,r)),800)
        assertEquals(b,t.tracks.single().block.text)
        assertTrue(t.tracks.single().confirmed)
        val strong=GameLingoAutomaticTracker()
        for(i in 1..2)strong.observe("A",listOf(AutoBlock(a,r)),i*100L,GameLingoAutomaticTracker.Stability.STABLE)
        assertFalse(strong.tracks.single().confirmed)
        strong.observe("A",listOf(AutoBlock(a,r)),300,GameLingoAutomaticTracker.Stability.STABLE)
        assertTrue(strong.tracks.single().confirmed)
    }
    @Test fun inconsistentReplacementsDoNotKeepStaleCaptionForever(){
        val tracker=GameLingoAutomaticTracker()
        val r=AutoRect(.2f,.2f,.8f,.3f)
        fun observe(text:String,now:Long)=tracker.observe("A",listOf(AutoBlock(text,r)),now)
        observe("Original quest",100)
        observe("Original quest",200)
        val id=tracker.tracks.single().id
        observe("Changed quest A",300)
        observe("Changed quest B",1000)
        observe("Changed quest C",2000)
        assertTrue(tracker.tracks.any{it.id==id})
        // Clock alone is not an OCR observation.
        tracker.expire(3300)
        assertTrue(tracker.tracks.any{it.id==id})
        observe("Changed quest D",3300)
        assertFalse(tracker.tracks.any{it.id==id})
        assertTrue(tracker.tracks.none{it.confirmed})
        observe("Changed quest D",3500)
        assertEquals("Changed quest D",tracker.tracks.single().block.text)
        assertTrue(tracker.tracks.single().confirmed)
    }
    @Test fun changedTextCannotReuseTranslation(){
        val t=GameLingoAutomaticTracker()
        val r=AutoRect(.2f,.2f,.4f,.3f)
        t.observe("A",listOf(AutoBlock("One",r)),100)
        val id=t.tracks.single().id
        t.observe("A",listOf(AutoBlock("Two",r)),200)
        assertNotEquals(id,t.tracks.single().id)
        assertEquals(1,t.tracks.single().confirmations)
    }
}
