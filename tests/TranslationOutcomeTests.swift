import Foundation

@main
struct TranslationOutcomeTests {
    static func expect(_ result: Result<String, GLTranslationFailure>, _ expected: Result<String, GLTranslationFailure>) {
        switch (result, expected) {
        case (.success(let actual), .success(let wanted)): precondition(actual == wanted)
        case (.failure(let actual), .failure(let wanted)): precondition(actual == wanted)
        default: fatalError("Unexpected translation outcome: \(result)")
        }
    }
    static func response(_ body: String, _ status: Int? = 200) -> Result<String, GLTranslationFailure> {
        GLTranslationOutcome.googleResponse(Data(body.utf8), statusCode: status)
    }
    static func main() {
        let original = "Press [A] then [R2] △ and [A]."
        let protected = GLControllerSymbols(original)
        precondition(protected.restore(protected.input) == original)
        precondition(protected.restore(protected.input.replacingOccurrences(of: "Press", with: "Stiskni")) == "Stiskni [A] then [R2] △ and [A].")
        precondition(protected.restore(protected.input.replacingOccurrences(of: "GLBUTTON0TOKEN", with: "")) == nil)
        precondition(protected.restore(protected.input + " GLBUTTON0TOKEN") == nil)
        precondition(GLControllerSymbols.valid(original: original, translated: "Stiskni [A] a [R2] △ [A]."))
        precondition(!GLControllerSymbols.valid(original: original, translated: "Stiskni [B] a [R2] △ [A]."))
        precondition(GLControllerSymbols("A car, X rays").input == "A car, X rays")
        let collision = GLControllerSymbols("GLBUTTON [A]")
        precondition(collision.restore(collision.input) == "GLBUTTON [A]")

        let values = "Press [R2] at 12:30, then collect 3.5% and −2,000 credits."
        let shield = GLControllerSymbols(values)
        precondition(shield.restore(shield.input) == values)
        precondition(shield.restore(shield.input + " GLBUTTON99TOKEN") == nil)
        precondition(shield.restore(shield.input.replacingOccurrences(of: "GLBUTTON1TOKEN", with: "")) == nil)
        precondition(!GLControllerSymbols.valid(original: values, translated: "Stiskni [R2] v 12:30, získej 3.5% a −3,000 kreditů."))
        precondition(GLControllerSymbols.valid(original: values, translated: "Stiskni [R2] v 12:30, získej 3.5% a −2,000 kreditů."))
        precondition(!GLControllerSymbols.valid(original: "Take 5", translated: "Vezmi 5 a 6"))
        precondition(!GLControllerSymbols.valid(original: "Wait", translated: " "))
        precondition(!GLControllerSymbols.valid(original: "Wait", translated: "Počkej\u{FFFD}"))
        precondition(GLControllerSymbols("太郎：１２：３０").restore(GLControllerSymbols("太郎：１２：３０").input) == "太郎：１２：３０")
        precondition(GLControllerSymbols.valid(original: "Paris", translated: "Paris"))

        precondition(!GLTranslationLanguage.accepts("You should come with your friends and wait for them.", target: "cs"))
        precondition(!GLTranslationLanguage.accepts("Wir müssen jetzt mit unseren Freunden gehen.", target: "en"))
        precondition(GLTranslationLanguage.accepts("You should come with your friends and wait for them.", target: "en"))
        precondition(GLTranslationLanguage.accepts("Musíš tady ještě chvíli počkat, protože je pozdě.", target: "cs"))
        precondition(GLTranslationLanguage.accepts("New York", target: "cs"))
        precondition(GLTranslationLanguage.accepts("OK!", target: "cs"))
        expect(response("[[[\"Ahoj, \",\"Hello, \"],[\"světe!\",\"world!\"]]]"), .success("Ahoj, světe!"))
        expect(response("[[[\"Paris\",\"Paris\"]]]"), .success("Paris"))
        expect(response("[[[\" \",\"Hello\"]]]"), .failure(.invalidResponse))
        expect(response("[[[\"Ahoj\",\"Hello\"],[null,\"world\"]]]"), .failure(.invalidResponse))
        expect(response("[[[42,\"Hello\"]]]"), .failure(.invalidResponse))
        expect(response("[[]]"), .failure(.invalidResponse))
        expect(response("invalid JSON"), .failure(.invalidResponse))
        expect(response("{}", nil), .failure(.invalidResponse))
        expect(response("[[[\"Ahoj\"]]]", 429), .failure(.httpStatus(429)))
        expect(response("[[[\"Ahoj\"]]]", 503), .failure(.httpStatus(503)))
        precondition(GLTranslationFailure.classify(URLError(.timedOut)) == .timeout)
        precondition(GLTranslationFailure.classify(URLError(.notConnectedToInternet)) == .network)
        precondition(GLTranslationFailure.classify(URLError(.cancelled)) == .cancelled)
        precondition(GLTranslationFailure.classify(CancellationError()) == .cancelled)
        print("TranslationOutcome: success, identical names, invalid data, HTTP and network failures passed")
    }
}
