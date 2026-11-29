import Foundation

/// Provider failures are never represented as translated text.
enum GLTranslationFailure: Error, Equatable {
    case emptyInput
    case invalidRequest
    case invalidResponse
    case httpStatus(Int)
    case timeout
    case cancelled
    case network
    case providerUnavailable

    var diagnostic: String {
        switch self {
        case .emptyInput: return "prázdný vstup"
        case .invalidRequest: return "neplatný požadavek"
        case .invalidResponse: return "neplatná odpověď překladače"
        case .httpStatus(let status): return "HTTP \(status)"
        case .timeout: return "časový limit"
        case .cancelled: return "zrušeno"
        case .network: return "nedostupná síť nebo služba"
        case .providerUnavailable: return "překladové služby mají dočasnou pauzu"
        }
    }

    static func classify(_ error: Error) -> GLTranslationFailure {
        if error is CancellationError { return .cancelled }
        if let error = error as? URLError {
            if error.code == .timedOut { return .timeout }
            if error.code == .cancelled { return .cancelled }
        }
        return .network
    }
}

enum GLTranslationOutcome {
    static func myMemoryResponse(_ data: Data, statusCode: Int?) -> Result<String, GLTranslationFailure> {
        guard let statusCode else { return .failure(.invalidResponse) }
        guard statusCode == 200 else { return .failure(.httpStatus(statusCode)) }
        guard let response = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let serviceStatus = response["responseStatus"] as? Int else { return .failure(.invalidResponse) }
        guard serviceStatus == 200 else { return .failure(.httpStatus(serviceStatus)) }
        guard let payload = response["responseData"] as? [String: Any],
              let translated = payload["translatedText"] as? String else { return .failure(.invalidResponse) }
        let text = translated.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty, !text.uppercased().hasPrefix("MYMEMORY WARNING") else {
            return .failure(.invalidResponse)
        }
        return .success(text)
    }

    static func googleResponse(_ data: Data, statusCode: Int?) -> Result<String, GLTranslationFailure> {
        guard let statusCode else { return .failure(.invalidResponse) }
        guard statusCode == 200 else { return .failure(.httpStatus(statusCode)) }
        guard let array = (try? JSONSerialization.jsonObject(with: data)) as? [Any],
              let segments = array.first as? [[Any]], !segments.isEmpty else {
            return .failure(.invalidResponse)
        }
        var parts = [String]()
        for segment in segments {
            guard let value = segment.first as? String else { return .failure(.invalidResponse) }
            parts.append(value)
        }
        let text = parts.joined().trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return .failure(.invalidResponse) }
        // Identical text can be a valid translation of a name, code or loanword.
        return .success(text)
    }
    static func edgeResponse(_ data: Data, statusCode: Int?, target: String) -> Result<String, GLTranslationFailure> {
        guard let statusCode else { return .failure(.invalidResponse) }
        guard statusCode == 200 else { return .failure(.httpStatus(statusCode)) }
        guard let rows = (try? JSONSerialization.jsonObject(with: data)) as? [[String: Any]],
              rows.count == 1, let translations = rows[0]["translations"] as? [[String: Any]],
              let translation = translations.first(where: {
                  ($0["to"] as? String)?.caseInsensitiveCompare(target) == .orderedSame
              }), let raw = translation["text"] as? String else { return .failure(.invalidResponse) }
        let text = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        return text.isEmpty ? .failure(.invalidResponse) : .success(text)
    }

}


