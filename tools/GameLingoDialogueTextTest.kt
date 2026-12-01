package cz.caseycz.gamelingo

import org.junit.Assert.*
import org.junit.Test

class GameLingoDialogueTextTest {
    @Test fun lineWrappingDoesNotCreateAnotherRequest() {
        val original = "Come with me, please."
        assertEquals(original, GameLingoDialogueText.normalize("  Come  with\nme,\tplease. "))
        assertEquals(original, GameLingoDialogueText.normalize("Come\u00a0with me, please."))
    }
    @Test fun meaningfulChangesAreNotCollapsed() {
        val values = listOf("Come with me.", "Come without me.", "Come with me!",
            "Let us go.", "Let US go.", "No!", "No?")
        assertEquals(values, values.map(GameLingoDialogueText::normalize))
        assertEquals(values.size, values.map(GameLingoDialogueText::normalize).toSet().size)
    }
    @Test fun shortDialogueModeRetainsTwoLetterLinesWithoutAdmittingNoise() {
        for (text in listOf("Go!", "No", "OK?", "Ja", "Не")) {
            assertTrue(text, GameLingoDialogueText.readableLine(text, true))
            assertTrue(text, GameLingoDialogueText.readableLine(text, false))
        }
        for (text in listOf("A", "X!", "123", "?", " ")) {
            assertFalse(text, GameLingoDialogueText.readableLine(text, true))
        }
        assertTrue(GameLingoDialogueText.readableLine("Run!", false))
        assertTrue(GameLingoDialogueText.readableLine("HEY", false))
        assertFalse(GameLingoDialogueText.readableLine("HP", false))
        assertTrue(GameLingoYellowOCRFilter.isHUD("HP 50/100"))
        assertTrue(GameLingoYellowOCRFilter.isHUD("NSC"))
        assertFalse(GameLingoYellowOCRFilter.isHUD("My HP is low."))
        assertTrue(GameLingoYellowOCRFilter.keepsAutomaticDialogue("HP", false, emptySet()))
    }
    @Test fun controllerSymbolsSurviveTranslationOrFailSafely() {
        val original = "Press [A] then [R2] △ and [A]."
        val shield = GameLingoControllerSymbols(original)
        assertEquals(original, shield.restore(shield.input))
        assertEquals("Stiskni [A] then [R2] △ and [A].", shield.restore(shield.input.replace("Press","Stiskni")))
        assertNull(shield.restore(shield.input.replace("GLBUTTON0TOKEN","")))
        assertNull(shield.restore(shield.input + " GLBUTTON0TOKEN"))
        assertTrue(GameLingoControllerSymbols.valid(original, "Stiskni [A] a [R2] △ [A]."))
        assertFalse(GameLingoControllerSymbols.valid(original, "Stiskni [B] a [R2] △ [A]."))
        assertEquals("A car, X rays", GameLingoControllerSymbols("A car, X rays").input)
        assertEquals("GLBUTTON [A]", GameLingoControllerSymbols("GLBUTTON [A]").let { it.restore(it.input) })
    }
    @Test fun numericLiteralsAndMalformedOutputsAreProtected() {
        val original = "Press [R2] at 12:30, then collect 3.5% and −2,000 credits."
        val shield = GameLingoControllerSymbols(original)
        assertEquals(original,shield.restore(shield.input))
        assertNull(shield.restore(shield.input + " GLBUTTON99TOKEN"))
        assertNull(shield.restore(shield.input.replace("GLBUTTON1TOKEN","")))
        assertFalse(GameLingoControllerSymbols.valid(original,"Stiskni [R2] v 12:30, získej 3.5% a −3,000 kreditů."))
        assertTrue(GameLingoControllerSymbols.valid(original,"Stiskni [R2] v 12:30, získej 3.5% a −2,000 kreditů."))
        assertFalse(GameLingoControllerSymbols.valid("Take 5","Vezmi 5 a 6"))
        assertFalse(GameLingoControllerSymbols.valid("Wait"," "))
        assertFalse(GameLingoControllerSymbols.valid("Wait","Počkej\uFFFD"))
        val japanese = GameLingoControllerSymbols("太郎：１２：３０")
        assertEquals("太郎：１２：３０",japanese.restore(japanese.input))
        assertTrue(GameLingoControllerSymbols.valid("Paris","Paris"))
    }
    @Test fun wrongLanguageGuardPreservesAmbiguousText() {
        assertFalse(GameLingoTranslationLanguage.accepts("You should come with your friends and wait for them.","cs"))
        assertFalse(GameLingoTranslationLanguage.accepts("Wir müssen jetzt mit unseren Freunden gehen.","en"))
        assertTrue(GameLingoTranslationLanguage.accepts("You should come with your friends and wait for them.","en"))
        assertTrue(GameLingoTranslationLanguage.accepts("Musíš tady ještě chvíli počkat, protože je pozdě.","cs"))
        assertTrue(GameLingoTranslationLanguage.accepts("New York","cs"))
        assertTrue(GameLingoTranslationLanguage.accepts("OK!","cs"))
    }
    @Test fun existingInputBoundIsPreserved() {
        assertEquals("", GameLingoDialogueText.normalize(" \n\t "))
        assertEquals(240, GameLingoDialogueText.normalize("x".repeat(400)).length)
    }
}
