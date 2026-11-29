import Foundation
import CryptoKit

@main struct GLWireCryptoTests {
    static func main() throws {
        let key = String(repeating: "ab", count: 32)
        let id = "audit-test-phone"
        let text = Data("PCT1\t1\t1800\tHello".utf8)
        let nonce = try AES.GCM.Nonce(data: Data((0..<12).map { UInt8($0) }))
        let expected = "AAECAwQFBgcICQoLXJHyEjqnv5PGmoS/LeO3QqMcaCN1b3y5Z6GKzDSS9wA1"
        precondition(GLWireCrypto.seal(secret: key, id: id, payload: text, nonce: nonce) == expected)
        precondition(GLWireCrypto.open(secret: key, id: id, encoded: expected) == text)
        precondition(GLWireCrypto.open(secret: key, id: "other", encoded: expected) == nil)
        precondition(GLWireCrypto.open(secret: String(repeating: "cd", count: 32), id: id, encoded: expected) == nil)
        var altered = Data(base64Encoded: expected)!
        altered[altered.count - 1] ^= 1
        precondition(GLWireCrypto.open(secret: key, id: id, encoded: altered.base64EncodedString()) == nil)
        let first = GLWireCrypto.seal(secret: key, id: id, payload: text)!
        let second = GLWireCrypto.seal(secret: key, id: id, payload: text)!
        precondition(first != second)
        // The current pairing code is 128-bit hex, not only the legacy 256-bit key.
        let pairing = String(repeating: "ab", count: 16)
        for payload in [Data([0]), Data("Příliš žluťoučký kůň 🐎".utf8), Data(repeating: 0xa5, count: 8192)] {
            let sealed = GLWireCrypto.seal(secret: pairing, id: id, payload: payload)!
            precondition(GLWireCrypto.open(secret: pairing, id: id, encoded: sealed) == payload)
        }
        for invalid in ["", "ab", String(repeating: "gg", count: 16)] {
            precondition(GLWireCrypto.seal(secret: invalid, id: id, payload: text) == nil)
            precondition(GLWireCrypto.open(secret: invalid, id: id, encoded: expected) == nil)
        }
        precondition(GLWireCrypto.seal(secret: key, id: id, payload: Data()) == nil)
        precondition(GLWireCrypto.seal(secret: key, id: id, payload: Data(repeating: 0, count: 8193)) == nil)
        for invalid in ["", String(repeating: "!", count: 40), String(repeating: "A", count: 11001), String(expected.dropLast(4))] {
            precondition(GLWireCrypto.open(secret: key, id: id, encoded: invalid) == nil)
        }
        print("GLWireCryptoTests passed")
    }
}
