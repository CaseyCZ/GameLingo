#!/usr/bin/env python3
"""Apply GameLingo's own public Xbox OAuth identity to the pinned Android base."""
from pathlib import Path

CLIENT_ID = "920f5337-cc81-4e3f-a391-cd9ec926c2b9"
OLD_CLIENT_ID = "1f907974-e22b-4810-a9de-d9647380c97e"

def one(source, before, after):
    if source.count(before) != 1:
        raise RuntimeError("Xbox migration anchor mismatch: " + before[:100])
    return source.replace(before, after, 1)

def patch_account(source):
    source = one(source, 'private const val KLIENT = "' + OLD_CLIENT_ID + '"',
                 'private const val KLIENT = "' + CLIENT_ID + '"')
    # Keep console selection and other preferences, but segregate the OAuth
    # credentials from the previous client. Never submit its refresh token.
    for key in ("refresh", "pristupMs", "pristupMsDo"):
        if ('"' + key + '"') not in source:
            raise RuntimeError("Missing OAuth storage key: " + key)
        source = source.replace('"' + key + '"', '"' + key + '_gamelingo_v1"')
    start = source.index('    /** Token „transfer“')
    end = source.index('\n    }', start) + len('\n    }')
    source = source[:start] + source[end:]
    # Apply only after secure_xbox_source: preserve encrypted storage and bind
    # expiry to the same new credential namespace.
    source = one(source,
                 'System.currentTimeMillis() + j.optLong("expires_in", 3600) * 1000 - 60_000)) {',
                 'System.currentTimeMillis() + j.optLong("expires_in", 3600) * 1000 - 60_000, expiryField = "pristupMsDo_gamelingo_v1")) {')
    source = one(source, '"login.microsoftonline.com", "login.live.com",', '"login.microsoftonline.com",')
    if 'GameLingoCredentialStore.read(p, "xbox", "refresh_gamelingo_v1")' not in source:
        raise RuntimeError("Missing encrypted GameLingo refresh read")
    # A failed refresh must not erase the user's selected console/profile.
    source = one(source, 'if (stav == 400) { odhlas(ctx); error("Xbox: přihlášení vypršelo – přihlas se znovu") }',
                 'if (stav == 400) {\n'
                 '            p.edit().remove("refresh_gamelingo_v1").remove("pristupMs_gamelingo_v1").remove("pristupMsDo_gamelingo_v1").apply()\n'
                 '            pristup = null\n'
                 '            error("Xbox: přihlášení vypršelo – přihlas se znovu")\n'
                 '        }')
    return source

def patch_session(source):
    source = one(source, '            var pripojeno = false\n', '')
    start = source.index('                    "Provisioned" ->')
    end = source.index('                    "Failed" ->', start)
    source = source[:start] + (
        '                    "ReadyToConnect", "Provisioned" -> { log("[Xbox] konzole připravena"); return }\n'
    ) + source[end:]
    if "tokenPropojeni(" in source or 'post("connect",' in source:
        raise RuntimeError("Obsolete transfer call remains")
    return source

def apply(folder: Path):
    account = folder / "XboxUcet.kt"
    session = folder / "XboxSpojeni.kt"
    account_code = patch_account(account.read_text(encoding="utf-8"))
    session_code = patch_session(session.read_text(encoding="utf-8"))
    account.write_text(account_code, encoding="utf-8")
    session.write_text(session_code, encoding="utf-8")