/// Preserve explicit controller labels and numeric literals. Do not guess
/// names or reinterpret ordinary letters as controller buttons.
struct GLControllerSymbols {
    private static let pattern = try! NSRegularExpression(pattern: #"\[(?:A|B|X|Y|LB|RB|LT|RT|LS|RS|L1|L2|L3|R1|R2|R3|START|SELECT|OPTIONS|MENU|SHARE|VIEW)\]|[△○×□]"#)
    // A number, signed value, decimal, clock time, ratio or percentage.
    // Do not infer a number from a written word or change its punctuation.
    private static let numeric = try! NSRegularExpression(pattern: #"[+\-−]?\p{Nd}+(?:[.,:/٫٬]\p{Nd}+)*(?:[%‰٪])?"#)
    private static let protectedPattern = try! NSRegularExpression(pattern: pattern.pattern + "|" + numeric.pattern)
    let input: String
    private let original: String
    private let markerPrefix: String
    private let pairs: [(marker: String, symbol: String)]
    init(_ original: String) {
        self.original = original
        var prefix = "GLBUTTON"
        while original.localizedCaseInsensitiveContains(prefix) { prefix += "Z" }
        markerPrefix = prefix
        var masked = original
        var tokens: [(String, String)] = []
        let matches = Self.protectedPattern.matches(in: original, range: NSRange(original.startIndex..., in: original))
        for (index, match) in matches.enumerated().reversed() {
            guard let range = Range(match.range, in: original) else { continue }
            let marker = prefix + String(index) + "TOKEN"
            let symbol = String(original[range])
            // UTF-16 offsets remain valid because replacements run backwards.
            if let target = Range(match.range, in: masked) {
                masked.replaceSubrange(target, with: marker)
                tokens.append((marker, symbol))
            }
        }
        input = masked
        pairs = tokens
    }
    static func symbols(_ text: String) -> [String] {
        pattern.matches(in: text, range: NSRange(text.startIndex..., in: text))
            .compactMap { Range($0.range, in: text).map { String(text[$0]) } }.sorted()
    }
    static func numericLiterals(_ text: String) -> [String] {
        // Exclude controller labels from numeric comparison (e.g. [R2]).
        let withoutButtons = pattern.stringByReplacingMatches(in: text,
            range: NSRange(text.startIndex..., in: text), withTemplate: " ")
        return numeric.matches(in: withoutButtons, range: NSRange(withoutButtons.startIndex..., in: withoutButtons))
            .compactMap { Range($0.range, in: withoutButtons).map { String(withoutButtons[$0]) } }.sorted()
    }
    static func valid(original: String, translated: String) -> Bool {
        guard !translated.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
              translated.utf16.count <= 32768,
              !translated.unicodeScalars.contains(where: {
                  $0.value == 0xfffd || ($0.value < 32 && ![9,10,13].contains($0.value))
              }) else { return false }
        let expectedButtons = symbols(original)
        let expectedNumbers = numericLiterals(original)
        return (expectedButtons.isEmpty || expectedButtons == symbols(translated)) &&
            (expectedNumbers.isEmpty || expectedNumbers == numericLiterals(translated))
    }
    func restore(_ translated: String) -> String? {
        var result = translated
        for (marker, symbol) in pairs {
            guard let range = result.range(of: marker, options: .caseInsensitive),
                  result[range.upperBound...].range(of: marker, options: .caseInsensitive) == nil else { return nil }
            result.replaceSubrange(range, with: symbol)
        }
        // Unknown/duplicated synthetic markers must not leak into captions.
        if !pairs.isEmpty,
           result.range(of: NSRegularExpression.escapedPattern(for: markerPrefix) + #"\d+TOKEN"#,
                        options: [.regularExpression, .caseInsensitive]) != nil { return nil }
        guard Self.valid(original: original, translated: result) else { return nil }
        return result
    }
}

/// Conservative offline guard for supported Latin-script subtitle languages.
enum GLTranslationLanguage {
    private static let markers: [String: Set<String>] = [
        "en": "the and with from your you have this that what where when should would could please must don't not",
        "cs": "jsem jsme jste jsou který která které něco všechno ještě příště protože můžeš tady teď proč když nebo",
        "sk": "som sme ste sú ktorý ktorá ktoré niečo všetko ešte nabudúce pretože môžeš tu prečo keď alebo",
        "de": "der die das und nicht ich du wir ihr sie mit für haben müssen können bitte jetzt noch warum",
        "pl": "jest jesteś jesteśmy są który która które coś wszystko jeszcze ponieważ możesz musisz tutaj dlaczego kiedy albo nie",
        "fr": "vous nous avec dans cette que qui quoi quand pourquoi pour votre avez êtes devons veuillez maintenant encore",
        "es": "usted ustedes nosotros contigo donde cuando pero nuestro vuestro tienes tenemos puedes debes ahora todavía",
        "it": "sono siamo siete questo questa questi queste quello quella perché come dove possiamo dobbiamo adesso ancora",
        "pt": "você vocês conosco consigo onde porém nosso nossa temos podemos devemos agora ainda",
    ].mapValues { Set($0.split(separator: " ").map(String.init)) }

    // Ambiguous short replies, names, cognates and mixed text remain valid.
    // Only reject multiple distinct, unambiguous grammatical/lexical markers.
    static func accepts(_ text: String, target: String) -> Bool {
        guard markers[target] != nil else { return true }
        let words = text.lowercased().split { !$0.isLetter && $0 != "'" }
        guard words.count >= 5 else { return true }
        let unique = Set(words.map(String.init))
        let scores = markers.mapValues { $0.intersection(unique).count }
        let targetScore = scores[target] ?? 0
        guard targetScore <= 1 else { return true }
        let candidates = scores.filter { $0.key != target }.map(\.value).sorted(by: >)
        guard let best = candidates.first, best >= 3 else { return true }
        return best - max(targetScore, candidates.dropFirst().first ?? 0) < 2
    }
}
