import Foundation

/// Opt-in filter for explicit controller prompts, not general menu labels.
enum OCRIgnoredLines {
    /// Exact whole-line matching, never a substring of a real dialogue.
    static func normalize(_ text: String) -> String {
        text.split(whereSeparator: { $0.isWhitespace }).joined(separator: " ").lowercased()
    }
    static func entries(_ raw: String) -> Set<String> {
        Set(raw.prefix(8192).split(whereSeparator: { $0.isNewline }).prefix(100).map { normalize(String($0)) }.filter { !$0.isEmpty })
    }
    static func keeps(_ text: String, entries: Set<String>) -> Bool {
        !entries.contains(normalize(text))
    }
}

enum YellowOCRFilter {
    private static let prompt = try! NSRegularExpression(pattern: #"(?i)^(?:press|hold|tap) +(?:button +)?(?:A|B|X|Y|LB|RB|LT|RT|L1|L2|L3|R1|R2|R3|START|SELECT|OPTIONS|MENU|\[(?:A|B|X|Y|LB|RB|LT|RT|L1|L2|L3|R1|R2|R3|START|SELECT|OPTIONS|MENU)\])(?: +to +(?:continue|confirm|skip|select|go back))?[.!]?$"#)

    private static let shortReplies: Set<String> = ["OK", "NO", "GO", "HI", "HEY", "YES", "RUN", "HELP", "WAIT", "STOP", "JA", "NE", "DA", "SI", "SÍ", "OUI", "NON", "НЕ", "ДА", "はい", "いいえ"]
    static func isShortReply(_ text: String) -> Bool {
        shortReplies.contains(text.trimmingCharacters(in: .whitespacesAndNewlines).trimmingCharacters(in: CharacterSet(charactersIn: ".!?…")).uppercased())
    }
    static func isHUD(_ text: String) -> Bool {
        let normalized = OCRIgnoredLines.normalize(text)
        return normalized == "hp" || normalized == "nsc" ||
            normalized.range(of: #"^(?:hp|xp)\s*[:+]?\s*\d+(?:\s*/\s*\d+)?%?$"#, options: .regularExpression) != nil
    }
    private static let controllerLabels: Set<String> = ["LB", "RB", "LT", "RT", "L1", "L2", "L3", "R1", "R2", "R3"]
    // Only filter complete lines, before grouping into dialogue blocks.
    // The explicit ignored list remains effective even if menu filtering is off.
    static func keepsAutomaticDialogue(_ text: String, filterMenus: Bool, ignored: Set<String>) -> Bool {
        OCRIgnoredLines.keeps(text, entries: ignored) &&
            !controllerLabels.contains(text.trimmingCharacters(in: .whitespacesAndNewlines).uppercased()) &&
            (!filterMenus || !isHUD(text)) && keeps(text, enabled: filterMenus)
    }

    /// Match the Android game-text lane: retain short choices such as NO.
    static func hasReadableText(_ text: String) -> Bool {
        text.filter { $0.isLetter }.count >= 2
    }

    static func keeps(_ text: String, enabled: Bool) -> Bool {
        guard enabled else { return true }
        let line = text.trimmingCharacters(in: .whitespacesAndNewlines)
        return prompt.firstMatch(in: line, range: NSRange(line.startIndex..., in: line)) == nil
    }
}
