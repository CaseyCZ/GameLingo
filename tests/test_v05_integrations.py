#!/usr/bin/env python3
"""GameLingo v0.5 structural regression checks.

These are static contract checks and DO NOT substitute physical PS4/PS5, Xbox,
iPhone, Android or Google TV integration tests.
"""
from pathlib import Path
import json
import re
import subprocess
import sys
import unittest

ROOT=Path(__file__).resolve().parents[1]
IOS=ROOT/"ios/GameLingoIOS/App"
TOOLS=ROOT/"tools"

def code(path):
    return path.read_text(encoding="utf-8")

MOBILE_HOME = code(TOOLS / "android-resources/mobile/MainActivity.kt")
MOBILE_CAPTIONS = code(TOOLS / "android-resources/mobile/TelefonActivity.kt")
TV_HOME = code(TOOLS / "android-resources/tv/MainActivity.kt")

class GameLingoIntegrationContracts(unittest.TestCase):
    def test_independent_camera_source(self):
        camera = code(IOS/"GameLingoCameraScreen.swift")
        home = code(IOS/"GameLingoHome.swift")
        setup = code(IOS/"GameLingoSetupView.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        self.assertIn("AVCaptureDevice.requestAccess(for: .video)", camera)
        self.assertIn("alwaysDiscardsLateVideoFrames = true", camera)
        self.assertIn("request.regionOfInterest", camera)
        self.assertIn("model.translateCameraText", camera)
        self.assertIn(".onDisappear { state.stop() }", camera)
        self.assertNotIn("for: .audio", camera)
        self.assertIn("(cameraSelected || consoleRegistered) && televisionPaired", setup)
        self.assertIn("GameLingoCameraScreen(model: model, devices: devices, receiver: model.tv)", home)
        self.assertIn("AVCaptureVideoPreviewLayer", camera)
        self.assertIn("self.analysisQueue", camera)
        self.assertNotIn("guard confirmations >= 2", camera)
        self.assertIn("if cameraSource", home)
        self.assertIn("state.setTV(tvReady)", camera)
        self.assertIn("guard !isRunning, verifiedTelevisionOutput", model)
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        first_run = code(TOOLS/"GameLingoFirstRun.kt")
        wire = code(TOOLS/"wire_android_devices.py")
        self.assertIn("STRATEGY_KEEP_ONLY_LATEST", android)
        self.assertIn("PreviewView.ScaleType.FIT_CENTER", android)
        self.assertIn("live, use)", android)
        self.assertNotIn("confirmations < 2", android)
        self.assertIn("if (!TvProfily(this).pouzeTelefon) enableTV()", android)
        self.assertIn("receiveFullImage(text, blocks)", android)
        self.assertIn("receiveFullImage(text: text, blocks: blocks)", camera)
        self.assertIn("cameraSourceSelected", MOBILE_HOME)
        self.assertIn("Prekladac(this, to, from)", android)
        self.assertIn("Manifest.permission.CAMERA", android)
        self.assertNotIn("RECORD_AUDIO", android)
        self.assertIn("override fun onStop() { releaseCamera();", android)
        self.assertIn('putBoolean("cameraSourceSelected", consoleChoice == 2)', first_run)
        self.assertNotIn("connectCamera", first_run)
        self.assertNotIn("connectCamera", MOBILE_HOME)
        self.assertNotIn("cameraAfterSetup", home)
        for source_ui in (home, setup, first_run, MOBILE_HOME):
            self.assertIn("Vybrat zařízení", source_ui)
        self.assertEqual(json.loads(code(ROOT/"shared/locales/en.json"))["Vybrat zařízení"], "Select device")
        self.assertNotIn('GLPrimaryButton(title: "Překlad kamerou"', home)
        self.assertNotIn('GLPrimaryButton(title: "Překlad kamerou"', setup)
        self.assertIn("GLPlatformBadge(family: nil, size: 57, isCamera: true)", setup)
        self.assertIn("onSourceSelected(cameraSelected)", setup)
        self.assertEqual(home.count("cameraSheet = true"), 1)
        self.assertIn("selectionOverlay", home)
        self.assertIn('Text("Zrušit")', home)
        self.assertIn('sourcePicker ? "Vybrat zařízení" : "Výstup titulků"', home)
        self.assertNotIn('.confirmationDialog("Vybrat zařízení"', home)
        self.assertNotIn('.confirmationDialog("Výstup titulků"', home)
        self.assertIn('GameLingoLanguages.ui(activity, "Zrušit")', code(TOOLS/"GameLingoVisualKit.kt"))
        self.assertEqual(MOBILE_HOME.count("GameLingoVisualKit.selectSourceOrOutput"), 3)
        self.assertNotIn("cameraSelected = true\n                chosenFamily = nil\n                devices.subtitleOutput", setup)
        self.assertNotIn("consoleChoice = 2\n                        tvChoice = 0", first_run)
        self.assertIn("GameLingoCameraActivity.open(this)", MOBILE_HOME)
        self.assertIn('android:exported="false"', wire)
        for key in ("Překlad přes původní text", "Jazyk textu", "Obnovit oblast", "Náhled obrazovky"):
            self.assertIn(key, camera)
            self.assertIn(key, android)
        self.assertIn("self.previousVisible.contains(original)", camera)
        self.assertIn("original in previousVisible", android)
        self.assertIn("GameLingoTVPairing.connected(tv.ip)", android)
        self.assertIn("Propojeni.Vysilac.cameraCaption", android)
        self.assertIn("if (RemotePlayService.aktivni || PrijemService.bezi) return@synchronized", wire)

    def test_camera_stale_failure_does_not_throttle_new_candidate(self):
        camera = code(TOOLS/"GameLingoCameraActivity.kt")
        segment = camera.split("private fun translateRecognized(", 1)[1].split("private fun receiveFullImage(", 1)[0]
        failure = segment.split("}, {", 1)[1]
        self.assertIn("if (valid())", failure)
        self.assertLess(failure.index("translating = false"), failure.index("if (matchesCurrent(text))"))
        self.assertLess(failure.index("if (matchesCurrent(text))"), failure.index("retryAt ="))
        self.assertLess(failure.index("if (matchesCurrent(text))"), failure.index("output.text ="))

    def test_standard_ios_ocr_uses_monotonic_cadence(self):
        pipeline = code(IOS/"CaptionPipeline.swift")
        self.assertIn("private var lastRead: TimeInterval?", pipeline)
        self.assertEqual(pipeline.count("lastRead = nil"), 2)
        self.assertIn("let imageTime = ProcessInfo.processInfo.systemUptime", pipeline)
        self.assertIn("imageTime - lastRead <= mode.minimumOCRInterval", pipeline)
        self.assertIn("lastRead = imageTime", pipeline)
        self.assertNotIn("now.timeIntervalSince(lastRead)", pipeline)

    def test_camera_adaptive_full_image_overlay(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        for key in ("GLCameraPalette(cg)", "previous.text +", "previous.rect.union(rect)",
                    "overlay.ink.map { GLCameraPalette.color($0) } ?? GLCameraPalette.foreground(overlay.background)",
                    "GLCameraPalette.color(overlay.background)",
                    ".rotationEffect(.radians(projection == nil ? overlay.angle : 0))",
                    "self.overlayCache[$0.text] == nil",
                    "wholeImage ? 0.35 : 0.45",
                    "preview.aspectRatio(fullImage ? 9.0 / 16.0 : 0.9"):
            self.assertIn(key, ios)
        for key in ("sampleBackground(bitmap, rect)", "block.lines.size",
                    "task.result.textBlocks.flatMap { it.lines }",
                    "Color.luminance(overlay.background)", "StaticLayout.Builder.obtain",
                    "canvas.rotate(overlay.angle", "if (region.full) 350L else 450L",
                    "root.addView(outputViewport, LinearLayout.LayoutParams(-1, px(108)))"):
            self.assertIn(key, android)

    def test_standalone_dialogue_absence_is_time_based(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        window = code(TOOLS/"GameLingoDialogueWindow.kt")
        self.assertIn("if (storyMode) blankFrames >= 2 else dialogueAbsence.observeEmpty(now)", capture)
        self.assertIn("if (confirmed && blankSince == 0L)", capture)
        self.assertIn("return now - first >= 800L", window)
        self.assertGreaterEqual(capture.count("dialogueAbsence.reset()"), 2)
        self.assertIn("val key = GameLingoDialogueText.normalize(source)", window)

    def test_automatic_ocr_filters_ignored_lines_before_grouping(self):
        pipeline = code(IOS/"CaptionPipeline.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        automatic = code(TOOLS/"GameLingoAutomaticOCR.kt")
        self.assertIn("filterMenus: filterMenuText, ignoredLines: ignoredBlueLines", model)
        self.assertIn("YellowOCRFilter.keepsAutomaticDialogue(text, filterMenus: filterMenus, ignored: ignored)", pipeline)
        self.assertIn("GameLingoOCRConfig.ignoredBlueEntries", automatic)
        self.assertLess(automatic.index("GameLingoYellowOCRFilter.keepsAutomaticDialogue(refined ?: it.text"), automatic.index("GameLingoAutomaticLayout.blocks(candidates"))
        self.assertIn("GameLingoYellowOCRFilter.keepsAutomaticDialogue(refined ?: it.text, filterMenus, ignored)", automatic)
        self.assertIn("val text = refined ?: line.text", automatic)
        self.assertIn("GameLingoAutomaticLayout.blocks(candidates,zone.centered)", automatic)
        self.assertIn("GameLingoOCRPreprocessor.shouldAcceptRetry", automatic)

    def test_profile_save_is_read_only_during_local_gameplay(self):
        mobile = code(TOOLS/"GameLingoProfiles.kt")
        tv = code(TOOLS/"GameLingoTVProfiles.kt")
        self.assertIn("if (!GameLingoLanguages.translationSettingsBusy()) GameLingoOCRConfig.load(c)", mobile)
        self.assertIn("if (!GameLingoLanguages.translationSettingsBusy()) return true", mobile)
        self.assertIn("it.equals(entered, ignoreCase=true)", mobile)
        self.assertIn("it.equals(entered, ignoreCase=true)", tv)
        save = tv.split("fun saveCurrent(", 1)[1].split("private fun activateGlossary", 1)[0]
        self.assertIn("if (receiving()) return", save)
        self.assertNotIn('putString("activeProfile",name)', save)
        self.assertNotIn("activateGlossary(", save)
        self.assertIn("if (busy()) return false", tv)
        self.assertIn("GameLingoLanguages.translationSettingsBusy()", code(TOOLS/"GameLingoGlossaryUi.kt"))

    def test_android_remote_tv_caption_style_is_independent_and_signed(self):
        appearance = code(TOOLS/"GameLingoSubtitleAppearance.kt")
        pairing = code(TOOLS/"GameLingoTVPairing.kt")
        profiles = code(TOOLS/"GameLingoProfiles.kt")
        self.assertIn('styleChoices("Barva textu na TV"', appearance)
        self.assertIn('styleChoices("Pozadí na TV"', appearance)
        self.assertIn("GameLingoTVPairing.verify(activity,target)", appearance)
        self.assertIn("remoteCaptionColor", pairing)
        self.assertIn("remoteCaptionBackground", pairing)
        self.assertIn('freshBody("STYLE', pairing)
        self.assertIn("sign(secret, body)", pairing)
        self.assertIn("selectedTarget(c, ip, generation)", pairing)
        self.assertIn('put("tvColor"', profiles)
        self.assertIn('put("tvBackground"', profiles)

    def test_standard_region_editor_selects_four_independent_regions(self):
        orange = code(TOOLS/"GameLingoOrangeOutput.kt")
        tv = code(TOOLS/"GameLingoDirectTVLayout.kt")
        for marker in ("gamelingoSelectedRegion", "orangeFrame", "regionFrames[gamelingoSelectedRegion]",
                       "gamelingoSelectedRegion == 0", "gamelingoSelectedRegion == 2",
                       "gamelingoSelectedRegion == 3", "GameLingoOrangeOutput.moveCenter",
                       "sameReceiver", "includePreview = false"):
            self.assertIn(marker, MOBILE_CAPTIONS)
        self.assertIn("if (includePreview) panel.addView(preview", orange)
        self.assertIn("val width = r[2]-r[0]; val height = r[3]-r[1]", orange)
        self.assertIn("if(locks[selected] || busy()) return", tv)

    def test_translation_dependent_options_and_automatic_stale_guard(self):
        settings = code(TOOLS/"GameLingoSettings.kt")
        for marker in ('visible(previousCount, it)', 'visible(goneDelay, it)',
                       'visible(durationPanel,it)', 'visible(agePanel,it)',
                       'GameLingoOCRConfig.setPreviousDialogueCount(activity, index + 1)',
                       'GameLingoLanguages.translationSettingsBusy()'):
            self.assertIn(marker, settings)
        self.assertNotIn("GameLingoOCRConfig.expired(context, at-now)", code(TOOLS/"GameLingoAutomaticOCR.kt"))
        self.assertIn("if current.confirmed, current.missingSince == nil,", code(IOS/"GameLingoIOSApp.swift"))

    def test_advanced_ocr_height_and_geometry_parity(self):
        ui = code(TOOLS/"GameLingoOCRSettings.kt")
        automatic = code(TOOLS/"GameLingoAutomaticOCR.kt")
        pipeline = code(IOS/"CaptionPipeline.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        self.assertIn("GameLingoLanguages.translationSettingsBusy()", ui)
        reset = ui.split('action("Výchozí nastavení OCR"', 1)[1]
        self.assertIn("GameLingoOCRConfig.reset(activity)", reset)
        self.assertNotIn("OblastTitulku.oblast =", reset)
        self.assertNotIn("setRegion(activity", reset)
        self.assertIn("meetsMinimumHeight(it.boundingBox?.height() ?: 0, ch, minimumHeight)", automatic)
        self.assertIn("minimumHeight: minBlueHeight", model)
        section = pipeline.split("func recognizeAutomaticZone", 1)[1].split("func recognize(", 1)[0]
        self.assertIn("request.minimumTextHeight", section)

    def test_own_xbox_identity_and_xhome_ready_states(self):
        import importlib.util
        spec = importlib.util.spec_from_file_location("patch_xbox_identity", TOOLS/"patch_xbox_identity.py")
        patch = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(patch)
        base = ROOT/"vendor/playcaption/app/src/main/java/cz/titulky/tv"
        account = code(base/"XboxUcet.kt")
        # Match the build: remove obsolete credential export before patching.
        start = account.index('    /**\n     * Pro „Vyhledat televizi“ v telefonu:')
        end = account.index('    fun ulozKonzoli(', start)
        security_spec = importlib.util.spec_from_file_location("console_credential_security", TOOLS/"console_credential_security.py")
        security = importlib.util.module_from_spec(security_spec)
        security_spec.loader.exec_module(security)
        account = patch.patch_account(security.secure_xbox_source(account[:start] + account[end:]))
        session = patch.patch_session(code(base/"XboxSpojeni.kt"))
        ios = code(IOS/"XboxAuthorization.swift")
        remote = code(IOS/"XboxRemotePlay.swift")
        self.assertIn(patch.CLIENT_ID, account)
        self.assertIn(patch.CLIENT_ID, ios)
        self.assertNotIn(patch.OLD_CLIENT_ID, account)
        self.assertNotIn(patch.OLD_CLIENT_ID, ios)
        self.assertIn('"refresh_gamelingo_v1"', account)
        self.assertNotIn('getString("refresh",', account)
        self.assertIn('GameLingoCredentialStore.read(p, "xbox", "refresh_gamelingo_v1")', account)
        self.assertIn('mapOf("refresh_gamelingo_v1" to refresh, "pristupMs_gamelingo_v1" to access)', account)
        self.assertIn('expiryField = "pristupMsDo_gamelingo_v1"', account)
        self.assertIn('p.getLong("pristupMsDo_gamelingo_v1", 0)', account)
        self.assertIn('edit.putLong(expiryField, expiry)', code(TOOLS/"GameLingoCredentialStore.kt"))
        wire = code(TOOLS/"wire_android_devices.py")
        self.assertLess(wire.index("install_console_security(folder)"), wire.index("patch_xbox_identity(folder)"))
        self.assertIn("cz.caseycz.gamelingo.xbox.oauth.v1", ios)
        self.assertIn('"ReadyToConnect", "Provisioned" ->', session)
        self.assertIn('state == "ReadyToConnect" || state == "Provisioned"', remote)
        for source in (account, session, ios, remote):
            self.assertNotIn("PURPOSE_XBOX_CLOUD_CONSOLE_TRANSFER_TOKEN", source)
            self.assertNotIn("tokenPropojeni(", source)
            self.assertNotIn("transferToken(", source)
        self.assertIn("patch_xbox_identity(folder)", code(TOOLS/"wire_android_devices.py"))
        self.assertIn("serverId", remote)
        self.assertIn("serverId", session)

    def test_ios_internal_identity_uses_gamelingo_names(self):
        self.assertFalse((IOS/"PlayCaptionIOSApp.swift").exists())
        self.assertFalse((IOS/"PlayCaptionTV.swift").exists())
        self.assertIn("struct GameLingoIOSApp: App", code(IOS/"GameLingoIOSApp.swift"))
        self.assertIn("final class GameLingoTVReceiver", code(IOS/"GameLingoTVReceiver.swift"))
        self.assertIn("struct GameLingoDiscoveredTV", code(IOS/"GameLingoTVReceiver.swift"))
        self.assertIn("PLAYCAPTION_TV", code(IOS/"GameLingoTVReceiver.swift"))
        import re
        for path in IOS.rglob("*.swift"):
            self.assertIsNone(re.search(r"\bPlayCaption(?:TV|Device|IOSApp)\b", code(path)), str(path))

    def test_obsolete_android_transformers_are_not_part_of_current_build(self):
        for name in ("polish_gamelingo.py", "prepare_android_namespace.py"):
            self.assertFalse((TOOLS/name).exists(), name)
            for path in (ROOT/".github/workflows").glob("*.yml"):
                self.assertNotIn(name, code(path))
            self.assertNotIn(name, code(TOOLS/"prepare_android_project.py"))

    def test_android_build_uses_verified_local_source(self):
        workflow = code(ROOT/".github/workflows/audit-0.5-ci.yml")
        for variant in ("mobile", "tv"):
            self.assertIn(f"prepare_android_project.py {variant} upstream", workflow)
        self.assertNotIn("repository: AdamRuzick4/PlayCaption-app", workflow)
        prepare = code(TOOLS/"prepare_android_project.py")
        self.assertNotIn("vendor/playcaption", prepare)
        self.assertNotIn("worktree", prepare)
        self.assertIn('lock["tree"] + ":" + rel', code(TOOLS/"package_license_notices.py"))

    def test_translation_language_guard_and_receive_only_xbox_audio(self):
        ios = code(IOS/"XboxRemotePlay.swift")
        android = code(TOOLS/"wire_android_devices.py")
        self.assertIn("audio.direction = .recvOnly", ios)
        self.assertNotIn("audio.direction = .sendRecv", ios)
        self.assertIn('"RtpTransceiver.RtpTransceiverDirection.RECV_ONLY", "Xbox receive-only audio"', android)
        self.assertIn("GLTranslationLanguage.accepts(restored", code(IOS/"CaptionPipeline.swift"))
        self.assertEqual(code(IOS/"TranslationCache.swift").count("GLTranslationLanguage.accepts(result, target: target)"), 2)
        self.assertEqual(code(TOOLS/"GameLingoTranslationCache.kt").count("GameLingoTranslationLanguage.accepts(result,target)"), 2)
        self.assertIn("GameLingoTranslationLanguage.accepts(it,", code(TOOLS/"wire_gamelingo_languages.py"))
        self.assertIn("GameLingoTranslationLanguage.accepts(result, target)", code(TOOLS/"mobile_offline_translation.py"))

    def test_phone_blackout_is_only_for_live_tv_output_and_restores(self):
        ios = code(IOS/"GameLingoHome.swift")
        self.assertIn("Color.black", ios)
        self.assertIn("screen.brightness = 0", ios)
        self.assertIn("screen.brightness = brightness", ios)
        self.assertIn("if phase != .active { restoreScreen() }", ios)
        self.assertIn("if !connected { restoreScreen() }", ios)
        self.assertIn("!editorOnly && !isFinishing", MOBILE_CAPTIONS)
        self.assertIn("Propojeni.Vysilac.cilIp?.let { GameLingoTVPairing.connected(it) } == true", MOBILE_CAPTIONS)
        self.assertIn("FLAG_KEEP_SCREEN_ON", MOBILE_CAPTIONS)
        self.assertIn("screenBrightness = 0.01f", MOBILE_CAPTIONS)
        self.assertIn("if (!canDimScreen()) restoreScreen()", MOBILE_CAPTIONS)
        self.assertIn("dialog.dismiss()", MOBILE_CAPTIONS)

    def test_short_dialogue_geometry_respects_selected_mode(self):
        redesign = code(TOOLS/"redesign_gamelingo.py")
        wire = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn('select=base/SRC/"VyberTitulku.kt"', redesign)
        self.assertIn('GameLingoDialogueText.readableLine(it.text, GameLingoOCRConfig.mode == "street")', redesign)
        self.assertNotIn('geometry = folder / "VyberTitulku.kt"', wire)
        self.assertIn("fun readableLine", code(TOOLS/"GameLingoDialogueText.kt"))
        self.assertIn("if text == accepted", code(IOS/"CaptionStability.swift"))

    def test_camera_full_image_failure_does_not_block_other_blocks(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        for source in (ios, android):
            self.assertIn("blockRetryAt", source)
            self.assertIn("consecutiveFailures >= 2", source)
            self.assertIn("attempted", source)
        self.assertIn("!attempted.contains($0.text)", ios)
        self.assertIn("it.text !in attempted", android)
        self.assertIn("self.blockRetryAt[original] = ProcessInfo.processInfo.systemUptime + 5", ios)
        self.assertIn("blockRetryAt[original] = SystemClock.elapsedRealtime() + 5000L", android)
        self.assertIn("blockRetryAt.removeAll()", ios)
        self.assertIn("blockRetryAt.clear()", android)

    def test_camera_reconstructs_only_supported_smooth_surfaces(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        for key in ("struct GLCameraSurface: Sendable", "func reconstructedSurface(for rect: CGRect",
                    "(12...100).contains(variation)", "contrast(a) >= 4.5, contrast(b) >= 4.5",
                    "guard agreement >= 8 else { return nil }", "let horizontal = abs(block.angle) < 0.06",
                    "blocks[index].surface = palette.reconstructedSurface", "surface: block.surface",
                    "if let surface = overlay.surface", "LinearGradient(colors:",
                    "GLCameraPalette.color(overlay.background)"):
            self.assertIn(key, ios)
        for key in ("data class CameraSurface", "fun reconstructedSurface(bitmap: Bitmap",
                    "distance(a, b) !in 12..100", "contrast(a) < 4.5f || contrast(b) < 4.5f",
                    "if (agreement < 8) return null", "val horizontal = kotlin.math.abs(angle) < 3.44f",
                    "reconstructedSurface(bitmap, rect, background, ink)", "block.ink, block.surface",
                    "overlay.surface?.let", "android.graphics.LinearGradient(", "paint.shader = null"):
            self.assertIn(key, android)

    def test_camera_texture_weight_and_perspective_retry(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        for key in ("struct GLCameraQuad: Sendable", "guard cross > 0.001",
                    "t.m14 = g / size.width", "t.m24 = h / size.height",
                    ".projectionEffect(projection ??", "textureAndWeight(for rect:",
                    "let inkMask = source.map", "mask.filter({$0}).count <= w*h*65/100",
                    "donors.allSatisfy", "guard let found else { return (nil,weight) }",
                    "overlay.weight == 2 ? .bold", "CIPerspectiveCorrection",
                    "attempted: &attemptedRectification", "original.confidence + 0.08",
                    "results.count == 1", "if wholeImage && !attemptedRectification"):
            self.assertIn(key, ios)
        for key in ("data class CameraQuad", "setPolyToPoly(src, 0, dst, 0, 4)",
                    "canvas.concat(projection)", "fun textureAndWeight(bitmap:",
                    "val inkMask = BooleanArray", "mask.count { it } > w*h*65/100",
                    "donors.any { color ->", "found ?: return CameraAppearance(null,weight)",
                    "2 -> 700; 1 -> 600; else -> 400", "fun rectifiedCrop(bitmap:",
                    "warp.setPolyToPoly(src,0,dst,0,4)", "line.confidence",
                    "originalScore+.08f", "finishFrame(index, improved)",
                    "validFrame() && task.isSuccessful",
                    "GameLingoOCRPreprocessor.retryBitmap(cropped", "GameLingoOCRPreprocessor.shouldAcceptRetry",
                    "rectified.recycle()"):
            self.assertIn(key, android)

    def test_camera_ink_confidence_and_reading_order(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        for key in ("recognized.confidence >= 0.30", "!wholeImage || recognized.confidence",
                    "palette?.ink(for: rect, background: background)",
                    "best.count >= 8", ">= 4.5 ? rgb : nil",
                    "GLCameraPalette.compatibleInk(previous.ink, block.ink)",
                    "wholeImage ? Self.columnOrder(rows) : rows",
                    "sorted.count - index >= 2"):
            self.assertIn(key, ios)
        for key in ("block.lines.map { it.confidence }.filter { it > 0f }",
                    "scores.average() < .30", "sampleInk(bitmap, rect, background)",
                    "best[0] < 8", "contrast(it) >= 4.5f",
                    "overlay.ink ?: (if", "if (region.full) columnOrder(blocks) else blocks",
                    "sorted.size - i >= 2"):
            self.assertIn(key, android)

    def test_ios_camera_delivery_has_one_latest_frame_mailbox(self):
        camera = code(IOS/"GameLingoCameraScreen.swift")
        self.assertIn("LatestFrameMailbox<(UIImage, [GLCameraBlock], Int)>", camera)
        self.assertIn("guard frames.offer((image, blocks, frameRevision)) else { return }", camera)
        self.assertIn("while let (image, blocks, frameRevision) = frames.takeNext()", camera)
        self.assertIn("self.revision == frameRevision", camera)
        self.assertIn("cameraFrames?.setEnabled(false)", camera)
        self.assertIn("cameraFrames?.setEnabled(true)", camera)
        self.assertIn("cameraFrames?.close()\n        cameraFrames = nil", camera)

    def test_camera_live_block_pipeline_optimization(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        for key in ("visible.intersection(previousVisible)", "visible.isDisjoint(with: previousVisible)",
                    "self.translationRequest == request", "self.previousVisible.contains(original)",
                    "self.overlayCache[$0.text] == nil", "cacheOrder.removeFirst()",
                    "private let textRequest = VNRecognizeTextRequest()", "autoreleasepool {",
                    "OCRAdaptiveBudget.interval(base: floor", "stableFrames >= 3 ? max(base, 0.55)",
                    "candidate.split(whereSeparator: { $0.isWhitespace })"):
            self.assertIn(key, ios)
        for key in ("visible.intersect(previousVisible)", "request == translationRequest",
                    "original in previousVisible", "it.text !in overlayCache",
                    "overlayCache.keys.firstOrNull()", "output.post { next() }",
                    "GameLingoOCRAdaptiveBudget.interval(floor,analysisCost,pressure)", "GameLingoOCRAdaptiveBudget.record", "Bitmap.createScaledBitmap",
                    "if (fallback !== bitmap) bitmap.recycle()", "normalized(candidate) == normalized(text)"):
            self.assertIn(key, android)

    def test_camera_overlay_reuses_only_visible_recognized_text(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        self.assertIn("currentBlocks.enumerated().compactMap", ios)
        self.assertIn("overlayCache[block.text]", ios)
        self.assertIn("overlayCache.count >= 256", ios)
        self.assertIn("if overlaySource != source", ios)
        self.assertIn("currentBlocks.mapNotNull", android)
        self.assertIn("overlayCache[block.text]", android)
        self.assertIn("overlayCache.size >= 256", android)
        self.assertIn("if (overlaySource != from)", android)

    def test_history_records_accepted_camera_and_automatic_results(self):
        model = code(IOS/"GameLingoIOSApp.swift")
        camera = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        automatic = code(TOOLS/"GameLingoAutomaticOCR.kt")
        self.assertIn('translationHistory.append(kind: "Automatický"', model)
        self.assertIn('translationHistory.append(kind: "Kamera"', model)
        self.assertEqual(camera.count("model.recordCameraHistory("), 2)
        self.assertEqual(android.count('GameLingoTranslationHistory.append("Kamera"'), 2)
        self.assertIn('GameLingoTranslationHistory.append("Automatický",source,target,t.block.text,corrected)', automatic)
        self.assertNotIn("GameLingoOCRConfig.expired(context, at-now)", automatic)

    def test_camera_navigation_zoom_and_empty_text_parity(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        self.assertIn('contentDescription = tr("Zpět")', android)
        self.assertIn('setOnClickListener { finish() }', android)
        self.assertIn('(width / .9f).toInt()', android)
        self.assertIn('if (!prefs.contains("target"))', android)
        self.assertIn("c.cameraControl.setZoomRatio(zoom.coerceIn", android)
        self.assertIn("self.applyZoom()", ios)
        self.assertIn("requestedZoom", ios)
        self.assertIn("translating || output.text.isNotEmpty()", android)
        self.assertIn("c.cameraControl.enableTorch(false)", android)
        self.assertIn("runCatching { c.cameraControl.enableTorch(desired) }", android)

    def test_camera_torch_is_icon_only_in_header(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        self.assertIn("ToolbarItem(placement: .topBarTrailing)", ios)
        self.assertIn('.accessibilityLabel("Svítilna")', ios)
        self.assertNotIn('Label("Svítilna",', ios)
        self.assertIn("torchButton = ImageButton(this)", android)
        self.assertIn('contentDescription = tr("Svítilna")', android)
        self.assertIn("addView(torchButton, LinearLayout.LayoutParams(px(48), px(48)))", android)
        self.assertNotIn("actions.addView(torchButton", android)

    def test_camera_continuous_autofocus(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        self.assertIn("device.focusMode = .continuousAutoFocus", ios)
        self.assertIn("device.autoFocusRangeRestriction = .none", ios)
        self.assertIn("device.focusMode = .autoFocus", ios)
        self.assertIn("device.exposureMode = .continuousAutoExposure", ios)
        self.assertIn("self.configureAutomaticFocus()", ios)
        self.assertLess(ios.index("self.session.startRunning()"), ios.index("self.configureAutomaticFocus()"))
        self.assertIn("camera?.cameraControl?.cancelFocusAndMetering()", android)
        self.assertLess(android.index("camera = p.bindToLifecycle"), android.index("camera?.cameraControl?.cancelFocusAndMetering()"))

    def test_camera_torch_state_and_lifecycle(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        self.assertIn("try device.setTorchModeOn(level: AVCaptureDevice.maxAvailableTorchLevel)", ios)
        self.assertIn("self.session.isRunning, let device = self.device, device.hasTorch", ios)
        self.assertIn("self.torchRequest == request", ios)
        self.assertIn("state.previewSession == nil || state.torchPending", ios)
        self.assertIn("capture?.stop(); resetTorch()", ios)
        self.assertIn("c.cameraInfo.torchState.observe(this)", android)
        self.assertIn("c.cameraInfo.torchState.value != TorchState.ON", android)
        self.assertIn("camera?.cameraInfo?.torchState?.removeObservers(this)", android)
        self.assertIn("torchPending = false; torchFailed = false", android)

    def test_camera_translation_layout_does_not_reflow(self):
        ios = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        self.assertIn("translationPanel", ios)
        self.assertIn(".frame(height: 108)", ios)
        self.assertIn(".safeAreaInset(edge: .bottom", ios)
        self.assertIn("preview.aspectRatio(fullImage ? 9.0 / 16.0", ios)
        self.assertIn("root.addView(outputViewport, LinearLayout.LayoutParams(-1, px(108)))", android)
        self.assertIn("addView(controls, LinearLayout.LayoutParams(-1, -2))", android)
        self.assertNotIn("output.visibility =", android)
        self.assertNotIn("preview.bitmap?.let { it.height.toFloat() / it.width }", android)

    def test_camera_language_selection_is_independent(self):
        camera = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        pipeline = code(IOS/"CaptionPipeline.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        self.assertIn('Text("Automaticky").tag("auto")', camera)
        self.assertIn("NLLanguageRecognizer()", camera)
        self.assertIn("request.supportedRecognitionLanguages()", camera)
        self.assertIn("request.automaticallyDetectsLanguage", camera)
        self.assertIn("GLTargetLanguage.allCases", camera)
        self.assertIn("sourceCode: source.rawValue", pipeline)
        self.assertIn("GLTargetLanguage(rawValue: sourceCode)", pipeline)
        self.assertIn("pipeline.translate(original, sourceCode: source, to: target)", model)
        self.assertIn("LanguageIdentification.getClient()", android)
        self.assertIn("languageIdentifier.identifyLanguage(text)", android)
        self.assertIn("languageIdentifier.close()", android)
        self.assertIn("cameraLanguages", android)
        self.assertIn("translatorSource != from", android)
        self.assertIn("updatePreviewHeight()", android)
        self.assertNotIn("preview.frame(height: 340)", camera)

    def test_camera_region_editor_uses_direct_manipulation(self):
        camera = code(IOS/"GameLingoCameraScreen.swift")
        android = code(TOOLS/"GameLingoCameraActivity.kt")
        for obsolete in ("Vodorovná pozice oblasti", "Šířka oblasti", "Velikost oblasti"):
            self.assertNotIn(obsolete, camera)
            self.assertNotIn(obsolete, android)
        self.assertIn("GLNeonPanel(emphasized: true)", camera)
        self.assertIn("regionEditor(size: proxy.size)", camera)
        self.assertIn("DragGesture(minimumDistance: 0", camera)
        self.assertIn("ForEach(0..<4", camera)
        self.assertIn(".onEnded { _ in commitRegion", camera)
        self.assertIn('AppStorage("gamelingo.camera.regionX")', camera)
        self.assertIn("state.configure(source: source, target: target, region: fullImage ? region : rect", camera)
        self.assertIn("if self.session.isRunning {", camera)
        self.assertIn("self.ready(self.session)", camera)
        self.assertNotIn("self.previewSession = capture.session", camera)
        self.assertIn("previewLayer.frame = bounds", camera)
        self.assertIn("previewLayer.isPreviewing", camera)
        self.assertIn("fallback: state.image", camera)
        self.assertIn("MotionEvent.ACTION_MOVE, MotionEvent.ACTION_UP", android)
        self.assertIn("MotionEvent.ACTION_CANCEL", android)
        self.assertIn("onRegionCommitted(Region(false", android)
        self.assertIn("parent.requestDisallowInterceptTouchEvent(true)", android)
        self.assertIn("canvas.drawCircle(cx, cy", android)
        self.assertIn('getSharedPreferences("gamelingo_camera", MODE_PRIVATE)', android)
        self.assertIn("livePreview.previewStreamState.observe(this)", android)
        self.assertIn("PreviewView.StreamState.STREAMING", android)
        self.assertIn('button("Obnovit oblast")', android)

    def test_reset_defaults_preserves_profiles_and_pairing(self):
        ios_model = code(IOS/"GameLingoIOSApp.swift")
        reset = ios_model.split("func restoreDefaultSettings() {", 1)[1].split(
            '    @Published var status = "Připraveno"', 1)[0]
        self.assertIn("guard !isRunning else { return }", reset)
        self.assertIn("setAutomaticGameDialogue(false)", reset)
        self.assertIn("updateAutomaticZones(AutomaticOCRZone.initial)", reset)
        self.assertNotIn("appLanguage =", reset)
        for setting in ("ocrMode", "manualOCRBox", "choicesArea",
                        "phoneFontScale", "tvTextColor", "outputWidth"):
            self.assertIn(setting + " =", reset)
        for protected in ("gameProfiles =", "devices =", "xbox =", "playStation =",
                          "removePersistentDomain", "removeAll()"):
            self.assertNotIn(protected, reset)
        ios_settings = code(IOS/"SettingsHomeView.swift")
        self.assertIn("model.restoreDefaultSettings()", ios_settings)
        self.assertIn(".disabled(model.isRunning)", ios_settings)

        android = code(TOOLS/"GameLingoSettings.kt")
        android_reset = android.split("fun restoreDefaultSettings(a: Activity,", 1)[1].split(
            "fun confirmRestoreDefaults", 1)[0]
        self.assertIn("RemotePlayService.aktivni", android_reset)
        self.assertIn("PrijemService.bezi", android_reset)
        self.assertIn("directTVBusy()", android_reset)
        self.assertNotIn("Nastaveni(a).jazyk =", android_reset)
        self.assertNotIn("GameLingoScreenTranslationService", android_reset)
        for pref in ("gamelingo_automatic", "gamelingo_phone_subtitles",
                     "gamelingo_tv_local_style", "gamelingo_tv_parity"):
            self.assertIn(pref, android_reset)
        self.assertEqual(android_reset.count('getSharedPreferences("gamelingo_phone_subtitles"'), 1)
        self.assertIn('.remove("color").remove("opacity")', android_reset)
        self.assertIn("if (!editor.commit()) success = false", android_reset)
        self.assertIn("return success", android_reset)
        self.assertIn('.remove("stability").remove("matchBackground")', android_reset)
        self.assertIn("GameLingoOCRConfig.reset(a)", android_reset)
        self.assertIn("Volby.nacti(a)", android_reset)
        self.assertIn("OblastTitulku.nacti(a)", android_reset)
        self.assertNotIn(".clear()", android_reset)
        for protected in ('"tv_profily"', '"gamelingo_game_profiles"',
                          '"gamelingo_pairing"'):
            self.assertNotIn(protected, android_reset)
        self.assertIn("confirmRestoreDefaults(activity) { onRefresh() }", android)
        tv = code(TOOLS/"GameLingoTVSettings.kt")
        self.assertIn("GameLingoSettings.confirmRestoreDefaults(a,", tv)
        self.assertIn("directTVBusy = { GameLingoScreenTranslationService.running }", tv)

    def test_localized_region_editor_preserves_geometry_and_menu_icons(self):
        layout = code(TOOLS/"GameLingoDirectTVLayout.kt")
        phone = code(TOOLS/"GameLingoSettings.kt")
        tv = code(TOOLS/"GameLingoTVSettings.kt")
        self.assertIn('active.text=tr(names[selected])', layout)
        self.assertIn('GameLingoLanguages.ui(context, names[i].substringBefore(" ·"))', layout)
        self.assertIn('KEYCODE_DPAD_LEFT', layout)
        self.assertIn('storedGreen', layout)
        self.assertIn('menu("globe", "Jazyky"', phone)
        self.assertIn('tile("globe", "Jazyky"', tv)

    def test_cache_controls_guard_direct_tv_capture_and_close_disabled_database(self):
        cache = code(TOOLS/"GameLingoTranslationCache.kt")
        self.assertIn("private fun busy() = GameLingoLanguages.translationSettingsBusy()", cache)
        self.assertIn("if (GameLingoTranslationCache.isChanging()) return", cache)
        self.assertIn('GameLingoLanguages.ui(a, "Vymazat uložené překlady")', cache)
        self.assertIn('GameLingoLanguages.ui(a, "Překladová cache")', cache)
        self.assertIn("if (!enable) {\n                            store?.close()\n                            store = null", cache)
        self.assertIn("Cache vypnuta; uložené překlady lze vymazat zvlášť.", cache)
        self.assertIn("epoch.incrementAndGet()", cache)

    def test_localized_tv_welcome_qr_and_cache(self):
        ui = code(TOOLS/"GameLingoTVUi.kt")
        qr = code(TOOLS/"GameLingoQRDisplay.kt")
        scanner = code(TOOLS/"GameLingoQRScanner.kt")
        cache = code(TOOLS/"GameLingoTranslationCache.kt")
        self.assertIn('GameLingoLanguages.ui(a, "Vítej v GameLingo TV")', ui)
        self.assertIn('GameLingoLanguages.ui(activity, "Párování pomocí QR")', qr)
        self.assertIn('GameLingoLanguages.ui(activity, "Načti QR kód z GameLingo TV")', scanner)
        self.assertIn('GameLingoLanguages.ui(a, "Vypnout paměť")', cache)
        self.assertIn('QRCodeWriter().encode(target', qr)
        self.assertIn('GameLingoTranslationCache.manage(a, value)', cache)

    def test_localized_help_and_about_preserve_license_and_phone_keys(self):
        help_ui = code(TOOLS/"GameLingoHelp.kt")
        about = code(TOOLS/"GameLingoAbout.kt")
        patch = code(TOOLS/"direct_tv_mode.py")
        self.assertIn('GameLingoLanguages.ui(activity, descriptionKey)', help_ui)
        self.assertIn('text = tr(value)', about)
        self.assertIn('AGPL-3.0', about)
        self.assertIn('notices ?: tr(', about)
        self.assertIn('GameLingoLanguages.ui(c, "Odpárovat")', patch)
        self.assertIn('IPhoneTVPairing.unpair(c, phone.id)', patch)

    def test_help_uses_shared_modules_and_contextual_steps(self):
        help_ui = code(TOOLS/"GameLingoHelp.kt")
        ui = code(TOOLS/"GameLingoTVUi.kt")
        pairing = code(TOOLS/"GameLingoTVPairing.kt")
        self.assertNotIn("GameLingoPhoneSubtitleStyle", pairing)
        self.assertNotIn("GameLingoDiagnostics.showTechnicalLog", code(TOOLS/"GameLingoTVSettings.kt"))
        self.assertIn("fun showTechnicalLog(a: Activity)", help_ui)
        self.assertIn('topic=="diagnostics" && !GameLingoTVUi.isTV(activity)', help_ui)
        self.assertIn("stepCounter.text=", help_ui)
        self.assertIn('GameLingoLanguages.ui(a,"Počet předchozích replik")', ui)
        for topic in ("languages", "ocr", "translation", "appearance", "profiles", "history", "cache"):
            self.assertIn('"' + topic + '" -> listOf(', help_ui)

    def test_diagnostics_selected_receiver_and_automatic_help(self):
        ios = code(IOS/"SettingsHomeView.swift")
        android = code(TOOLS/"GameLingoDiagnostics.kt")
        tv = code(TOOLS/"GameLingoTVSettings.kt")
        help_ui = code(TOOLS/"GameLingoHelp.kt")
        self.assertIn("guard canTestTV else { return }", ios)
        self.assertIn("current.posledniId == selected.id", android)
        self.assertIn("!file.exists() || file.delete()", tv)
        self.assertIn('topic == "regions" && GameLingoAutomaticConfig.enabled(activity)', help_ui)
        self.assertIn('if(automaticRegions) "automaticRegions" else topic', help_ui)

    def test_diagnostics_preview_and_log_are_scoped_and_safe(self):
        mobile = code(TOOLS/"GameLingoDiagnostics.kt")
        tv = code(TOOLS/"GameLingoTVSettings.kt")
        ios = code(IOS/"SettingsHomeView.swift")
        self.assertIn("GameLingoTVUi.mountPage(activity,dialog", mobile)
        shared = code(TOOLS/"GameLingoHelp.kt")
        self.assertIn("line.substring(9) in safeEvents", shared)
        self.assertIn("takeLast(60)", shared)
        self.assertIn("GameLingoTVPairing.verify(activity,target)", mobile)
        self.assertIn("current.posledniId != target.id", mobile)
        self.assertIn("GameLingoLanguages.translationSettingsBusy()", mobile)
        self.assertIn("GameLingoHelp.showTechnicalLog(a)", tv)
        self.assertIn("refreshPage?.dismiss()", tv)
        self.assertIn("disabled: !canTestTV", ios)
        guard = ios.split("private var canTestTV: Bool", 1)[1].split("var body: some View", 1)[0]
        for condition in ("!model.isRunning", "model.devices.subtitleOutput == .googleTV",
                          "model.tv.receiverPaired && model.tv.receiverConnected",
                          "== selected.ipAddress"):
            self.assertIn(condition, guard)

    def test_localized_device_pairing_and_diagnostics(self):
        device = code(TOOLS/"GameLingoDeviceCenter.kt")
        pairing = code(TOOLS/"GameLingoTVPairing.kt")
        diagnostics = code(TOOLS/"GameLingoDiagnostics.kt")
        self.assertIn('GameLingoLanguages.ui(c, "Přidat zařízení")', device)
        self.assertIn('GameLingoLanguages.ui(activity, "Spárovat")', pairing)
        self.assertIn('GameLingoLanguages.ui(activity, "Ověřit spojení s TV")', diagnostics)
        self.assertIn('setText(initialPin.takeIf', pairing)
        self.assertIn('item.original+"\\n\\n"+item.translated', diagnostics)

    def test_profiles_optional_and_localized_without_translating_names(self):
        phone = code(TOOLS/"GameLingoProfiles.kt")
        tv = code(TOOLS/"GameLingoTVProfiles.kt")
        glossary = code(TOOLS/"GameLingoGlossaryUi.kt")
        self.assertIn('if (names.isEmpty()) { onChosen(); return }', tv)
        self.assertIn('GameLingoLanguages.ui(a, "Aktuální nastavení")', tv)
        self.assertIn('text(activity,name,16f', phone)
        self.assertIn('GameLingoVisualKit.detailRow(a,"gamecontroller",name,', tv)
        self.assertIn('setText(saved?.text.orEmpty())', glossary)

    def test_localized_region_and_appearance_controls(self):
        lang = code(TOOLS/"GameLingoLanguages.kt")
        regions = code(TOOLS/"GameLingoRegions.kt")
        phone = code(TOOLS/"GameLingoSubtitleAppearance.kt")
        tv = code(TOOLS/"GameLingoTVCaptionStyle.kt")
        for label in ("Otevřít editor oblastí", "Velikost písma", "Náhled na TV", "Pozadí titulků"):
            self.assertIn(label, json.loads(code(ROOT/"shared/locales/cs.json")))
        self.assertIn("text = tr(name)", regions)
        self.assertIn("this.text = tr(label)", phone)
        self.assertIn("this.text = GameLingoPhoneSubtitleStyle.sample(activity)", phone)
        self.assertIn("title.text=tr(labelText)", tv)

    def test_android_localized_ocr_translation_and_history(self):
        lang = code(TOOLS/"GameLingoLanguages.kt")
        settings = code(TOOLS/"GameLingoSettings.kt")
        ocr = code(TOOLS/"GameLingoOCRSettings.kt")
        history = code(TOOLS/"GameLingoHistoryUi.kt")
        for label in ("Překládat dialogy", "Režim OCR", "Uchovávat historii", "Výchozí oblast", "Automaticky"):
            self.assertIn(label, json.loads(code(ROOT/"shared/locales/cs.json")))
        self.assertIn("GameLingoLanguages.ui(c, title)", settings)
        self.assertIn("this.text = tr(value)", ocr)
        self.assertIn('text = tr("Uchovávat historii")', history)
        self.assertIn("entry.translated", history)
        self.assertIn("entry.original", history)

    def test_active_session_controls_and_offline_news_entry(self):
        home = code(IOS/"GameLingoHome.swift")
        device = home.split("Button { openSelectedConsole() }", 1)[1].split("actionButton", 1)[0]
        self.assertEqual(device.count(".disabled(model.isRunning)"), 2)
        for about in (code(TOOLS/"GameLingoAbout.kt"),
                      code(ROOT/"android/mobile/app/src/main/java/cz/titulky/tv/GameLingoAbout.kt"),
                      code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoAbout.kt")):
            self.assertIn('GameLingoHelp.showNews(activity)', about)
        windows = code(ROOT/"windows/GameLingo.Windows/MainWindow.xaml.cs")
        self.assertIn("ResetDefaults.IsEnabled=storageOk&&index>=0", windows)

    def test_control_actions_revalidate_current_source_and_session(self):
        windows = code(ROOT/"windows/GameLingo.Windows/MainWindow.xaml.cs")
        source = windows.split("private bool TryGetRegionSource", 1)[1].split("private void RefreshProfiles", 1)[0]
        self.assertIn("AutoTile.IsChecked==true", source)
        self.assertIn("ZoneList.SelectedIndex>=zones.Count", source)
        self.assertIn("Display.SelectedItem is not CaptureSource selected", source)
        self.assertIn("VirtualScreen.Contains(bounds)", source)
        self.assertIn("ReportUnavailableSource();return false;", source)
        self.assertEqual(windows.count("if(!TryGetRegionSource(out var source,out var "), 2)
        self.assertIn("Missing capture source silently accepted", windows)
        self.assertIn("Manual region command enabled in automatic mode", windows)
        self.assertIn("if(source.Bounds()!=bounds){ReportUnavailableSource();return;}", windows)
        self.assertIn("if(source.Bounds()!=initial){ReportUnavailableSource();return;}", windows)
        ios = code(IOS/"GameLingoTVSetupScreen.swift")
        self.assertIn("let connected = tv.receiverConnected && enteredIP == record.ipAddress", ios)
        self.assertIn('LocalizedStringKey(connected ? "Připojeno" : "Vybraná")', ios)
        self.assertIn("foregroundStyle(connected ? GLStyle.green : GLNeon.cyan)", ios)
        for android in (code(TOOLS/"GameLingoDeviceCenter.kt"),
                        code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoDeviceCenter.kt")):
            qr = android.split("GameLingoQRScanner.scan(c) { qr ->", 1)[1].split("val existing", 1)[0]
            self.assertIn("c.isFinishing || c.isDestroyed", qr)
            self.assertIn("RemotePlayService.aktivni", qr)
            self.assertIn("return@scan", qr)
            remove = android.rsplit('.setPositiveButton(GameLingoLanguages.ui(c, "Odebrat"))', 1)[1].split("tvStore.odeber(tv.id)", 1)[0]
            self.assertIn("RemotePlayService.aktivni", remove)
            self.assertIn("return@setPositiveButton", remove)

    def test_settings_mode_updates_without_reopening(self):
        automatic = code(TOOLS/"GameLingoAutomaticConfig.kt")
        phone = code(TOOLS/"GameLingoSettings.kt")
        tv = code(TOOLS/"GameLingoTVSettings.kt")
        visual = code(TOOLS/"GameLingoVisualKit.kt")
        self.assertIn('putBoolean("enabled", index == 1).apply()', automatic)
        self.assertIn("onChanged()", automatic)
        self.assertIn("onChanged = onRefresh", phone)
        self.assertIn("onRefresh = { openTab(3) }", MOBILE_HOME)
        self.assertRegex(visual, r'tag\s*=\s*"gamelingo-detail"')
        for index, detail in ((1, "GameLingoAutomaticConfig.label(a)"),
                              (2, '"Stabilita překladu"'), (3, '"Automatické zóny"')):
            self.assertRegex(tv, rf'{index} -> [^\n]*{re.escape(detail)}')
        self.assertIn("onChanged = ::refreshLanguage", tv)
        self.assertIn("if (!busy(a)) GameLingoAutomaticConfig.mode", tv)

    def test_automatic_translation_has_own_settings_and_no_manual_age_limit(self):
        swift = code(IOS/"SettingsHomeView.swift")
        mode = swift.split("private struct GameLingoTranslationSettingsView",1)[1].split("struct GameLingoAppearanceSettingsView",1)[0]
        self.assertIn("if model.automaticGameDialogue", mode)
        self.assertIn("$model.automaticStability", mode)
        self.assertIn("$model.automaticMatchBackground", mode)
        android = code(TOOLS/"GameLingoSettings.kt")
        automatic = android.split("if (GameLingoAutomaticConfig.enabled(activity)) {",1)[1].split('add(row(activity, "Překládat dialogy"',1)[0]
        self.assertIn("setStability", automatic)
        self.assertIn("setMatchBackground", automatic)
        self.assertIn("return", automatic)
        model = code(IOS/"GameLingoIOSApp.swift")
        auto = model.split("private func scheduleAutomaticTranslations",1)[1].split("private func processFrame",1)[0]
        self.assertNotIn("maxTranslationAge", auto)
        self.assertNotIn("GameLingoOCRConfig.expired", code(TOOLS/"GameLingoAutomaticOCR.kt"))

    def test_mode_specific_area_navigation_and_profile_refresh(self):
        settings = code(TOOLS/"GameLingoSettings.kt")
        tv_profiles = code(TOOLS/"GameLingoTVProfiles.kt")
        tv_settings = code(TOOLS/"GameLingoTVSettings.kt")
        automatic = code(TOOLS/"GameLingoAutomaticConfig.kt")
        ios = code(IOS/"GameLingoIOSApp.swift")
        self.assertIn("if (GameLingoAutomaticConfig.enabled(activity)) GameLingoAutomaticConfig.showZones(activity)", settings)
        self.assertIn("GameLingoOCRSettings.show(activity, ::openModeAreas)", settings)
        self.assertIn("showTranslation(activity, settings, ::openModeAreas, onLanguage)", settings)
        self.assertIn("GameLingoSettingsPlatform.showProfiles(activity, settings, onRefresh)", settings)
        self.assertIn("GameLingoProfiles.show(activity, settings, onRefresh)",
                      code(TOOLS/"android-resources/mobile/GameLingoSettingsPlatform.kt"))
        self.assertIn("if (GameLingoAutomaticConfig.enabled(a)) GameLingoAutomaticConfig.showZones(a)", tv_profiles)
        self.assertIn("if(openLayout) openModeAreas()", tv_profiles)
        self.assertIn("GameLingoTVProfiles.show(a, onApplied = ::refreshLanguage)", tv_settings)
        self.assertIn("GameLingoTVProfiles.show(activity, onRefresh)",
                      code(TOOLS/"android-resources/tv/GameLingoSettingsPlatform.kt"))
        self.assertIn("if (enabled(a) == (index == 1)) return@setOnClickListener", automatic)
        self.assertIn("guard !isRunning, automaticGameDialogue != enabled else { return }", ios)

    def test_mode_page_groups_ocr_translation_and_areas(self):
        home = code(IOS/"GameLingoHome.swift")
        sheet = home.split('.sheet(isPresented: $modeSheet)', 1)[1].split('.sheet(isPresented: $appearanceSheet)', 1)[0]
        self.assertIn("GameLingoTranslationModeView(model: model)", sheet)
        settings = code(IOS/"SettingsHomeView.swift")
        mode = settings.split("struct GameLingoTranslationModeView:", 1)[1].split("struct GameLingoLanguageSettingsView:", 1)[0]
        for marker in ("GLTranslationModePicker", "GameLingoOCRSettingsView",
                       "GameLingoTranslationSettingsView", "GLAutomaticZonesView",
                       "SubtitleSettingsView", "$showRegions"):
            self.assertIn(marker, mode)
        android = code(TOOLS/"GameLingoAutomaticConfig.kt")
        mode = android.split("fun mode(a:", 1)[1].split("fun modePicker(", 1)[0]
        for marker in ("modePicker(", "GameLingoOCRSettings.show(a, ::openAreas)",
                       "GameLingoSettings.showTranslation(a, settings, ::openAreas, onLanguage)",
                       "if (enabled(a)) showZones(a) else onStandardAreas()",
                       'tr("Oblasti obrazovky")', "tr(areaDetail())"):
            self.assertIn(marker, mode)
        for source in (MOBILE_HOME, code(TOOLS/"GameLingoTVSettings.kt")):
            self.assertIn("GameLingoAutomaticConfig.mode(", source)
            self.assertIn("onStandardAreas =", source)
            self.assertIn("onLanguage =", source)

    def test_pairing_cards_have_balanced_side_rails(self):
        for name, markers in (
            ("GameLingoSetupView.swift", (57, 32, 42)),
            ("GameLingoTVSetupScreen.swift", (72, 47)),
            ("GameLingoXboxScreen.swift", (44,)),
            ("PlayStation/GameLingoPlayStationSetup.swift", (46, 44)),
        ):
            with self.subTest(screen=name):
                source = code(IOS/name)
                for width in markers:
                    self.assertIn(f".frame(width: {width}, alignment: .trailing)", source)
                self.assertIn(".frame(maxWidth: .infinity)", source)
                self.assertIn(".multilineTextAlignment(.center)", source)
        device_center = code(TOOLS/"GameLingoDeviceCenter.kt")
        self.assertEqual(device_center.count("LinearLayout.LayoutParams(railSize, railSize)"), 2)
        self.assertIn('android.widget.FrameLayout.LayoutParams(-2, -2, Gravity.CENTER)', device_center)

    def test_pairing_ip_keyboard_and_ps_pin_dismissal(self):
        ps = code(IOS/"PlayStation/GameLingoPlayStationSetup.swift")
        tv = code(IOS/"GameLingoTVSetupScreen.swift")
        for source, field in ((ps, "IP adresa konzole"), (tv, "IP adresa televize")):
            field_source = source.split(f'TextField("{field}",', 1)[1].split(".textFieldStyle", 1)[0]
            self.assertIn(".keyboardType(.asciiCapable)", field_source)
            self.assertNotIn(".numbersAndPunctuation", field_source)
        self.assertIn(".focused($pinFocused)", ps)
        self.assertIn('Button("Hotovo") { pinFocused = false }', ps)
        self.assertIn("ToolbarItemGroup(placement: .keyboard)", ps)
        self.assertIn("$0.isASCII && $0.isNumber", ps)
        self.assertIn('Label("IP adresa konzole", systemImage: "exclamationmark.triangle")', ps)
        self.assertIn("ps.register(address: host.trimmingCharacters(in: .whitespacesAndNewlines)", ps)

    def test_centered_shared_menu_components(self):
        android = code(TOOLS/"GameLingoVisualKit.kt")
        tv = code(TOOLS/"GameLingoTVUi.kt")
        onboarding = code(TOOLS/"GameLingoFirstRun.kt")
        ios = code(IOS/"GameLingoVisualSystem.swift")
        style = code(IOS/"GameLingoStyle.swift")
        # Check centered label bodies independently of Kotlin whitespace and formatting.
        self.assertRegex(android,
            r'text\s*=\s*title\s+tag\s*=\s*"gamelingo-title"\s+gravity\s*=\s*Gravity.CENTER')
        self.assertRegex(android,
            r'text\s*=\s*detail\s+tag\s*=\s*"gamelingo-detail"\s+gravity\s*=\s*Gravity.CENTER')
        self.assertIn("this.text = text\n        gravity = Gravity.CENTER", tv)
        self.assertIn("val heading = TextView(activity).apply {\n            gravity = Gravity.CENTER", onboarding)
        self.assertIn(".multilineTextAlignment(.center)", ios)
        self.assertIn(".frame(width: 42, alignment: .trailing)", ios)
        self.assertIn(".multilineTextAlignment(.center)", style)

    def test_android_entry_localization_and_first_run_simplification(self):
        import re
        languages = code(TOOLS/"GameLingoLanguages.kt")
        first = code(TOOLS/"GameLingoFirstRun.kt")
        nav = code(TOOLS/"GameLingoNavigation.kt")
        settings = code(TOOLS/"GameLingoSettings.kt")
        tv = code(TOOLS/"GameLingoTVSettings.kt")
        auto = code(TOOLS/"GameLingoAutomaticConfig.kt")
        spec = json.loads(code(ROOT/"shared/mobile-ui.json"))
        catalog = {key: (value, json.loads(code(ROOT/"shared/locales/en.json"))[key])
                   for key, value in json.loads(code(ROOT/"shared/locales/sk.json")).items()}
        self.assertEqual(len(catalog), len(set(catalog)))
        for title in spec["setupSteps"] + spec["settingsSections"] + [tab["title"] for tab in spec["tabs"]]:
            self.assertIn(title, catalog)
        for title in ("Jazyk aplikace", "Jazyk hry", "Jazyk překladu", "Standardní", "Automatický", "Nastavit později", "Pokročilé nastavení"):
            self.assertIn(title, catalog)
        self.assertIn('?: "en"', languages)
        self.assertIn('GameLingoLanguages.ui(activity, destination.title)', nav)
        self.assertEqual(first.count('tr("Spárovat TV")'), 1)
        self.assertIn('2 -> consoleRegistered() && televisionPaired()', first)
        self.assertIn('visibility = android.view.View.GONE', settings)
        self.assertIn('parent = advanced', settings)
        self.assertEqual(len(re.findall(r'^        tile\(', tv, re.M)), 9)
        tv_ui = code(TOOLS/"GameLingoTVUi.kt")
        self.assertIn('val back=action(a,GameLingoLanguages.ui(a,"Zpět")){dialog.dismiss()}', tv_ui)
        self.assertIn('val back = GameLingoTVUi.action(a, GameLingoLanguages.ui(a, "Zpět")) { dialog.dismiss() }', tv)
        self.assertIn('getBoolean("enabled",false)', auto)
        self.assertNotIn('if(i==1) showZones(a)', auto)

    def test_onboarding_language_choices_survive_interruption(self):
        setup = code(IOS/"GameLingoSetupView.swift")
        settings = code(IOS/"SettingsHomeView.swift")
        mobile = code(TOOLS/"GameLingoFirstRun.kt")
        languages = code(TOOLS/"GameLingoLanguages.kt")
        tv = code(TOOLS/"GameLingoTVUi.kt")
        self.assertIn(".interactiveDismissDisabled(!devices.completedSetup)", setup)
        self.assertIn("guard !initializedChoices else { return }", setup)
        self.assertIn("Text(verbatim: language.title).tag(language)", setup)
        self.assertIn("Text(verbatim: language.title).tag(language)", settings)
        for key in ("appLanguage", "gameLanguage", "targetLanguage"):
            self.assertIn('forKey: "gamelingo.' + key + '"', setup)
        self.assertIn("GameLingoLanguages.persistEffectiveChoices(activity)", mobile)
        self.assertIn('.putString("game", gameCode).putString("target", targetCode)', languages)
        welcome = tv.split("fun showWelcome(", 1)[1].split("fun showSettings(", 1)[0]
        self.assertIn('putBoolean("pending", true)', welcome)
        self.assertIn("dialog.setCancelable(false)", welcome)
        self.assertLess(welcome.index("GameLingoLanguages.persistEffectiveChoices(a)"),
                        welcome.index('putBoolean("pending", false)'))
        self.assertIn("GameLingoTVUi.needsWelcome(this@MainActivity, nast.jazyk)", TV_HOME)

    def test_first_run_and_device_library(self):
        home=code(IOS/"GameLingoHome.swift")
        setup=code(IOS/"GameLingoSetupView.swift")
        devices=code(IOS/"GameLingoDevices.swift")
        panel=code(IOS/"GameLingoDevicesPanel.swift")
        for label in ('GameLingoSetupView', 'GameLingoDevicesPanel',
                      'openSelectedConsole', 'startCurrentSource'):
            self.assertIn(label,home)
        contract=code(ROOT/"shared/mobile-ui.json")
        for label in ('Jazyky a překlad', 'Vyber zařízení'):
            self.assertIn(label,contract)
        for label in ('PlayStation', 'Xbox', 'Spárovat TV'):
            self.assertIn(label,setup)
        self.assertIn("GameLingoUIContract.setupSteps[step]", setup)
        for label in ('addXbox', 'refreshPlayStation', 'removeConsole',
                      'removeTelevision', 'preferredConsoleID',
                      'preferredTelevisionID'):
            self.assertIn(label,devices+panel)

    def test_first_run_hides_empty_saved_device_cards(self):
        setup = code(IOS/"GameLingoSetupView.swift")
        consoles = setup.split("private var consoleStep:", 1)[1].split("private var languageStep:", 1)[0]
        self.assertIn("if !devices.consoles.isEmpty {", consoles)
        self.assertLess(consoles.index("if !devices.consoles.isEmpty"), consoles.index('GLHeader(title: "Moje konzole"'))
        self.assertNotIn('Text("Zatím žádná")', consoles)
        output = setup.split("private var outputStep:", 1)[1].split("private var readyStep:", 1)[0]
        self.assertIn("if let television = devices.chosenTelevision", output)
        self.assertIn("Text(verbatim: television.name)", output)
        self.assertNotIn('GLInterfaceText.localized("Vyber nebo přidej TV")', output)
        self.assertIn("} else {\n                    pairTVButton", output)
        self.assertIn('GLPrimaryButton(title: "Spárovat TV"', output)
        self.assertIn("showTV = true", output)

    def test_single_xbox_picker_and_no_legacy_ios_dashboard(self):
        home=code(IOS/"GameLingoHome.swift")
        setup=code(IOS/"GameLingoSetupView.swift")
        device_ui=code(IOS/"GameLingoXboxScreen.swift")
        model=code(IOS/"GameLingoIOSApp.swift")
        for entry in (home, setup):
            self.assertIn('GameLingoXboxScreen(devices: devices, auth: model.xbox)', entry)
            self.assertNotIn("XboxRemotePlayView", entry)
        self.assertIn("devices.addXbox(console)", device_ui)
        self.assertIn("devices.preferredConsoleID", device_ui)
        self.assertIn("XboxAccountView(auth: auth)", device_ui)
        self.assertNotIn("struct ContentView: View", model)
        self.assertNotIn("struct XboxRemotePlayView: View", model)
        self.assertNotIn("private struct PlayCaptionSection", model)
        settings=code(IOS/"SettingsHomeView.swift")
        self.assertNotIn("PlayCaptionSettingsView",settings+home)
        self.assertIn("GameLingoSettingsView",settings+home)
        self.assertIn("struct XboxAccountView: View", model)
        self.assertNotIn("struct TVSelectionView: View", model)

    def test_live_session_cannot_silently_change_selected_console(self):
        panel=code(IOS/"GameLingoDevicesPanel.swift")
        home=code(IOS/"GameLingoHome.swift")
        self.assertIn('if !model.isRunning { devices.selectConsole(console.id); cameraSource = false }', panel)
        self.assertIn('guard !model.isRunning else { pendingRemove = nil; return }', panel)
        self.assertIn('.disabled(model.isRunning)', panel)
        self.assertIn('"Nastaveno"', home)
        self.assertIn('"Snímání aktivní"', home)

    def test_one_tv_setup_persists_selected_receiver_for_translation(self):
        home=code(IOS/"GameLingoHome.swift")
        setup=code(IOS/"GameLingoSetupView.swift")
        shared=code(IOS/"GameLingoTVSetupScreen.swift")
        for entry in (home, setup):
            self.assertIn("GameLingoTVSetupScreen(devices: devices, tv: model.tv)",entry)
        self.assertIn("GameLingoTVPairingPanel(tv: tv, isRunning: model.isRunning)",shared)
        self.assertIn("tv.pairReceiver()",shared)
        self.assertIn("tv.forgetReceiver()",shared)
        self.assertIn("devices.addTelevision(",shared)
        self.assertIn('devices.selectTelevision("tv:" + address.lowercased())',shared)
        self.assertIn("devices.subtitleOutput = .googleTV",shared)
        self.assertIn("devices.prepareTV(tv)",shared)
        self.assertIn("tv.receiverPaired",shared)
        self.assertIn("tv.receiverConnected",shared)
        self.assertIn("Uložení televizoru neznamená úspěšné spárování",shared)
        self.assertNotIn('TVSelectionView(tv: model.tv)',home)
        self.assertNotIn('TVSelectionView(tv: model.tv)',setup)

    def test_playstation_terminal_session_and_delayed_callbacks_are_guarded(self):
        core = code(IOS/"PlayStation/RemotePlaySession.swift")
        ps = code(IOS/"PlayStation/GameLingoPlayStation.swift")
        wire = code(TOOLS/"wire_android_devices.py")
        self.assertIn("guard !isStopped else { return }", core)
        self.assertIn("if case .ended = state { return }", core)
        self.assertIn("case .loginPINRequired = state", core)
        self.assertIn("tp_play_session_set_login_pin(session, $0) == 0", core)
        self.assertIn(".receive(on: DispatchQueue.main)", ps)
        self.assertIn("if session.submitLoginPIN(pin)", ps)
        self.assertIn("self.onEnded = nil", ps)
        self.assertIn("val connectedSession = session ?: return", wire)
        self.assertGreaterEqual(wire.count("session === connectedSession && connectedGeneration == relaceCteni.get() && bezi"), 2)

    def test_actual_playstation_not_placeholder(self):
        ps=code(IOS/"PlayStation/GameLingoPlayStation.swift")
        core=code(IOS/"PlayStation/RemotePlaySession.swift")
        model=code(IOS/"GameLingoIOSApp.swift")
        native=code(IOS/"PlayStation/TPPlayCore.c")
        for label in ('RemotePlaySession(', 'onDecodedFrame:', 'tp_play_session_create'):
            self.assertIn(label,ps+core+native)
        self.assertIn('func start(_ console: RegisteredConsole)',model)
        self.assertIn('func start(_ console: XboxConsole)',model)
        self.assertIn('private func processFrame(',model)
        self.assertIn('playStation.start(console:',model)
        self.assertIn('onEnded:',model)
        self.assertIn('needsLoginPIN',ps)
        self.assertIn('submitLoginPIN(',ps)

    def test_live_connection_state_is_backed_by_real_frames(self):
        model=code(IOS/"GameLingoIOSApp.swift")
        home=code(IOS/"GameLingoHome.swift")
        self.assertIn("model.isRunning && model.hasFreshFrame",home)
        self.assertIn('model.hasFreshFrame ? GLInterfaceText.localized("Snímání aktivní") : GLInterfaceText.localized("Připojuji…")',home)
        xbox=model.split("func start(_ console: XboxConsole)",1)[1]
        xbox=xbox.split("private func processFrame",1)[0]
        self.assertIn("frameCount = 0",xbox)
        self.assertIn("guard self.sessionRevision == currentSession else { return }",xbox)
        self.assertIn("stop()\n                self.status = failure",xbox)
        ps=model.split("func start(_ console: RegisteredConsole)",1)[1]
        self.assertIn("frameCount = 0",ps)

    def test_async_ocr_tasks_cannot_leak_between_remote_play_sessions(self):
        model=code(IOS/"GameLingoIOSApp.swift")
        options=model.split("guard let englishChoices = await",1)[1]
        options=options.split("self.lastTranslatedChoiceItems = translated",1)[0]
        self.assertIn("self.sessionRevision == currentSession",options)
        self.assertIn("defer {\n            if self.sessionRevision == currentSession",model)
        self.assertIn("self.processingChoices = false",model)
        self.assertIn("if self.sessionRevision == currentSession",model)
        stopped=model.split("func stop() {",1)[1]
        self.assertIn("processingChoices = false",stopped)
        self.assertIn("processingOCR = false",stopped)

    def test_four_regions_and_output_selection(self):
        model=code(IOS/"GameLingoIOSApp.swift")
        edit=code(IOS/"SubtitleSettingsView.swift")
        for name in ('manualOCRBox','choicesArea','choicesOutputArea',
                     'outputFont','outputWidth','choicesOutputFont'):
            self.assertIn(name,model)
        for color in ('Modrá','Zelená','Žlutá','Oranžová'):
            self.assertIn(color,edit)
        self.assertIn('subtitleOutput == .phone',model)
        self.assertIn('model.lastChoices',code(IOS/"GameLingoHome.swift"))

    def test_subtitles_go_only_to_selected_output_and_television(self):
        model=code(IOS/"GameLingoIOSApp.swift")
        home=code(IOS/"GameLingoHome.swift")
        relocation=model.split("func relocateActiveChoices() -> Bool", 1)[1]
        relocation=relocation.split("func stop()", 1)[0]
        self.assertIn("verifiedTelevisionOutput", relocation)
        self.assertIn("let selected = devices.chosenTelevision", model)
        self.assertIn("tv.receiverPaired && tv.receiverConnected", model)
        self.assertIn("selected.ipAddress", model)
        self.assertIn("devices.prepareTV(tv)", relocation)
        self.assertIn("tv.sendChoices(", relocation)
        self.assertIn(".onChange(of: devices.preferredTelevisionID)", home)
        self.assertIn(".onChange(of: devices.subtitleOutput)", home)
        self.assertIn("selectedTV.ipAddress", home)
        self.assertIn("previous == .googleTV && output == .phone", home)
        self.assertIn("model.tv.clearOverlays(at: previousIP)",home)
        tv=code(IOS/"GameLingoTVReceiver.swift")
        self.assertIn("clearOverlays(at: oldValue)",tv)
        self.assertIn("func clearOverlays(at address: String)",tv)
        self.assertIn("forceDatagram: true",tv)
        clear=tv.split("func clearOverlays(at address: String)",1)[1]
        clear=clear.split("func sendSubtitle(",1)[0]
        self.assertIn("repeatTask?.cancel()",clear)
        self.assertIn("repeatTask = nil",clear)
        self.assertIn('let choices = Data("PCV1',tv)
        self.assertIn('let dialogue = Data([',tv)
        self.assertIn("devices.prepareTV(model.tv)", home)
        self.assertIn('GameLingo iOS \\(version)', model)

    def test_both_translation_lanes_require_verified_tv_receiver(self):
        model=code(IOS/"GameLingoIOSApp.swift")
        self.assertIn("private var verifiedTelevisionOutput: Bool",model)
        self.assertIn("tv.receiverPaired && tv.receiverConnected",model)
        self.assertRegex(model, r"if self\.verifiedTelevisionOutput\s*\{\s*self\.tv\.sendChoices\(")
        self.assertRegex(model, r"if self\.verifiedTelevisionOutput\s*\{\s*self\.tv\.sendSubtitle\(")

    def test_android_and_google_tv_supported(self):
        manager=code(TOOLS/"GameLingoDeviceCenter.kt")
        psstore=code(TOOLS/"GameLingoPlayStationConsoles.kt")
        patches=code(TOOLS/"wire_android_devices.py")
        self.assertIn('onPlayStation',manager)
        self.assertIn('onXbox',manager)
        self.assertIn('onTV',manager)
        first_run=code(TOOLS/"GameLingoFirstRun.kt")
        self.assertIn('GameLingoFirstRun.show', MOBILE_HOME)
        for step in ('Nastavit později', 'connectPlayStation()', 'GameLingoQRScanner.scan(activity)',
                     'GameLingoUIContract.setupSteps[step]'):
            self.assertIn(step,first_run)
        self.assertIn('Vyber zařízení',code(ROOT/"shared/mobile-ui.json"))
        self.assertIn('AES/GCM/NoPadding',psstore)
        for screen in (MOBILE_HOME, TV_HOME):
            self.assertIn('renderXboxRows()',screen)
            self.assertIn('xboxListGeneration',screen)
            self.assertIn('XboxUcet.ulozKonzoli(this, x.id, x.jmeno)',screen)
            self.assertIn('if (predvybrany >= 0)',screen)
            self.assertIn('zvolXbox(nalezene[predvybrany])',screen)
        self.assertIn('tv_variant(upstream)',patches)
        self.assertIn('Překlad z telefonu',TV_HOME)
        self.assertIn('IPhoneTVPairing',TV_HOME)

    def test_onboarding_completion_and_removed_device_regressions(self):
        setup=code(IOS/"GameLingoSetupView.swift")
        devices=code(IOS/"GameLingoDevices.swift")
        ps_setup=code(IOS/"PlayStation/GameLingoPlayStationSetup.swift")
        android=code(TOOLS/"GameLingoFirstRun.kt")
        for name in ("televisionPaired", "canFinish", "finishSetup()",
                     "Nastavit později", "model.playStation.registrations.$consoles"):
            self.assertIn(name,setup)
        self.assertIn("guard !hiddenConsoleIDs.contains(id)",devices)
        self.assertIn("hiddenConsoleIDs.remove(id)",devices)
        self.assertIn("placeholderID",devices)
        self.assertIn('defaults.removeObject(forKey: "tvIP")',devices)
        self.assertIn("addRegisteredPlayStation(console)",ps_setup)
        self.assertIn("Nastavit později",android)
        self.assertIn("Uložené zařízení neznamená aktivní Remote Play",android)
        self.assertIn("Theme_Material_NoActionBar_Fullscreen",android)
        self.assertIn("ViewGroup.LayoutParams.MATCH_PARENT",android)

    def test_mobile_parity_does_not_fabricate_connected_state(self):
        first_run=code(TOOLS/"GameLingoFirstRun.kt")
        ios_setup=code(IOS/"GameLingoSetupView.swift")
        self.assertIn("2 -> consoleRegistered() && televisionPaired()", first_run)
        self.assertIn("GameLingoTVPairing.paired(activity, selected.ip)",first_run)
        self.assertIn("isEnabled = canContinue", first_run)
        self.assertIn("disabled: !canFinish", ios_setup)
        self.assertIn("Konzole je nastavená · připojení neověřeno", MOBILE_HOME)
        self.assertIn("Uložené zařízení samo o sobě nepotvrzuje živé spojení.", MOBILE_HOME)
        self.assertIn("RemotePlayService.prehledSpojeni().uroven == UrovenSpojeni.OK", MOBILE_HOME)
        self.assertIn("liveImage && tvStore.pouzeTelefon", MOBILE_HOME)
        self.assertIn("Uložený televizor nepotvrzuje živé přijetí titulků.", MOBILE_HOME)

    def test_five_destinations_native_android_navigation(self):
        nav=code(TOOLS/"GameLingoNavigation.kt")
        wiring=code(TOOLS/"wire_android_devices.py")
        about=code(TOOLS/"GameLingoAbout.kt")
        contract=json.loads(code(ROOT/"shared/mobile-ui.json"))
        self.assertEqual([t["title"] for t in contract["tabs"]],
            ["Domů", "Obrazovka", "Zařízení", "Nastavení", "O aplikaci"])
        self.assertIn("GameLingoUIContract.tabs",nav)
        self.assertIn("GameLingoUIContract.tabs[rawValue]",code(IOS/"GameLingoHome.swift"))
        self.assertIn("onSettings: () -> Unit",nav)
        self.assertIn("GameLingoNavigation.create(",MOBILE_HOME)
        self.assertIn('onDevices = { openDevices() }',MOBILE_HOME)
        self.assertIn('onSettings = { openTab(3) }',MOBILE_HOME)
        self.assertIn('pageHost.removeAllViews()',MOBILE_HOME)
        self.assertIn('GameLingoDeviceCenter.content(this,',MOBILE_HOME)
        self.assertIn('GameLingoSettings.content(this, nast,',MOBILE_HOME)
        self.assertIn('fun openDevices() {',MOBILE_HOME)
        self.assertIn('GameLingoVisualKit.brandHeader(this)',MOBILE_HOME)
        self.assertIn('onAbout = { openTab(4) }',MOBILE_HOME)
        self.assertIn('GameLingoNavigation.kt',wiring)
        self.assertIn('GameLingoAbout.kt',wiring)
        self.assertIn("AGPL-3.0",about)

    def test_shared_mobile_contract_and_real_screens(self):
        spec=json.loads(code(ROOT/"shared/mobile-ui.json"))
        self.assertEqual(spec["setupSteps"], ["Vítej v GameLingo", "Jazyky a překlad", "Vyber zařízení"])
        self.assertEqual(len(spec["settingsSections"]), 4)
        self.assertEqual(spec["settingsSections"][-1], "OBECNÉ")
        self.assertIn("GameLingoUIContract.setupSteps[step]",
                      code(TOOLS/"GameLingoFirstRun.kt"))
        self.assertIn("GameLingoUIContract.settingsSections[3]",
                      code(TOOLS/"GameLingoSettings.kt"))
        self.assertIn("GameLingoUIContract.settingsSections[3]",
                      code(IOS/"SettingsHomeView.swift"))
        self.assertIn("GameLingoUIContract.kt",code(TOOLS/"wire_android_devices.py"))
        self.assertIn("GameLingoDiagnostics.kt",code(TOOLS/"redesign_gamelingo.py"))
        appearance=code(TOOLS/"GameLingoSubtitleAppearance.kt")
        self.assertIn("tvPismo",appearance)
        self.assertIn("tvSirka",appearance)
        self.assertIn("Propojeni.Vysilac.nastavRozvrh",appearance)
        self.assertIn("GameLingoSettingsPlatform.showSubtitleAppearance(activity)",
                      code(TOOLS/"GameLingoSettings.kt"))
        self.assertIn("GameLingoSubtitleAppearance.show(activity)",
                      code(TOOLS/"android-resources/mobile/GameLingoSettingsPlatform.kt"))
        subprocess.run([sys.executable, str(TOOLS/"sync_mobile_ui.py"),
                        "--check"], cwd=ROOT, check=True, capture_output=True)

    def test_real_android_mobile_settings_are_wired_not_decorative(self):
        redesign=code(TOOLS/"redesign_gamelingo.py")
        settings=code(TOOLS/"GameLingoSettings.kt")
        nav=code(TOOLS/"GameLingoNavigation.kt")
        ocr=code(TOOLS/"GameLingoOCRConfig.kt")
        ocrScreen=code(TOOLS/"GameLingoOCRSettings.kt")
        phone=code(TOOLS/"GameLingoPhoneSubtitleStyle.kt")
        subtitle=code(TOOLS/"GameLingoSubtitleAppearance.kt")
        self.assertIn("pageHost.removeAllViews()",MOBILE_HOME)
        self.assertIn("GameLingoRegions.content(this,",MOBILE_HOME)
        self.assertIn("GameLingoDeviceCenter.content(this,",MOBILE_HOME)
        self.assertIn("GameLingoSettings.content(this, nast,",MOBILE_HOME)
        self.assertIn("GameLingoAbout.content(this)",MOBILE_HOME)
        self.assertIn("initialIndex = selectedMobileTab",MOBILE_HOME)
        self.assertIn("activeIndex = index",nav)
        self.assertIn("refresh()",nav)
        self.assertIn("mobileBottomNavigation?.select(selectedMobileTab)",MOBILE_HOME)
        self.assertIn('if (telefon && obrazovka == "hlavni" && selectedMobileTab != 0)',MOBILE_HOME)
        self.assertIn("fun select(index: Int)",nav)
        self.assertIn(".accessibilityAddTraits(tab == option ? .isSelected : [])",code(IOS/"GameLingoHome.swift"))
        self.assertIn(".id(tab)",code(IOS/"GameLingoHome.swift"))
        self.assertIn("GameLingoOCRSettings.show(activity, ::openModeAreas)",settings)
        self.assertIn("GameLingoOCRConfig.intervalMs()",redesign)
        self.assertIn("GameLingoOCRConfig.filterMenuText",redesign)
        self.assertIn("GameLingoPhoneSubtitleStyle.apply", MOBILE_CAPTIONS)
        self.assertIn("fun setFilterMenu(",ocr)
        self.assertIn("fun setExpandSearch(",ocr)
        self.assertIn("fun setMode(",ocr)
        self.assertIn("OblastTitulku.uloz(activity)",ocrScreen)
        self.assertIn("setBackground(c: Context",phone)
        self.assertIn('listOf("white", "yellow", "cyan", "green", "purple")',phone)
        self.assertIn('listOf("none", "dark", "translucent")',phone)
        self.assertIn("GameLingoPhoneSubtitleStyle.setColor(activity, choice)",subtitle)
        self.assertIn("GameLingoPhoneSubtitleStyle.setBackground(activity, choice)",subtitle)
        self.assertIn("forTelevision = true",subtitle)

    def test_tv_iphone_pairing_retries_are_identical_and_safe(self):
        receiver=code(TOOLS/"IPhoneTVPairing.kt")
        patch=code(TOOLS/"patch_tv_iphone.py")
        ios=code(IOS/"GameLingoTVReceiver.swift")
        # Both clients must use one exact protocol, not two superficially
        # similar PIN screens that cannot communicate.
        self.assertIn("PCPAIR1\\tPAIR2",ios)
        self.assertIn("PCPAIR1\\\\tOK2",patch)
        self.assertIn("IPhoneTVPairing.confirmProof(c, id, casti[3], nonce, casti[5]",patch)
        self.assertIn('"PAIR" -> continue',patch)
        self.assertNotIn("PCPAIR1\\tPAIR\\t",ios)
        self.assertIn("lastSuccessPhoneId",receiver)
        self.assertIn('pairMac(saved, "OK2\\t$context")',receiver)
        self.assertNotIn("lastSuccessToken",receiver)
        self.assertIn("REPLY_RETRY_WINDOW_MS = 15_000L",receiver)
        self.assertIn("sameProof(it, proof)",receiver)
        self.assertIn("ByteArray(16).also(random::nextBytes)",receiver)
        self.assertIn('pairMac(pairingCode, "KEY2\\t$context")',receiver)
        mobile = code(TOOLS/"GameLingoTVPairing.kt")
        self.assertIn('sign(pin, "KEY2\\t$context")',mobile)
        self.assertIn("PCPAIR1\\tPAIR2",mobile)
        self.assertNotIn("PCPAIR1\\tPAIR\\t",mobile)
        self.assertIn("MessageDigest.isEqual",mobile)
        self.assertNotIn("IPhoneTVPairing.confirm(", code(TOOLS/"IPhoneTVPairingKeystoreTest.kt"))
        self.assertIn("self.pairingRetryTask = Task",ios)
        self.assertIn("self.pairingRetryTask?.cancel()",ios)
        self.assertIn("for _ in 0..<3",ios)
        self.assertIn("let request = Data(",ios)
        self.assertIn("var shownCode: String? = IPhoneTVPairing.startCode()",TV_HOME)
        self.assertIn("PrijemService.statistikaPrijmu()",TV_HOME)

    def test_permission_policy_is_enforced_for_both_apks_and_ipa(self):
        policy = code(TOOLS/"permission_policy.py")
        workflow = code(ROOT/".github/workflows/audit-0.5-ci.yml")
        for marker in ("RECORD_AUDIO", "MANAGE_EXTERNAL_STORAGE", "PACKAGE_USAGE_STATS",
                       "RECEIVE_BOOT_COMPLETED", "hasUsageAccess(context)", "allowBackup"):
            self.assertIn(marker, policy)
        for variant in ("mobile", "tv"):
            import xml.etree.ElementTree as ET
            manifest = ET.parse(ROOT/"android"/variant/"app/src/main/AndroidManifest.xml")
            android = "{http://schemas.android.com/apk/res/android}"
            tools = "{http://schemas.android.com/tools}"
            self.assertEqual(manifest.find("application").get(android + "allowBackup"), "false")
            mic = [e.get(tools + "node") for e in manifest.findall("uses-permission")
                   if e.get(android + "name") == "android.permission.RECORD_AUDIO"]
            self.assertEqual(mic, ["remove"])
            self.assertIn(f'permission_policy.py {variant} --verify "$APK"', workflow)
        self.assertIn("permission_policy.py ios --verify", workflow)

    def test_pairing_key_storage_and_cancelled_dialog_fail_closed(self):
        for android in (code(TOOLS/"GameLingoTVPairing.kt"),
                        code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoTVPairing.kt")):
            self.assertIn("@Synchronized private fun key(create: Boolean)", android)
            self.assertIn("Cipher.DECRYPT_MODE, key(false)", android)
            self.assertIn("require(data.size == 12 + 64 + 16)", android)
            self.assertIn("profile.platforma.jenZobrazovac", android)
            self.assertNotIn("profile.platform.jenZobrazovac", android)
            show = android.split("fun show(activity: Activity, tv: TvProfil", 1)[1]
            self.assertLess(show.index("!dialog.isShowing) return@post"), show.index('putString("tv_" + hashIp(tv.ip), encrypted).commit()'))
            self.assertLess(show.index("token(activity, tv.ip) != previous"), show.index('putString("tv_" + hashIp(tv.ip), encrypted).commit()'))
            self.assertNotIn("err.message", show)
        ios = code(IOS/"GameLingoTVReceiver.swift")
        self.assertIn("token.utf8.count == 64", ios)
        self.assertIn("valid(token) else { return nil }", ios)
        self.assertIn("guard valid(token), !ip.isEmpty else { return false }", ios)

    def test_console_auth_security_contract(self):
        store = code(TOOLS/"GameLingoCredentialStore.kt")
        patch = code(TOOLS/"console_credential_security.py")
        self.assertIn('KeyStore.getInstance("AndroidKeyStore")', store)
        self.assertIn('Cipher.getInstance("AES/GCM/NoPadding")', store)
        self.assertIn("cipher.updateAAD", store)
        self.assertIn("key(false)", store)
        self.assertIn("install_console_security(folder)", code(TOOLS/"wire_android_devices.py"))
        self.assertIn("instanceFollowRedirects = false", patch)
        self.assertIn("regist_key", patch)
        self.assertIn("rp_key", patch)
        for name in ("GameLingoPSNLookup.swift", "PSNAccountIDResolver.swift"):
            source = code(IOS/"PlayStation"/name)
            self.assertIn("GLPSNRequestPolicy.code(from:", source)
            self.assertIn("GLPSNTransport.session.data(for:", source)
            self.assertNotIn("URLSession.shared.data(for:", source)
        policy = code(IOS/"PlayStation"/"GLPSNRequestPolicy.swift")
        self.assertIn("completionHandler(nil)", policy)
        self.assertIn("codes.count == 1", policy)
        self.assertIn("accountGeneration", code(IOS/"XboxAuthorization.swift"))

    def test_p0_1_no_unsigned_caption_fallback(self):
        ios = code(IOS/"GameLingoTVReceiver.swift")
        android = code(TOOLS/"GameLingoTVPairing.kt")
        wire = code(TOOLS/"wire_android_devices.py")
        receiver = code(TOOLS/"patch_tv_iphone.py")
        tv = code(TOOLS/"GameLingoTVUi.kt")
        self.assertNotIn("sendDatagram(payload, to: target", ios)
        self.assertNotIn("sendDatagram(bytes, to: target", ios)
        self.assertIn("sendSignedSubtitle(Data(packet.utf8)", ios)
        self.assertIn('getBoolean("legacy_unsigned_receiver", false)', android)
        self.assertIn("fun signedPacket(", android)
        self.assertEqual(wire.count("GameLingoTVPairing.sendSigned("), 4)
        self.assertEqual(wire.count("GameLingoTVPairing.signedPacket(ip, data)"), 2)
        self.assertIn("GameLingoTVPairing.initialize(this)", wire)
        self.assertIn("!authenticatedGameData && !GameLingoTVPairing.legacyEnabled(c)", receiver)
        self.assertIn('p.setData(decoded.toByteArray(Charsets.UTF_8))', receiver)
        self.assertIn('listOf("PCT1", "PCV1", "PCO1", "PCQ1", "PCS1", "PCZ1", "PCZ2")', receiver)
        self.assertIn('casti.firstOrNull() == "PCS1" && casti.getOrNull(1) in listOf("ZADOST", "KOD")', receiver)
        self.assertIn("GameLingoTVPairing.setLegacyEnabled(a, it)", tv)

    def test_p0_2_replay_guard_and_signed_pong(self):
        ios = code(IOS/"GameLingoTVReceiver.swift")
        android = code(TOOLS/"GameLingoTVPairing.kt")
        receiver = code(TOOLS/"IPhoneTVPairing.kt")
        patch = code(TOOLS/"patch_tv_iphone.py")
        self.assertIn("lastWireSequence = max(lastWireSequence + 1, now * 1000)", ios)
        self.assertIn("lastWireSequence = maxOf(lastWireSequence + 1, now * 1000L)", android)
        self.assertIn('private const val FRESHNESS_MS = 120_000L', receiver)
        self.assertIn("timestamp < now - FRESHNESS_MS || timestamp > now + FRESHNESS_MS", receiver)
        self.assertIn('val slot = sequenceSlot(phoneId, lane)', receiver)
        self.assertIn("sequence <= p.getLong(slot, 0L)", receiver)
        self.assertIn("if (!p.edit().putLong(slot, sequence).commit()) return false", receiver)
        self.assertEqual(patch.count("IPhoneTVPairing.verifyFresh(c, id,"), 2)
        self.assertIn("IPhoneTVPairing.openFreshText(c, id, encoded", patch)
        self.assertIn("textLane(decoded)", receiver)
        self.assertIn("fields[2] == self.pendingPingNonce", ios)
        self.assertIn("self.pendingPingNonce = nil", ios)
        self.assertIn("IPhoneTVPairing.pongSignature(c, id, nonce)", patch)
        self.assertIn("MessageDigest.isEqual(", android)

    def test_tv_text2_is_encrypted_and_no_automatic_plaintext_fallback(self):
        ios = code(IOS/"GameLingoTVReceiver.swift")
        android = code(TOOLS/"GameLingoTVPairing.kt")
        receiver = code(TOOLS/"IPhoneTVPairing.kt")
        patch = code(TOOLS/"patch_tv_iphone.py")
        self.assertIn("GLWireCrypto.seal(secret: token", ios)
        self.assertIn("GameLingoWireCrypto.seal(secret, clientId, payload)", android)
        self.assertIn("GameLingoWireCrypto.open(secret, phoneId, encoded)", receiver)
        self.assertIn('"TEXT" -> continue', patch)
        self.assertIn('"TEXT2" -> {', patch)
        for sender in (ios, android, patch):
            self.assertIn("PCZ2E", sender)
        self.assertIn("persistAuthenticatedSequence(ctx, phoneId, time,", receiver)
        encrypted = receiver.split("internal fun openFreshText", 1)[1].split("fun verifyFresh", 1)[0]
        self.assertEqual(encrypted.count("loadSecret(ctx, phoneId)"), 1)
        self.assertEqual(encrypted.count("verifySecret(secret,"), 1)
        self.assertLess(encrypted.index("verifySecret(secret,"), encrypted.index("GameLingoWireCrypto.open"))
        self.assertLess(encrypted.index("GameLingoWireCrypto.open"), encrypted.index("persistAuthenticatedSequence"))
        self.assertIn("GameLingoWireCrypto.kt", code(TOOLS/"wire_android_devices.py"))

    def test_p0_3_receiver_key_is_encrypted_and_fresh(self):
        receiver = code(TOOLS/"IPhoneTVPairing.kt")
        patch = code(TOOLS/"patch_tv_iphone.py")
        wire = code(TOOLS/"wire_android_devices.py")
        device_tests = code(TOOLS/"IPhoneTVPairingKeystoreTest.kt")
        self.assertIn('KeyStore.getInstance("AndroidKeyStore")', receiver)
        self.assertIn('Cipher.getInstance("AES/GCM/NoPadding")', receiver)
        self.assertIn("cipher.updateAAD(aad(phoneId))", receiver)
        self.assertIn("wrappingKey(false)", receiver)
        self.assertIn('"gamelingo_tv_pairing_v2"', receiver)
        self.assertIn('"cz.caseycz.gamelingo.tv.pairing.v2"', receiver)
        self.assertNotIn("playcaption_iphone_receiver", receiver)
        self.assertNotIn("migrateLegacy", receiver)
        sender = code(TOOLS/"GameLingoTVPairing.kt")
        self.assertIn('"gamelingo_tv_sender_v2"', sender)
        self.assertIn('"cz.caseycz.gamelingo.tv.sender.v2"', sender)
        ios = code(IOS/"GameLingoTVReceiver.swift")
        self.assertIn('"cz.caseycz.gamelingo.tvpairing.v2"', ios)
        self.assertNotIn("cz.caseycz.playcaption.tvpairing", ios)
        self.assertIn("SecItemUpdate(query as CFDictionary", ios)
        self.assertIn("putString(tokenSlot(phoneId), encrypted)", receiver)
        self.assertNotIn('putString("token", token)', receiver)
        self.assertIn("storageWriteFailed", receiver)
        self.assertIn("IPhoneTVPairing.initialize(c)", patch)
        self.assertIn("IPhoneTVPairing.initialize(this)", TV_HOME)
        self.assertIn("legacyRecordsNeverAuthorizeNewReceiver", device_tests)
        self.assertIn("tamperedCiphertextCannotFallBack", device_tests)
        self.assertIn("pairRetryAndClearUseEncryptedStorage", device_tests)

    def test_p0_4_independent_phone_records_and_source_isolation(self):
        receiver = code(TOOLS/"IPhoneTVPairing.kt")
        patch = code(TOOLS/"patch_tv_iphone.py")
        device_tests = code(TOOLS/"IPhoneTVPairingKeystoreTest.kt")
        self.assertIn('putStringSet(PHONE_IDS, ids(ctx) + phoneId)', receiver)
        self.assertIn('putStringSet(PHONE_IDS, known - phoneId)', receiver)
        self.assertIn('sequenceSlot(phoneId, lane)', receiver)
        self.assertIn('private const val SOURCE_LEASE_MS = 5000L', receiver)
        self.assertIn('IPhoneTVPairing.claimGameData(id, IPhoneTVPairing.extendsSourceLease(inner))', patch)
        self.assertIn('resetSourceIfChanged()', patch)
        self.assertIn('pribeh = newStoryReceiver()', patch)
        self.assertIn('IPhoneTVPairing.unpair(this, phone.id)', TV_HOME)
        self.assertNotIn('IPhoneTVPairing.clear(this)', TV_HOME)
        self.assertIn('twoPhonesKeepIndependentKeysReplayAndRevocation', device_tests)

    def test_p0_4_idle_packets_cannot_hold_overlay_source(self):
        receiver = code(TOOLS/"IPhoneTVPairing.kt")
        wire = code(TOOLS/"wire_android_devices.py")
        device_tests = code(TOOLS/"IPhoneTVPairingKeystoreTest.kt")
        self.assertIn("if (!extendsLease) return@synchronized", receiver)
        self.assertIn("fun stopGameData()", wire)
        self.assertIn("if (telefon) Propojeni.Vysilac.stopGameData()", wire)
        self.assertIn("live || now < upravaDo", wire)
        self.assertIn("live || now < volbyUpravaDo", wire)
        self.assertIn("emptyPacketsAndReadinessDoNotClaimSource", device_tests)
        patch = code(TOOLS/"patch_tv_iphone.py")
        self.assertIn("fun permitsStoryReadiness(phoneId: String)", receiver)
        self.assertIn("IPhoneTVPairing.permitsStoryReadiness(id)", patch)
        self.assertIn("assertEquals(revision, IPhoneTVPairing.overlayRevision())", device_tests)

    def test_p0_5_real_android_ps4_target_and_hdmi_story_contract(self):
        wire = code(TOOLS/"wire_android_devices.py")
        store = code(TOOLS/"GameLingoPlayStationConsoles.kt")
        patch = code(TOOLS/"patch_tv_iphone.py")
        verify = code(TOOLS/"verify_gamelingo.py")
        self.assertIn("Target.PS4_10", MOBILE_HOME)
        self.assertIn("Target.PS4_10", TV_HOME)
        self.assertIn("udaje.consoleTarget = udalost.host.target", wire)
        self.assertIn("ConnectInfo(ps5 = udaje.isPS5", wire)
        self.assertIn("val hevc = udaje.isPS5", wire)
        self.assertIn("it.ip == ip && it.typ == udaje.consoleType", wire)
        self.assertIn('put("target", current.consoleTarget.value)', store)
        self.assertIn("active.consoleTarget = Target.values()", store)
        self.assertIn("udaje.consoleTarget = udalost.host.target", wire)
        self.assertIn("explicit receiver mode, same as standard captions", patch)
        self.assertIn("val vstup = PrijemService.bezi ||", patch)
        self.assertIn("ConnectInfo(ps5 = udaje.isPS5", verify)

    def test_p1_1_ocr_fingerprint_is_last_successful_read_per_region(self):
        fingerprint = code(IOS/"OCRFrameFingerprint.swift")
        pipeline = code(IOS/"CaptionPipeline.swift")
        self.assertIn("CVPixelBufferLockBaseAddress(buffer, .readOnly)", fingerprint)
        self.assertIn("CVPixelBufferUnlockBaseAddress(buffer, .readOnly)", fingerprint)
        self.assertIn("now - readAt < maximumSkip", fingerprint)
        self.assertIn("lastRead = fingerprint", fingerprint)
        self.assertIn("OCRFrameGate(maximumSkip: 1.5)", pipeline)
        self.assertIn("OCRFrameGate(maximumSkip: 2.0)", pipeline)
        self.assertIn("dialogueImageGate.reset()", pipeline)
        self.assertIn("optionsImageGate.reset()", pipeline)
        # Standard dialogue and yellow lanes remain unchanged; each new
        # automatic region has a separate baseline and only updates after OCR.
        self.assertIn("automaticLanes: [UUID: AutomaticLane]", pipeline)
        self.assertIn("lane.gate.recordSuccessfulRead(fingerprint", pipeline)
        self.assertIn("lane.gate.shouldRead(fingerprint", pipeline)
        self.assertEqual(pipeline.count("recordSuccessfulRead(fingerprint"), 3)
        self.assertEqual(pipeline.count("shouldRead(fingerprint"), 3)

    def test_p1_2_latest_frame_mailboxes_are_bounded_and_session_owned(self):
        model = code(IOS/"GameLingoIOSApp.swift")
        mailbox = code(IOS/"LatestFrameMailbox.swift")
        self.assertIn("pending = value", mailbox)
        self.assertIn("guard !draining else { return false }", mailbox)
        self.assertIn("draining = false", mailbox)
        self.assertIn("guard !closed, enabled", mailbox)
        self.assertIn("play.onFrame = receiveFrame", model)
        self.assertIn("playStation.start(console: console, onFrame: receiveFrame", model)
        self.assertIn("if dialogue.offer(timed)", model)
        self.assertIn("if options.offer(timed)", model)
        self.assertIn("while let frame = dialogue.takeNext()", model)
        self.assertIn("while let frame = options.takeNext()", model)
        self.assertIn("optionsFrames?.setEnabled(choicesEnabled && !automaticGameDialogue)", model)
        self.assertIn("LatestFrameMailbox<TimedFrame>(enabled: choicesEnabled && !automaticGameDialogue)", model)
        stop = model.split("func stop() {", 1)[1]
        self.assertIn("dialogueFrames?.close()", stop)
        self.assertIn("optionsFrames?.close()", stop)
        self.assertNotIn("await self?.processFrame(buffer", model)
        self.assertNotIn("await self?.processFrame(frame", model)

    def test_automatic_ocr_shared_font_dependency_is_installed_in_both_variants(self):
        installer = code(TOOLS/"automatic_android.py")
        shared = installer.split("for name in (", 1)[1].split("):", 1)[0]
        self.assertIn('"GameLingoAutomaticOCR.kt"', shared)
        self.assertIn('"GameLingoPhoneSubtitleStyle.kt"', shared)
        self.assertIn('GameLingoPhoneSubtitleStyle.scale(context)', code(TOOLS/"GameLingoAutomaticOCR.kt"))
        self.assertIn("install_automatic(folder, television)", code(TOOLS/"wire_gamelingo_languages.py"))
        self.assertIn('"GameLingoUIContract.kt"', code(TOOLS/"wire_android_devices.py"))

    def test_subtitle_font_controls_share_10_to_200_percent(self):
        settings = code(IOS/"SettingsHomeView.swift")
        regions = code(IOS/"SubtitleSettingsView.swift")
        self.assertGreaterEqual(settings.count("range: 0.10...2.00"), 2)
        self.assertGreaterEqual(regions.count("0.10...2.00"), 2)
        appearance = code(TOOLS/"GameLingoSubtitleAppearance.kt")
        self.assertIn('slider("Velikost písma", 10, 200', appearance)
        self.assertIn('slider("Velikost písma TV", 10, 200', appearance)
        self.assertIn('geometry("Velikost písma",3,10,200)', code(TOOLS/"GameLingoTVCaptionStyle.kt"))
        self.assertIn('slider("Velikost písma", 10, 200', code(TOOLS/"GameLingoOrangeOutput.kt"))
        self.assertIn('font in .1f..2.5f', code(TOOLS/"GameLingoZonePacket.kt"))
        self.assertIn('posuvnik(t("tvPismo"), 10, 200,', MOBILE_CAPTIONS)

    def test_region_locks_and_automatic_editor_focus(self):
        standard = code(IOS/"SubtitleSettingsView.swift")
        for lock in ("manualOCRLocked", "outputLocked", "choicesLocked", "choicesOutputLocked"):
            self.assertIn("guard !model." + lock + " else { return }", standard)
            self.assertIn(".disabled(model." + lock + ")", standard)
        auto = code(TOOLS/"GameLingoAutomaticConfig.kt")
        self.assertIn("signature != renderedTabs || selected != renderedSelection", auto)
        self.assertIn("tabs.getChildAt(it).hasFocus()", auto)
        self.assertIn("addOnWindowFocusChangeListener { focused ->", auto)
        self.assertIn("localPreviewHandler.removeCallbacks(clearLocalPreview)", auto)

    def test_automatic_zone_preview_and_independent_reset(self):
        ios = code(IOS/"GLAutomaticZonesView.swift")
        android = code(TOOLS/"GameLingoAutomaticConfig.kt")
        self.assertIn('Button("Náhled na TV")', ios)
        self.assertIn('model.tv.showOCRRegion(rect, visible: true)', ios)
        self.assertIn('edit(zone.id) { $0.restoreArea() }', ios)
        self.assertIn('action("Náhled na TV")', android)
        self.assertIn('GameLingoTVPairing.previewOCRRegion(a,zone.rect)', android)
        self.assertIn('updateSelected({ it.restoreArea() })', android)
        self.assertNotIn('entries.clear()', android)
        self.assertIn('sendSigned(it,ip,InetAddress.getByName(ip),payload,port)', code(TOOLS/"GameLingoTVPairing.kt"))

    def test_adaptive_zone_negotiation_and_color_capture(self):
        tv = code(IOS/"GameLingoTVReceiver.swift")
        receiver = code(TOOLS/"patch_tv_iphone.py")
        pairing = code(TOOLS/"IPhoneTVPairing.kt")
        android = code(TOOLS/"GameLingoTVPairing.kt")
        self.assertIn('Z1-2-', tv)
        self.assertIn('Z1-2-', android)
        self.assertIn('receiverSupportsAdaptiveZones', tv)
        self.assertIn('supportsAdaptiveZones', android)
        self.assertIn('"PCZ2" -> "PCZ1"', pairing)
        self.assertIn('nonce.startsWith("Z1-2-")', receiver)
        self.assertIn('glGamePalettes(rgb, rects: rects)', code(IOS/"CaptionPipeline.swift"))
        self.assertIn('automaticRGB(l,u,v)', code(TOOLS/"automatic_android.py"))
        self.assertIn('canvas.clipRect(left,top,right,bottom)', code(TOOLS/"GameLingoZoneOverlay.kt"))

    def test_automatic_zones_use_signed_bounded_snapshots_and_old_profiles(self):
        ios = code(IOS/"GameLingoIOSApp.swift")
        tv = code(IOS/"GameLingoTVReceiver.swift")
        parser = code(TOOLS/"GameLingoZonePacket.kt")
        overlay = code(TOOLS/"GameLingoZoneOverlay.kt")
        receiver = code(TOOLS/"patch_tv_iphone.py")
        pairing = code(TOOLS/"IPhoneTVPairing.kt")
        self.assertIn("profile.automaticMode ?? false", ios)
        self.assertIn("profile.automaticZones", ios)
        self.assertIn("receiverSupportsZones", tv)
        self.assertIn("sendSignedSubtitle(Data((header + blocks)", tv)
        self.assertIn("count in 0..32", parser)
        self.assertIn("bytes.size in 1..512", parser)
        self.assertIn("isFinite()", parser)
        self.assertIn("FLAG_NOT_TOUCHABLE", overlay)
        self.assertIn("FLAG_NOT_FOCUSABLE", overlay)
        self.assertIn("ui.postDelayed(expire, 2200)", overlay)
        self.assertIn('"PCZ1", "STORY"', pairing)
        self.assertLess(receiver.index("IPhoneTVPairing.verifyFresh(c, id,"), receiver.index("ACTION_SET_ZONES"))
        self.assertIn("GameLingoZonePacket.parse(inner)", receiver)

    def test_automatic_ocr_speed_and_standard_only_settings(self):
        pipeline = code(IOS/"CaptionPipeline.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        engine = code(TOOLS/"GameLingoAutomaticOCR.kt")
        standalone = code(TOOLS/"GameLingoScreenTranslationService.kt")
        settings = code(TOOLS/"GameLingoOCRSettings.kt")
        self.assertIn("lastAutomaticAttempt >= interval", pipeline)
        self.assertIn("OCRAdaptiveBudget.interval(base: mode.minimumOCRInterval", pipeline)
        self.assertIn("minimumHeight: minBlueHeight, mode: ocrMode", model)
        self.assertIn("GameLingoOCRCadence.automaticZones(GameLingoOCRConfig.mode", engine)
        self.assertIn("GameLingoOCRCadence.automaticZones(GameLingoOCRConfig.mode, false)", standalone)
        self.assertIn("val standardOnly = !GameLingoAutomaticConfig.enabled(activity)", settings)
        self.assertIn("canEdit && standardOnly", settings)

    def test_android_automatic_is_native_and_session_bounded(self):
        wiring = code(TOOLS/"automatic_android.py")
        engine = code(TOOLS/"GameLingoAutomaticOCR.kt")
        self.assertIn("automaticXbox(f)", wiring)
        self.assertIn("automaticFrame(gl.sirka,gl.vyska)", wiring)
        self.assertIn("GameLingoAutomaticConfig.enabled(this)", wiring)
        self.assertIn("TextRecognition.getClient", engine)
        self.assertIn("busy.compareAndSet(false,true)", engine)
        self.assertIn("tracker.observe(zone.id,blocks", engine)
        self.assertIn("translating=true", engine)
        self.assertIn("GameLingoTVPairing.supportsZones(ip)", wiring)
        self.assertIn("GameLingoAutomaticConfig.profile(c)", code(TOOLS/"GameLingoProfiles.kt"))
        standalone = code(TOOLS/"GameLingoScreenTranslationService.kt")
        self.assertIn("automaticCaptureTick()", standalone)
        self.assertIn("automaticReader?.offer(image.width,image.height)", standalone)
        self.assertIn("stopAutomaticCapture()", standalone)
        self.assertIn("automaticZoneOverlay.suppress(hidden)", code(TOOLS/"direct_tv_mode.py"))

    def test_p1_3_persistent_translation_cache_uses_engine_and_language_keys(self):
        swift = code(IOS/"TranslationCache.swift")
        pipeline = code(IOS/"CaptionPipeline.swift")
        android = code(TOOLS/"GameLingoTranslationCache.kt")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        for source in (swift, android):
            self.assertIn("20_000", source)
            self.assertIn("last_used", source)
            self.assertIn("ORDER BY last_used DESC", source)
            self.assertIn("INSERT OR REPLACE", source)
        self.assertIn("isExcludedFromBackup = true", swift)
        self.assertIn("translationCache.lookup(engine: engine", pipeline)
        self.assertIn("translationCache.remember(engine: engine", pipeline)
        self.assertNotIn("lastTranslate", pipeline)
        self.assertIn("ArrayBlockingQueue<Runnable>(128)", android)
        self.assertIn("cachedOrRun", wiring)
        self.assertIn("google(vstup, target, source)", wiring)
        self.assertIn("currentPair(source, target)", wiring)
        self.assertIn("GameLingoTranslationCacheTest.kt", wiring)
        self.assertIn("GLControllerSymbols.valid(original: original, translated: result)", swift)
        self.assertIn("GameLingoControllerSymbols.valid(original,result)", android)
        self.assertIn("db.delete(\"translations\"", android)

    def test_cache_privacy_generation_guards_pending_reads(self):
        swift = code(IOS/"TranslationCache.swift")
        pipeline = code(IOS/"CaptionPipeline.swift")
        android = code(TOOLS/"GameLingoTranslationCache.kt")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("guard enabled, revision == nil || revision == generation else { return nil }", swift)
        self.assertIn("await translationCache.revision() == cacheRevision", pipeline)
        self.assertIn("GameLingoTranslationCache.revision() == lookupRevision", wiring)
        self.assertIn("if (validEngines.isEmpty()) return@runCatching null", android)
        self.assertIn("old request cannot restore deleted cache", code(ROOT/"tests/TranslationCacheTests.swift"))

    def test_p1_4_translation_failures_never_render_original_text(self):
        pipeline = code(IOS/"CaptionPipeline.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        outcome = code(IOS/"TranslationOutcome.swift")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("async -> Result<String, GLTranslationFailure>", pipeline)
        self.assertNotIn("return original", pipeline)
        self.assertRegex(pipeline, r"case \.success\(let translated\):\s*await translationCache\.remember")
        self.assertIn("guard case .success(let rawTranslation) = outcome", model)
        self.assertIn("case .failure(let error):", model)
        self.assertIn("dialogueTranslationFailed(revision: reading.revision)", model)
        self.assertIn("optionsTranslationFailed(englishChoices", model)
        self.assertIn("dialogueRetryAt", pipeline)
        self.assertIn("optionsRetryAt", pipeline)
        self.assertIn("guard statusCode == 200", outcome)
        policy = code(TOOLS/"tv_translation_policy.py")
        self.assertIn('chyba("Online překlad není dostupný")', policy)
        self.assertIn("if (!hotovyText.isNullOrBlank())", wiring)
        self.assertIn("?.takeIf { it.isNotBlank() }", wiring)
        self.assertIn("static func edgeResponse", outcome)
        self.assertIn("text.isEmpty ? .failure(.invalidResponse)", outcome)
        self.assertIn("vysledky[i] = null", wiring)
        self.assertIn("prelozene.size != volby.size", wiring)

    def test_p1_5_stabilization_and_bounded_dialogue_display(self):
        pipeline = code(IOS/"CaptionPipeline.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        stability = code(IOS/"CaptionStability.swift")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("dialogueStability.needsConfirmation", pipeline)
        self.assertIn("gameTextStability.needsConfirmation", pipeline)
        self.assertIn('RecognizedCaption(english: "", revision: revision', pipeline)
        self.assertIn("now - since >= 0.8", stability)
        self.assertIn("text.split(separator:", stability)
        self.assertIn("min(10.0, max(3.0, requested))", model)
        empty_read = model.split("if reading.english.isEmpty {", 1)[1].split('self.write("OCR:', 1)[0]
        self.assertIn("self.hideAfterSourceGone(currentSession: currentSession)", empty_read)
        self.assertIn("return", empty_read)
        self.assertIn("self.dialogueDisplayRevision == display", model)
        self.assertIn("self.clearDialogueOutput()", model)
        self.assertIn("ukaz(cesky, 4000, box, radku, barvyJmen)", wiring)
        self.assertIn("ukazanoKdy = android.os.SystemClock.elapsedRealtime()", wiring)
        self.assertIn("(ukazanoKdy + 4000L - android.os.SystemClock.elapsedRealtime()).coerceAtLeast(0L)", wiring)
        self.assertNotIn("coerceIn(0L, 800L)", wiring)
        direct = code(TOOLS/"direct_tv_mode.py")
        self.assertIn("GameLingoOCRConfig.displayMs(this,4000L) - android.os.SystemClock.elapsedRealtime()).coerceAtLeast(0L)", direct)

    def test_point1_standalone_empty_ocr_preserves_reading_deadline(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        blank = capture.split("if (value.isBlank()) {", 1)[1].split("blankFrames = 0;", 1)[0]
        self.assertIn('epoch++; candidate = ""', blank)
        self.assertNotIn("shownUntil =", blank)
        self.assertNotIn('render("")', blank)
        self.assertIn("else { hideAfterSourceGone(); resetText(preserveDisplay = true) }", capture)
        reset = capture.split("private fun resetText(", 1)[1].split("private fun setSource", 1)[0]
        self.assertIn("preserveDisplay: Boolean = false", reset)
        self.assertIn('if (!preserveDisplay) {\n            translatedText = ""; shownAt = 0L; shownUntil = 0L', reset)
        self.assertIn('cancelSample(); resetText(); clearYellow(); clearHint(); render("")', capture)
        self.assertIn('paused = !paused; stopAutomaticCapture(); cancelSample(); resetText(); render("")', capture)
        self.assertIn('shownUntil = 0L; translatedText = ""; render("")', capture)
        self.assertIn('if (wasActive) { render(""); clearYellow(); clearHint() }', capture)
    def test_point2_dialogue_replacement_preserves_old_deadline_until_success(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        accept = capture.split("private fun accept(raw: String)", 1)[1].split("private fun translateLatest()", 1)[0]
        change = accept.rsplit("if (value != candidate) {", 1)[1]
        self.assertIn('if (shown != value) {', change)
        self.assertIn("if (followsSource() && shownUntil != 0L) clearSourceCaption()", change)
        self.assertNotIn('render("")', change)
        self.assertNotIn("shownUntil =", change)
        translate = capture.split("private fun translateLatest()", 1)[1].split("private fun clearHint()", 1)[0]
        failure = translate.split("} else if (current) {", 1)[1].split("} else {", 1)[0]
        self.assertNotIn('render("")', failure)
        self.assertNotIn("shownUntil =", failure)
        self.assertIn("GameLingoSourceLifetime.deadline(shownAt,duration,follow)", translate)
        self.assertIn("GameLingoSourceLifetime.overlayDuration(duration,follow)", translate)
        self.assertIn("render(displayText, GameLingoSourceLifetime.overlayDuration(duration,follow))", translate)
        self.assertIn("dialogueWindow.render(value, corrected", translate)
        model = code(IOS/"GameLingoIOSApp.swift")
        failure = model.split("guard case .success(let rawTranslation) = outcome else {", 1)[1].split("let czech =", 1)[0]
        self.assertNotIn("clearDialogueOutput()", failure)
        self.assertNotIn("scheduleDialogueExpiry", failure)
        self.assertIn("dialogueTranslationFailed", failure)
        self.assertIn("self.scheduleDialogueExpiry(seconds: displaySeconds", model)

    def test_point3_standalone_reuses_console_dialogue_stabilization(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        self.assertIn("private val dialogueStability = StabilitaTextu()", capture)
        reset = capture.split("private fun resetText(", 1)[1].split("private fun setSource", 1)[0]
        self.assertIn("dialogueStability.reset()", reset)
        accept = capture.split("private fun accept(raw: String)", 1)[1].split("private fun translateLatest()", 1)[0]
        self.assertIn("else { dialogueStability.reset(); hideAfterSourceGone() }", accept)
        # Ordinary dialogue only: story still owns its original stabilization.
        gate = "if (!dialogueStability.prijmi(value, radku = currentRows)) return"
        self.assertIn(gate, accept)
        self.assertLess(accept.index("story.prijmiOcr"), accept.index(gate))
        self.assertLess(accept.index(gate), accept.rindex("candidate = value"))
        self.assertNotIn("StabilitaTextu.opakovaneCteni", accept)

    def test_point4_dialogue_deduplicates_only_equivalent_whitespace(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        accept = capture.split("private fun accept(raw: String)", 1)[1].split("private fun translateLatest()", 1)[0]
        self.assertIn("else GameLingoDialogueText.normalize(raw)", accept)
        self.assertLess(accept.index("GameLingoDialogueText.normalize(raw)"), accept.index("if (value != candidate)"))
        self.assertIn("if (value == shown) return", accept)
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn('folder/"GameLingoDialogueText.kt"', wiring)
        self.assertIn('unit_dir/"GameLingoDialogueTextTest.kt"', wiring)

    def test_point5_standalone_aba_generations_guard_delayed_results(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        accept = capture.split("private fun accept(raw: String)", 1)[1].split("private fun translateLatest()", 1)[0]
        change = accept.rsplit("if (value != candidate) {", 1)[1]
        self.assertLess(change.index("epoch++"), change.index("candidate = value"))
        self.assertIn('lastAttempt = ""; lastAttemptAt = 0L', change)
        self.assertNotIn("shownUntil =", change)
        dialogue = capture.split("private fun translateLatest()", 1)[1].split("private fun clearHint()", 1)[0]
        self.assertIn("ticket == epoch && value == candidate", dialogue)
        self.assertIn("ticket != epoch) translateLatest()", dialogue)
        self.assertNotIn("candidate != value) translateLatest()", dialogue)
        yellow = capture.split("private fun processYellow(", 1)[1].split("private fun yellowHighlight", 1)[0]
        change = yellow.split("if (words != yellowCandidate) {", 1)[1]
        self.assertLess(change.index("yellowEpoch++"), change.index("yellowCandidate = words"))
        self.assertIn("yellowLastAttempt = emptyList(); yellowAttemptAt = 0L", change)
        yellow_translate = capture.split("private fun translateYellow()", 1)[1].split("private fun render(", 1)[0]
        self.assertIn("ticket == yellowEpoch && value == yellowCandidate", yellow_translate)
        self.assertIn("ticket != yellowEpoch) translateYellow()", yellow_translate)
        self.assertIn('hintText=text; hintEpoch++; hintAttempt=""; hintAttemptAt=0L', capture)

    def test_point6_standalone_dialogue_priority_keeps_single_reader(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        self.assertIn("GameLingoOCRCadence.standaloneRegion(blueEnabled, yellowReady,", capture)
        self.assertIn("yellowEnabled && GameLingoOCRConfig.standaloneYellowReady", capture)
        self.assertIn("if (blueEnabled || yellowReady)", capture)
        self.assertIn("!ocrBusy && !capturePending && wantFrame.get() == 0", capture)
        self.assertNotIn("nextYellow", capture)
        self.assertIn("blueSinceYellow >= 2", code(TOOLS/"GameLingoOCRCadence.kt"))

    def test_point7_standalone_frame_gate_is_bounded_and_requires_settled_text(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        self.assertIn("GameLingoFrameGate(650L)", capture)
        self.assertIn("GameLingoFrameGate(850L)", capture)
        self.assertIn("GameLingoFrameGate.mix(fingerprint, pixel)", capture)
        self.assertIn("!storyMode && !hintsEnabled && !diagnostic && blankFrames == 0", capture)
        self.assertIn("!translationBusy && candidate.isNotBlank() && candidate == shown", capture)
        self.assertIn("blueFrameGate.record(fingerprint, ocrStarted)", capture)
        self.assertIn("yellowFrameGate.record(fingerprint, started)", capture)
        self.assertIn("blueFrameGate.reset()", capture)
        self.assertIn("yellowFrameGate.reset()", capture)
        self.assertIn("unit_dir/\"GameLingoFrameGateTest.kt\"", code(TOOLS/"wire_gamelingo_languages.py"))

    def test_point8_standalone_admission_yields_yellow_between_items(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        self.assertIn("if (!storyMode && (yellowRequest || hintBusy)) return", capture)
        self.assertIn("if (!storyMode && (translationBusy || hintBusy || dialogueReady(now)))", capture)
        self.assertIn("if (!storyMode && (translationBusy || yellowRequest || dialogueReady(now)))", capture)
        self.assertIn("if (!storyMode && dialogueReady(SystemClock.elapsedRealtime()))", capture)
        self.assertIn("yellowPartial.clear(); yellowPartial.addAll(results)", capture)
        self.assertIn("if (yellowPartialEpoch != ticket)", capture)
        self.assertIn("next(results.size)", capture)
        self.assertIn("if (!storyMode && !translationBusy) translateYellow()", capture)
        self.assertIn("yellowShown.isNotEmpty() || value.isEmpty()", capture)

    def test_point9_tv_overlay_reuses_unchanged_choice_views(self):
        patch = code(TOOLS/"patch_tv_iphone.py")
        point = patch.split("# Point 9:", 1)[1]
        self.assertIn("ChoiceRenderKey(volby.toList(), o.toList(), vystup?.toList()", point)
        self.assertIn("GameLingoTVCaptionStyle.background(this)", point)
        self.assertIn("lastChoiceRender == renderKey && seznam.isAttachedToWindow", point)
        self.assertIn("seznam.childCount == volby.size", point)
        self.assertIn("listOf(lastChoiceSelected, vybrana).distinct()", point)
        self.assertIn("lastChoiceRender = null", point)
        self.assertIn("lastChoiceRender = renderKey", point)
        self.assertIn("if (text !is String || this.text !is String || this.text != text)", point)

    def test_point10_pipeline_metrics_are_measured_at_real_boundaries(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        model = code(IOS/"GameLingoIOSApp.swift")
        for marker in ("postedAt - cropStarted", "SystemClock.elapsedRealtime() - postedAt",
                       "phases.record(\"Dialog OCR\", lastOcrMs)",
                       "phases.record(\"Dialog čekání po OCR\", now - started)",
                       "phases.record(\"Dialog od přijetí textu k předání\"", "currentPhases = phases"):
            self.assertIn(marker, capture)
        self.assertIn("frame.receivedAt", model)
        self.assertIn("reading.ocrMilliseconds", model)
        self.assertIn("GameLingoNetworkPerformance.waitMs(waited)", code(TOOLS/"translation_backpressure.py"))
        self.assertIn("GameLingoNetworkPerformance.summary()", code(TOOLS/"GameLingoDiagnostics.kt"))

    def test_point11_xbox_metrics_precede_ocr_sampling(self):
        xbox = code(IOS/"XboxRemotePlay.swift")
        self.assertLess(xbox.index("metrics.record(width: Int(frame.width)"), xbox.index("guard now - lastSent > minimumFrameInterval"))
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("videoMetrics.frame(sirka, vyska, android.os.SystemClock.elapsedRealtime())", wiring)
        self.assertIn("GameLingoXboxDiagnostics.begin(videoMetrics)", wiring)
        self.assertIn("videoMetrics.stop()", wiring)
        self.assertIn("remotePlay.streamSummary()", code(IOS/"GameLingoIOSApp.swift"))

    def test_point12_native_webrtc_stats_use_video_counters_and_selected_pair(self):
        xbox = code(IOS/"XboxRemotePlay.swift")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        for marker in ("inbound-rtp", "bytesReceived", "packetsReceived", "packetsLost",
                       "jitter", "selectedCandidatePairId", "currentRoundTripTime"):
            self.assertIn(marker, xbox)
            self.assertIn(marker, wiring)
        self.assertIn("peer.statistics(completionHandler:", xbox)
        self.assertIn("peer.getStats", wiring)
        self.assertIn("statsPending", xbox)
        self.assertIn("statsPending", wiring)
        self.assertIn("h.postDelayed(poll, 5000L)", wiring)
        self.assertIn("old.id == sample.id", code(IOS/"PerformanceWindow.swift"))
        self.assertIn("old.id != sample.id", code(TOOLS/"GameLingoPerformance.kt"))

    def test_point13_capture_watchdog_never_releases_busy_ocr(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        tick = capture.split("private val tick = object : Runnable", 1)[1].split("override fun onStartCommand", 1)[0]
        self.assertIn("GameLingoCaptureWatchdog.state(now - frameAt, ocrBusy", tick)
        self.assertIn("now - sampleRequestedAt >= 1500L", tick)
        self.assertNotIn("ocrBusy = false", tick)
        self.assertIn("GameLingoCaptureWatchdog.mustStop(ocrBusy, now - ocrInFlightAt)", tick)
        self.assertIn("if(engine.stalled(now))", capture)
        self.assertIn("busy && ocrAgeMs >= 30_000L", code(TOOLS/"GameLingoOCRCadence.kt"))
        self.assertIn("lastFrameReceivedAt.set(SystemClock.elapsedRealtime())", capture)
        self.assertIn("ocrInFlightAt = ocrStarted", capture)
        self.assertIn("ocrInFlightAt = started", capture)
        self.assertIn("watchdogState", capture)
        self.assertIn("processingOCR && now - ocrStartedAt >= 5", code(IOS/"GameLingoIOSApp.swift"))

    def test_tv_hard_ocr_timeout_isolated_from_projection(self):
        manifest = code(ROOT/"android/tv/app/src/main/AndroidManifest.xml")
        worker = code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoTvOCRWorker.kt")
        self.assertIn('android:name=".GameLingoTvOCRWorker" android:exported="false" android:process=":ocr_worker"', manifest)
        self.assertIn("watchdog.schedule", worker)
        self.assertIn("completed.compareAndSet(false,true)", worker)
        self.assertIn("Process.killProcess(Process.myPid())", worker)
        self.assertIn('data.getInt("ownerPid")==Process.myPid()', worker)
        self.assertIn("ParcelFileDescriptor.createReliablePipe()", worker)
        self.assertIn("MlKit.initialize(applicationContext)", worker)
        self.assertIn("SharedMemory.create", worker)
        self.assertIn("shared.setProtect(OsConstants.PROT_READ)", worker)
        self.assertIn("workerDeaths>=3", worker)
        self.assertIn("val kind=msg.what", worker)
        self.assertIn("when(kind)", worker)
        legacy = code(TOOLS/"direct_tv_mode.py")
        self.assertIn("GameLingoTvOCRWorker.kt", legacy)
        self.assertIn('android:process=":ocr_worker"', legacy)
        self.assertIn("msg.sendingUid==Process.myUid()", worker)
        self.assertIn("override fun onServiceDisconnected", worker)
        self.assertIn("remote!=null && pending==null", worker)
        for capture in (code(TOOLS/"GameLingoScreenTranslationService.kt"),
                        code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoScreenTranslationService.kt")):
            self.assertIn("ocr = GameLingoTvOCRClient(this)", capture)
            self.assertIn("remoteReady = { ocr?.ready() == true }", capture)
            self.assertIn("ocr?.unavailableTooLong() == true", capture)
        automatic = code(TOOLS/"GameLingoAutomaticOCR.kt")
        self.assertIn("if(remoteRead==null)", automatic)
        self.assertIn("remote(bitmap,completed)", automatic)

    def test_native_windows_dependency_inventory_is_in_packaged_provenance(self):
        package = code(ROOT/"windows/package-native-test.ps1")
        self.assertIn("-p:NuGetAudit=true -p:NuGetAuditMode=all", package)
        self.assertIn("WindowsNuGetPackages.json", package)
        self.assertIn("$assets.libraries.PSObject.Properties", package)
        self.assertLess(package.index("WindowsNuGetPackages.json"), package.index("$files = @("))

    def test_point14_xbox_reconnect_is_bounded_same_console_and_cancellable(self):
        model = code(IOS/"GameLingoIOSApp.swift")
        xbox = code(IOS/"XboxRemotePlay.swift")
        self.assertIn("guard xboxReconnectAttempts < 2", model)
        self.assertIn("self.sessionRevision == waitingRevision", model)
        self.assertIn("self.startXbox(console)", model)
        self.assertIn("self.remotePlay === play", model)
        self.assertIn("xboxReconnectTask?.cancel()", model.split("func stop() {", 1)[1])
        self.assertIn("guard markEstablished() else { return }", xbox)
        self.assertIn("!retry || established", xbox)
        self.assertIn("if age >= 30", xbox)
        self.assertIn('signalInterruption("Xbox ukončil vzdálené hraní", retry: false)', xbox)
        self.assertIn("interruptionSent = true", xbox)

    def test_xbox_remote_candidates_are_range_checked_and_timeouts_monotonic(self):
        xbox = code(IOS/"XboxRemotePlay.swift")
        candidates = xbox.split("let remote = try await waitForExchangeArray", 1)[1].split("guard markEstablished", 1)[0]
        self.assertIn("parsedIndex >= 0", candidates)
        self.assertIn("Int32(exactly: parsedIndex)", candidates)
        self.assertIn("else { continue }", candidates)
        self.assertNotIn("Int32((item", candidates)
        self.assertEqual(xbox.count("while !ended, ProcessInfo.processInfo.systemUptime < deadline"), 3)
        self.assertNotIn("Date() < deadline", xbox)
        self.assertIn("now - self.lastKeyframe > 4.5", xbox)
        self.assertNotIn('Xbox zamítl Remote Play:', xbox)

    def test_xbox_recovery_respects_terminal_stop_and_current_generation(self):
        model = code(IOS/"GameLingoIOSApp.swift")
        recovery = code(TOOLS/"xbox_recovery.py")
        self.assertIn("if xboxReconnectAttempts > 0,", model)
        self.assertIn("Self.isTransientXboxRecoveryError(networkError.code)", model)
        policy = model.split("private static func isTransientXboxRecoveryError", 1)[1].split("/// Retry", 1)[0]
        self.assertIn(".networkConnectionLost", policy)
        self.assertIn("default:\n            return false", policy)
        self.assertIn("xboxGeneration != relaceCteni.get()", recovery)
        self.assertIn("xboxGeneration == relaceCteni.get()", recovery)
        self.assertIn("automat = false", recovery)
        self.assertIn("ui.removeCallbacks(hlidacSpojeni)", recovery)
        self.assertIn("stopSelf()", recovery)
        self.assertIn("s = protect_xbox_recovery(s)", code(TOOLS/"wire_gamelingo_languages.py"))

    def test_tv_receiver_heartbeat_uses_monotonic_time(self):
        ios = code(IOS/"GameLingoTVReceiver.swift")
        self.assertIn("private var lastPong: TimeInterval?", ios)
        self.assertIn("private var portCheckAt: TimeInterval?", ios)
        for stamp in ("pong", "last", "checked"):
            self.assertIn("ProcessInfo.processInfo.systemUptime - " + stamp, ios)
            self.assertNotIn("Date().timeIntervalSince(" + stamp + ")", ios)
        self.assertIn("self.lastPong = ProcessInfo.processInfo.systemUptime", ios)
        self.assertEqual(ios.count("portCheckAt = ProcessInfo.processInfo.systemUptime"), 2)

    def test_point15_receiver_reconnect_keeps_auth_and_session_generation(self):
        ios = code(IOS/"GameLingoTVReceiver.swift")
        self.assertIn("self.receiverGeneration == generation", ios)
        self.assertIn("receiverRetrySeconds = min(30, delay * 2)", ios)
        self.assertIn("self.scheduleReceiverReconnect(conn, target: target)", ios)
        self.assertIn("ReceiverSecretStore.load(target) != nil", ios)
        self.assertIn("fields[3] == expected", ios)
        self.assertIn("self.receiverRetrySeconds = 3", ios)
        android = code(TOOLS/"GameLingoTVPairing.kt")
        self.assertIn("Propojeni.Vysilac.outputGeneration() != generation", android)
        self.assertIn("MessageDigest.isEqual(", android)
        self.assertIn("reply.port == port", android)
        self.assertIn("checkedPortAt = 0L", android)
        self.assertIn("if (live) GameLingoTVPairing.verifyActive(ip, relace)", code(TOOLS/"wire_android_devices.py"))

    def test_receiver_transport_loss_invalidates_authenticated_liveness(self):
        ios = code(IOS/"GameLingoTVReceiver.swift")
        connection = ios.split("private func connectLiveReceiver", 1)[1].split(
            "private func readReceiverReply", 1)[0]
        waiting = connection.split("case .waiting:", 1)[1].split("case .cancelled:", 1)[0]
        failed = connection.split("case .failed(let error):", 1)[1].split("case .waiting:", 1)[0]
        receive = ios.split("private func readReceiverReply", 1)[1].split(
            "private func sendSignedSubtitle", 1)[0]
        for branch in (waiting, failed, receive.split("if error == nil", 1)[1]):
            self.assertIn("self.lastPong = nil", branch)
            self.assertIn("self.pendingPingNonce = nil", branch)
            self.assertIn("self.receiverConnected = false", branch)
            self.assertIn("self.scheduleReceiverReconnect(conn, target: target)", branch)
        after_sleep = connection.split("Task.sleep(for: .seconds(3))", 1)[1].split(
            "if let last = self.lastPong", 1)[0]
        self.assertIn("self.liveReceiver === conn", after_sleep)
        self.assertIn("self.ip == target", after_sleep)
        self.assertIn("ReceiverSecretStore.load(target) == token", after_sleep)

    def test_address_recovery_requires_authenticated_candidate_and_current_session(self):
        ios = code(IOS/"GameLingoTVReceiver.swift")
        recovery = ios.split("private func tryRecoverAddress", 1)[1].split(
            "private func connectLiveReceiver", 1)[0]
        self.assertIn("addressRecoveryAttempts.count < 16", recovery)
        self.assertIn("!addressRecoveryLookup", recovery)
        self.assertIn("data == expected", recovery)
        self.assertIn("self.receiverGeneration == generation", recovery)
        self.assertIn("self.pairingGeneration == pairing", recovery)
        self.assertIn("ReceiverSecretStore.load(old) == token", recovery)
        self.assertIn("ReceiverSecretStore.load(candidate) == nil", recovery)
        self.assertLess(recovery.index("data == expected"), recovery.index("ReceiverSecretStore.save(token, ip: candidate)"))
        self.assertLess(recovery.index("onVerifiedAddressChange?(old, candidate)"), recovery.index("self.ip = candidate"))
        self.assertLess(recovery.index("self.ip = candidate"), recovery.index("ReceiverSecretStore.remove(old)"))
        devices = code(IOS/"GameLingoDevices.swift")
        self.assertIn("selected.ipAddress == old", devices)
        self.assertIn("name: selected.name, ipAddress: new", devices)
        self.assertIn("recoverTelevisionAddress(from: old, to: new)", code(IOS/"GameLingoIOSApp.swift"))
        for source in (code(TOOLS/"GameLingoTVPairing.kt"),
                       code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoTVPairing.kt")):
            recovery = source.split("private fun recoverActiveAddress", 1)[1].split("fun verifyActive", 1)[0]
            self.assertIn("now - lastRecoveryAt < 30_000L", recovery)
            self.assertIn("distinctBy { it.ip }.take(4)", recovery)
            self.assertIn("awaitAuthenticatedPong(socket, address, port, expected)", recovery)
            self.assertIn("Propojeni.Vysilac.outputGeneration() != generation", recovery)
            self.assertIn("token(context, old) != secret", recovery)
            self.assertIn("store.najdi(profile.id)?.ip != old", recovery)
            self.assertIn("token(context, candidate.ip) != null", recovery)
            self.assertLess(recovery.index("awaitAuthenticatedPong"), recovery.index("encrypt(secret)).commit()"))
            self.assertLess(recovery.index("encrypt(secret)).commit()"), recovery.index("obnovOverenyCil"))
            self.assertLess(recovery.index("obnovOverenyCil"), recovery.index("store.zapamatuj"))
            self.assertLess(recovery.index("store.zapamatuj"), recovery.index("forget(context, old)"))
        for source in (code(TOOLS/"wire_android_devices.py"),
                       code(ROOT/"android/mobile/app/src/main/java/cz/titulky/tv/Propojeni.kt"),
                       code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/Propojeni.kt")):
            recovery = source.split("fun obnovOverenyCil", 1)[1].split("fun stopGameData", 1)[0]
            self.assertIn("generace != expected", recovery)
            self.assertIn("prenos.reset(generace)", recovery)
            self.assertIn("cilIp = new", recovery)
            self.assertIn("spustOpakovani(generace)", recovery)
            self.assertNotIn('text = ""', recovery)

    def test_receiver_pong_deadline_and_single_send_cleanup(self):
        for source in (code(TOOLS/"GameLingoTVPairing.kt"),
                       code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoTVPairing.kt")):
            pong = source.split("private fun awaitAuthenticatedPong", 1)[1].split("fun verifyActive", 1)[0]
            self.assertIn("val deadline = SystemClock.elapsedRealtime() + 3000L", pong)
            self.assertIn("val remaining = deadline - SystemClock.elapsedRealtime()", pong)
            self.assertIn("reply.address == address && reply.port == port", pong)
            self.assertIn("MessageDigest.isEqual(expected", pong)
            self.assertEqual(source.count("awaitAuthenticatedPong("), 4)
            self.assertIn("synchronized(portLock) { if (lastPortIp == ip) lastPort else PORT }", source)
        ios = code(IOS/"GameLingoTVReceiver.swift")
        self.assertIn("queue.asyncAfter(deadline: .now() + 3) { connection.cancel() }", ios)

    def test_p1_6_translation_breakers_and_fallback(self):
        pipeline = code(IOS/"CaptionPipeline.swift")
        swift = code(IOS/"TranslationCircuitBreaker.swift")
        kotlin = code(TOOLS/"GameLingoCircuitBreaker.kt")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("failures >= 2", swift)
        self.assertIn("now + 30", swift)
        self.assertIn("!probing", swift)
        self.assertIn("ticket.generation == generation", swift)
        self.assertIn("failures >= 2", kotlin)
        self.assertIn("now + 30_000L", kotlin)
        self.assertIn("@Synchronized fun acquire", kotlin)
        self.assertIn('["google-gtx-v1", "microsoft-edge-v1", "mymemory-v1"]', pipeline)
        self.assertIn("GLTranslationOutcome.edgeResponse", pipeline)
        self.assertIn("requestEdge(original:", pipeline)
        self.assertIn("providerBreakers[engine", pipeline)
        self.assertIn("GLTranslationOutcome.myMemoryResponse", pipeline)
        self.assertIn("guardedGoogle(t, jazyk, source)", wiring)
        self.assertIn("guardedProvider(edgeBreaker)", wiring)
        self.assertIn("guardedProvider(myMemoryBreaker)", wiring)
        self.assertIn("GameLingoCircuitBreakerTest.kt", wiring)

    def test_provider_throttling_and_response_limits(self):
        swift = code(IOS/"CaptionPipeline.swift")
        self.assertIn('http.value(forHTTPHeaderField: "Retry-After")', swift)
        self.assertIn("data.count <= 65536", swift)
        for platform in ("mobile", "tv"):
            source = code(ROOT/"android"/platform/"app/src/main/java/cz/titulky/tv/Prekladac.kt")
            self.assertIn('connection.getHeaderField("Retry-After")', source)
            self.assertIn("output.size() + count > limit", source)
            self.assertNotIn("it.readText()", source)
            self.assertIn('item.optString("to").equals(target, ignoreCase = true)', source)

    def test_p1_7_local_performance_diagnostics_are_bounded(self):
        swift = code(IOS/"PerformanceWindow.swift")
        device = code(IOS/"LocalDeviceDiagnostics.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        android = code(TOOLS/"GameLingoPerformance.kt")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("capacity: Int = 128", swift)
        self.assertIn("samples[cursor] = value", swift)
        self.assertIn("0.95", swift)
        self.assertIn("MACH_TASK_BASIC_INFO", device)
        self.assertIn("thermalState", device)
        self.assertIn("beginPerformanceSession(currentSession:", model)
        self.assertIn("recordPerformance", model)
        self.assertIn("removeObject(forKey: sessionMarker)", model)
        self.assertIn("Debug.getPss()", android)
        self.assertIn("currentThermalStatus", android)
        self.assertIn("session_open", android)
        self.assertIn("performance.begin(this)", wiring)
        self.assertIn("performance.end(this)", wiring)
        self.assertIn("performance.record(perfToken", wiring)

    def test_diagnostics_use_fresh_frames_and_numeric_session_statistics(self):
        ios = code(IOS/"GameLingoIOSApp.swift")
        home = code(IOS/"GameLingoHome.swift")
        settings = code(IOS/"SettingsHomeView.swift")
        self.assertIn("var hasFreshFrame = false", ios)
        self.assertIn("let fresh = age >= 0 && age < 2.0", ios)
        self.assertIn("self.hasFreshFrame != fresh", ios)
        self.assertIn("if lastOffer != nil && age >= 2.0 && !cleared", ios)
        self.assertIn("model.isRunning && model.hasFreshFrame", home)
        self.assertIn("model.hasFreshFrame ?", settings)
        self.assertIn("hasFreshFrame = false\n        isRunning = false", ios)
        windows = code(ROOT/"windows/GameLingo.Windows/MainWindow.xaml.cs")
        automatic = code(ROOT/"windows/GameLingo.Windows/AutomaticMode.cs")
        shell = code(ROOT/"windows/GameLingo.Windows/ShellLocalization.cs")
        for worker in (windows, automatic):
            self.assertIn("diagnosticOcrCalls++", worker)
            self.assertIn("diagnosticObservations++", worker)
            self.assertIn("diagnosticTranslationErrors++", worker)
            self.assertIn("Capture source unavailable.", worker)
        self.assertIn("diagnosticElapsedMs=diagnosticClock.ElapsedMilliseconds", windows)
        self.assertIn("RefreshSessionStatistics();", windows)
        self.assertNotIn("+error.Message", shell)
        self.assertIn("error.HResult", shell)

    def test_windows_standard_ocr_activation_falls_back_and_package_exercises_it(self):
        capture = code(ROOT/"windows/GameLingo.Windows/Capture.cs")
        app = code(ROOT/"windows/GameLingo.Windows/App.xaml.cs")
        packaging = code(ROOT/"windows/package-native-test.ps1")
        self.assertIn("windowsOcr=createWindowsOcr(source)", capture)
        self.assertIn("ex is InvalidOperationException or System.Runtime.InteropServices.COMException", capture)
        self.assertIn("if(windowsOcr==null)", capture)
        self.assertIn("RunOcrStartupSmoke", app)
        self.assertIn("--ocr-startup-smoke-test", packaging)
        self.assertIn("Synthetic OCR activation failure", capture)
        self.assertIn("Packaged fallback OCR did not recognize synthetic test text.", capture)

    def test_android_diagnostics_drop_raw_exception_messages_and_bound_phase_names(self):
        for capture in (code(TOOLS/"GameLingoScreenTranslationService.kt"),
                        code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoScreenTranslationService.kt")):
            receive = capture.split("private fun receive(images: ImageReader)", 1)[1].split("private fun followsSource", 1)[0]
            self.assertIn('frameError = "—"', receive)
            self.assertIn("frameError = when (e)", receive)
            self.assertNotIn("e.message", receive)
            self.assertIn('else -> "Exception"', receive)
        perf = code(TOOLS/"GameLingoPerformance.kt")
        self.assertIn("name !in names || ms < 0", perf)
        self.assertIn("generation != token", perf)
        self.assertIn('private val names = listOf("Dialog OCR"', perf)

    def test_p1_8_modes_use_independent_adaptive_game_text_cadence(self):
        pipeline = code(IOS/"CaptionPipeline.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        config = code(TOOLS/"GameLingoOCRConfig.kt")
        cadence = code(TOOLS/"GameLingoOCRCadence.kt")
        redesign = code(TOOLS/"redesign_gamelingo.py")
        tv = code(TOOLS/"GameLingoTVUi.kt")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("mode.cadence.gameTextInterval", pipeline)
        self.assertNotIn("timeIntervalSince(lastOptionsRead) > 1.0", pipeline)
        self.assertIn("optionsRecentCost", pipeline)
        self.assertIn("gameLanguage: activeGameLanguage, mode: self.ocrMode", model)
        self.assertIn("tvIntervalMs(lowPower: Boolean)", config)
        self.assertIn("GameLingoOCRConfig.tvIntervalMs(uspora)", redesign)
        self.assertIn('if (lowPower && !phone) return 600L', cadence)
        self.assertIn("GameLingoOCRConfig.setMode(a, keys[index])", tv)
        self.assertIn("GameLingoOCRConfig.gameTextIntervalMs", wiring)
        self.assertIn("gameTextOcrCostMs", wiring)

    def test_p1_9_translation_generation_invalidates_old_results(self):
        model = code(IOS/"GameLingoIOSApp.swift")
        devices = code(IOS/"GameLingoDevices.swift")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        languages = code(TOOLS/"GameLingoLanguages.kt")
        self.assertIn("dialogueRevision.accepts(readingRevision)", model)
        self.assertIn("optionsRevision.accepts(readingRevision)", model)
        self.assertIn("optionsTranslation?.cancel()", model)
        self.assertIn("dialogueTranslation?.cancel()", model)
        self.assertIn("devices.onOutputChanged", model)
        self.assertIn("onOutputChanged?()", devices)
        self.assertIn("GameTextKey(context.source, context.target, text)", wiring)
        self.assertIn("currentTranslation(context)", wiring)
        self.assertIn("generation != gameTextGeneration", wiring)
        self.assertIn("changes.incrementAndGet()", languages)

    def test_p2_1_qr_pairing_uses_existing_confirmation_and_pin(self):
        tv = code(TOOLS/"GameLingoQRDisplay.kt")
        parser = code(TOOLS/"GameLingoPairingQR.kt")
        scanner = code(TOOLS/"GameLingoQRScanner.kt")
        center = code(TOOLS/"GameLingoDeviceCenter.kt")
        ios = code(IOS/"GameLingoTVSetupScreen.swift")
        self.assertIn("GLPAIR2", parser)
        self.assertIn("IPhoneTVPairing.activeCode() != pin", tv)
        self.assertIn("handler.removeCallbacks(tick)", tv)
        self.assertIn("GameLingoPairingQR.parse(it)", scanner)
        self.assertIn("GameLingoTVPairing.show(c, candidate, initialPin = qr.pin)", center)
        self.assertIn("tv.receiverCode = code.pin", ios)
        self.assertIn("tv.pairReceiver()", ios)
        self.assertNotIn("pairReceiver()", ios.split("GameLingoQRScanner(onCode:", 1)[1])

    def test_p2_3_history_is_opt_in_bounded_and_separate(self):
        swift = code(IOS/"TranslationHistory.swift")
        kotlin = code(TOOLS/"GameLingoTranslationHistory.kt")
        model = code(IOS/"GameLingoIOSApp.swift")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("enabled = false", swift)
        self.assertIn("limit = 200", swift)
        self.assertIn("if !value { clear() }", swift)
        self.assertIn("recording = false", kotlin)
        self.assertIn("LIMIT = 200", kotlin)
        self.assertIn("if (!value) entries.clear()", kotlin)
        self.assertIn("self.translationHistory.append", model)
        self.assertIn("if (dobry) GameLingoTranslationHistory.append", wiring)
        self.assertIn("GameLingoTranslationHistory.append", wiring)
        self.assertIn("GameLingoHistoryUi.show", code(TOOLS/"GameLingoSettings.kt"))
        self.assertIn("GameLingoHistoryUi.show", code(TOOLS/"GameLingoTVUi.kt"))

    def test_story_glossary_is_postprocessed_once_and_editor_has_saved_pair_feedback(self):
        wire = code(TOOLS/"wire_gamelingo_languages.py")
        ui = code(TOOLS/"GameLingoGlossaryUi.kt")
        self.assertIn("val storyGlossaryContext = if (pribeh) translationContext() else null", wire)
        self.assertIn("currentTranslation(storyGlossaryContext)", wire)
        self.assertIn("GameLingoGlossaryStore.apply(this, veta, opraveno,", wire)
        self.assertIn("Změny se uloží až tlačítkem Uložit slovník.", ui)
        self.assertIn('GameLingoLanguages.ui(a, "Uložit slovník")', ui)
        self.assertIn("InputFilter.LengthFilter(25_000)", ui)

    def test_p2_4_glossary_is_profile_local_and_post_translation(self):
        model = code(IOS/"GameLingoIOSApp.swift")
        profile = code(IOS/"SettingsHomeView.swift")
        store = code(TOOLS/"GameLingoGlossaryStore.kt")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("activeGlossaryProfileID", model)
        self.assertIn("var glossary: GameGlossary? = nil", profile)
        self.assertIn("glossaryTranslation(original:", model)
        self.assertIn("GameLingoGlossaryStore.generation()", wiring)
        self.assertIn("GameLingoGlossaryStore.apply", wiring)
        self.assertIn('gamelingo_glossary_v1', store)
        self.assertIn("GameLingoGlossaryStore.activate(activity, name)", code(TOOLS/"GameLingoProfiles.kt"))

    def test_tv_translation_sdk_is_removed_at_build_and_binary_levels(self):
        policy = code(TOOLS/"tv_translation_policy.py")
        brand = code(TOOLS/"brand_android.py")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        verify = code(TOOLS/"verify_gamelingo.py")
        workflow = code(ROOT/".github/workflows/audit-0.5-ci.yml")
        self.assertIn("strip_dependency(gradle.read_text", brand)
        self.assertIn("t = tv_translator(t)", wiring)
        self.assertIn("finalize_tv(root, folder)", wiring)
        self.assertIn("assert_tv_source(root)", verify)
        self.assertIn("resolutionStrategy.eachDependency", policy)
        self.assertIn("skipGoogle = true", wiring)
        self.assertIn("skipGoogle: Boolean = false", policy)
        self.assertIn("Rychlý náhled není v paměti", policy)
        self.assertIn('verify_tv_translation_apk.py tv "$APK"', workflow)
        self.assertIn('verify_tv_translation_apk.py mobile "$APK"', workflow)

    def test_translation_sdk_apk_gate_detects_multidex_references(self):
        import tempfile
        import zipfile
        import importlib.util
        spec = importlib.util.spec_from_file_location("apk_policy", TOOLS/"verify_tv_translation_apk.py")
        gate = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(gate)
        with tempfile.TemporaryDirectory() as tmp:
            apk = Path(tmp)/"candidate.apk"
            def make(*parts):
                with zipfile.ZipFile(apk, "w") as out:
                    for i, part in enumerate(parts):
                        out.writestr("classes.dex" if i == 0 else f"classes{i+1}.dex", b"dex\n035\x00"+part)
            make(b"Lcom/google/mlkit/vision/text/TextRecognition;")
            gate.verify(apk, "tv")
            with self.assertRaises(AssertionError):
                gate.verify(apk, "mobile")
            for marker in gate.MARKERS:
                make(b"normal", marker)
                with self.assertRaises(AssertionError):
                    gate.verify(apk, "tv")
            make(b"normal", gate.MOBILE_MARKER)
            gate.verify(apk, "mobile")
            with self.assertRaises(AssertionError):
                gate.verify(apk, "tv")

    def test_privacy_notice_is_available_and_precedes_user_capture(self):
        home = code(IOS/"GameLingoHome.swift")
        settings = code(IOS/"SettingsHomeView.swift")
        about = code(TOOLS/"GameLingoAbout.kt")
        self.assertIn("GameLingoPrivacyView()", home)
        self.assertIn("GameLingoPrivacyView()", settings)
        self.assertIn("GLTranslationPrivacyOffer(onCancel:", home)
        self.assertIn('GLPrimaryButton(title: "Spustit překlad", systemImage: "play.fill", action: onStart)', settings)
        self.assertIn(".multilineTextAlignment(.center)", settings.split("struct GameLingoPrivacyView:", 1)[1])
        self.assertIn("gravity = Gravity.CENTER", about.split("private fun privacyText", 1)[1])
        self.assertIn("GameLingoTVUi.header(activity,", about)
        self.assertIn('helpTopic = "privacy"', about)
        self.assertIn("dialog.setOnDismissListener", about)
        self.assertNotIn('.alert("Před spuštěním překladu"', home)
        self.assertIn("confirmTranslationPrivacy(this)", MOBILE_HOME)
        standalone = code(TOOLS/"GameLingoScreenTranslationService.kt").split("class GameLingoScreenTranslationService", 1)[0]
        self.assertIn("OCR probíhá na zařízení. Online překlad může poslat rozpoznaný text", standalone)
        self.assertIn('"Spustit překlad", onPrimary = { requestCaptureConsent() }', standalone)
        self.assertIn("setContentView(viewport)", standalone)
        self.assertNotIn("GameLingoAbout.confirmTranslationPrivacy", standalone)
        self.assertIn("GameLingoAbout.showPrivacy(activity)", code(TOOLS/"GameLingoSettings.kt"))
        self.assertIn("6 -> GameLingoAbout.showPrivacy(a)", code(TOOLS/"GameLingoTVSettings.kt"))
        self.assertIn("blob/Master/PRIVACY.md", about)
        self.assertIn("blob/Master/PRIVACY.md", settings)
        policy = code(ROOT/"PRIVACY.md")
        for marker in ("Google", "Microsoft", "MyMemory", "20 000", "200", "GitHub"):
            self.assertIn(marker, policy)

    def test_mobile_offline_isolated_and_preserves_privacy_contract(self):
        mobile = code(TOOLS/"mobile_offline_translation.py")
        helper = code(TOOLS/"GameLingoMobileOffline.kt")
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        brand = code(TOOLS/"brand_android.py")
        self.assertIn('if not tv_variant(root):\n        t = install_mobile_translator(t, folder)', wiring)
        self.assertLess(wiring.index("t = protect_cache_writes(t)"), wiring.index("t = install_mobile_translator(t, folder)"))
        self.assertIn('        gradle.write_text(strip_dependency', brand)
        self.assertIn('remember("mlkit-v1", source, target, vstup, result, cacheRevision)', mobile)
        self.assertIn("GameLingoLanguages.revision != languageRevision", mobile)
        self.assertIn("offline.close()", mobile)
        self.assertIn("requireWifi()", helper)
        self.assertIn("pending >= MAX_PENDING", helper)
        self.assertIn("UI_MODE_TYPE_TELEVISION", helper)
        self.assertIn("FEATURE_LEANBACK", helper)
        self.assertIn("active !== client", helper)
        self.assertIn("translator.close()", helper)

    def test_tv_automatic_udp_port_fallback_is_coordinated(self):
        """Do not move TV port without moving iOS/Android pairing and captions."""
        tv_patch=code(TOOLS/"patch_tv_iphone.py")
        ios=code(IOS/"GameLingoTVReceiver.swift")
        android=code(TOOLS/"GameLingoTVPairing.kt")
        self.assertIn("listOf(PORT_TITULKY, 41990, 41991, 41992, 41993)",tv_patch)
        self.assertIn("reuseAddress = false",tv_patch)
        self.assertIn("firstNotNullOfOrNull",tv_patch)
        self.assertIn('casti[0] == "GLPORT1"',tv_patch)
        self.assertIn('GLPORT1\\\\tPORT\\\\t$prijimaciPort',tv_patch)
        self.assertIn("fun prijimaciPort()",tv_patch)
        self.assertIn('PrijemService.prijimaciPort()',TV_HOME)
        self.assertIn("private func discoverReceiverPort(",ios)
        self.assertIn('GLPORT1\\tQUERY',ios)
        self.assertIn("for candidate in 41989...41993",ios)
        self.assertIn("self.beginReceiverPairing(target: target, code: code, port: port)",ios)
        self.assertIn("self.connectLiveReceiver(target: target, port: port)",ios)
        self.assertIn("UInt16(cachedReceiverPort(target))",ios)
        self.assertIn("private fun receiverPort(ip: String)",android)
        self.assertIn("receiverPort(tv.ip)",android)
        self.assertIn("receiverPort(ip)",android)
        # The native Android caption sender must use the same resolved port,
        # not merely the PIN handshake and PING.
        sender=code(TOOLS/"wire_android_devices.py")
        for call in ('GameLingoTVPairing.portFor(cil.first)',
                     'GameLingoTVPairing.portFor(ip)'):
            self.assertIn(call, sender)
        self.assertIn("fun portFor(ip: String): Int", android)
        self.assertIn("checkedPortAt", android)
        self.assertIn('sender_marker = "    object Vysilac {"', sender)
        self.assertIn("sender = one(sender, old, new, label)", sender)
        self.assertIn("transport.write_text(prefix + sender_marker + sender", sender)

    def test_tv_style_control_and_live_game_profile_save(self):
        """TV style is authenticated and persisted; running games may be saved."""
        ios=code(IOS/"GameLingoTVReceiver.swift")
        model=code(IOS/"GameLingoIOSApp.swift")
        settings=code(IOS/"SettingsHomeView.swift")
        regions=code(IOS/"SubtitleSettingsView.swift")
        patch=code(TOOLS/"patch_tv_iphone.py")
        style=code(TOOLS/"GameLingoTVCaptionStyle.kt")
        self.assertIn("func updateCaptionStyle(color: String, background: String)", ios)
        self.assertIn("let body = \"STYLE", ios)
        self.assertIn("self.updateCaptionStyle(", ios)
        self.assertIn("tvTextColor: tvTextColor.rawValue",model)
        self.assertIn("tvBackground: tvBackground.rawValue",model)
        self.assertIn("if let name = profile.tvTextColor",model)
        self.assertIn("if let name = profile.tvBackground",model)
        self.assertIn('Text("Barva textu na TV")',settings)
        self.assertIn('Picker("Pozadí na TV"',settings)
        self.assertIn('savedProfileMessage',settings)
        self.assertNotIn('disabled: profileName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty\n                        || model.isRunning',settings)
        self.assertIn("if model.isRunning && model.relocateActiveChoices()",regions)
        self.assertIn("GameLingoTVCaptionStyle.kt",patch)
        self.assertIn('"STYLE" -> {',patch)
        self.assertIn("GameLingoTVCaptionStyle.save(c, textColor, background)",patch)
        self.assertIn("PixelFormat.TRANSLUCENT",patch)
        self.assertIn("pod.visibility = if (GameLingoTVCaptionStyle.isDark(this))",patch)
        for item in ('"white"', '"yellow"', '"cyan"', '"green"', '"purple"',
                     '"none"', '"dark"', '"translucent"'):
            self.assertIn(item,style)

    def test_ios_update_offer_uses_game_lingo_design(self):
        home = code(IOS/"GameLingoHome.swift")
        updates = code(IOS/"GameLingoUpdates.swift")
        self.assertNotIn('.alert("Nová verze GameLingo"', home)
        self.assertIn("GameLingoUpdateOffer(version: updates.available", home)
        self.assertIn("accessibilityHidden(screenDimmed || sourcePicker || outputPicker || showUpdateOffer || addDevicePicker || showTranslationPrivacy)", home)
        self.assertIn("guard !model.isRunning, !updates.busy", home)
        self.assertIn("GLNeonPanel(emphasized: true, radius: 24)", updates)
        self.assertIn('GLPrimaryButton(title: "Stáhnout IPA"', updates)
        self.assertIn(".accessibilityAddTraits(.isModal)", updates)

    def test_ios_update_ui_localization(self):
        import re
        updater = code(IOS/"GameLingoUpdates.swift")
        keys = re.findall(r'(?:UpdateFailure|Button|Label|GLInterfaceText.localized)\("([^"]+)"', updater)
        keys += re.findall(r'(?:message|messageDetail) = "([^"]+)"', updater)
        keys += ["Novější verze není dostupná.", "Je dostupná nová verze.", "Stahování zrušeno.", "Stažení se nezdařilo:", "Neznámá chyba.", "Aktualizace", "Nepodepsaná IPA: instalaci a podpis provádíš vlastním nástrojem."]
        for lang in ("en", "sk"):
            catalog = code(IOS/(lang + ".lproj")/"Localizable.strings")
            for key in set(keys):
                if key:
                    self.assertIn(json.dumps(key, ensure_ascii=False) + " = ", catalog)
        self.assertIn("GLInterfaceText.localized(updates.message)", updater)
        self.assertIn("GLInterfaceText.localized($0)", updater)

    def test_android_tv_update_ui_localization(self):
        import re
        updater = code(TOOLS/"GameLingoTVUpdater.kt")
        labels = code(TOOLS/"GameLingoLanguages.kt")
        keys = re.findall(r'tr\(a, "([^"]+)"\)', updater)
        self.assertGreaterEqual(len(set(keys)), 20)
        for key in set(keys):
            self.assertIn(key, json.loads(code(ROOT/"shared/locales/cs.json")))
        for script in ("wire_mobile_update.py", "direct_tv_mode.py"):
            self.assertIn('GameLingoLanguages.ui(activity, "Zkontrolovat aktualizace")', code(TOOLS/script))

    def test_windows_installer_update_requires_consent_and_integrity(self):
        ui = code(ROOT/"windows/GameLingo.Windows/MainWindow.xaml.cs")
        updater = code(ROOT/"windows/GameLingo.Windows/InstalledUpdate.cs")
        core = code(ROOT/"windows/GameLingo.Core/WindowsUpdater.cs")
        self.assertIn("await DownloadInstalledUpdate(updater,update,cts.Token)", ui)
        self.assertIn("MessageBoxImage.Question,MessageBoxResult.No", updater)
        self.assertIn("MessageBoxImage.Warning,MessageBoxResult.No", updater)
        self.assertLess(updater.index("WindowsUpdater.VerifyAsync"), updater.index("Process.Start"))
        self.assertLess(updater.index("Process.Start"), updater.index("Close();"))
        self.assertIn("UseShellExecute=true", updater)
        self.assertIn("Zone.Identifier", core)
        self.assertIn("CryptographicOperations.FixedTimeEquals", core)
        self.assertNotIn("Unblock-File", ui + updater)

    def test_windows_release_distributes_only_installer(self):
        pack = code(ROOT/"windows/package-native-test.ps1")
        ci = code(ROOT/".github/workflows/audit-0.5-ci.yml")
        release = code(ROOT/".github/workflows/publish-gamelingo-current.yml")
        updater = code(ROOT/"windows/GameLingo.Windows/InstalledUpdate.cs")
        for source in (pack, ci, release):
            self.assertNotIn("GameLingo-Windows-x64-TEST.zip", source)
            self.assertIn("GameLingo-Windows-x64-Setup.exe", source)
        self.assertIn("WindowsInstallerProvenance.json", pack)
        self.assertIn("WindowsInstallerProvenance.json", ci)
        self.assertIn("updater.CheckInstalledAsync(CurrentVersion(),token)", updater)
        self.assertNotIn("CheckNativeAsync", updater)

    def test_windows_overlay_exclusion_fallback_is_shared_and_verified(self):
        overlay = code(ROOT/"windows/GameLingo.Windows/Overlay.cs")
        native = code(ROOT/"windows/GameLingo.Windows/Native.cs")
        manual = code(ROOT/"windows/GameLingo.Windows/MainWindow.xaml.cs")
        automatic = code(ROOT/"windows/GameLingo.Windows/AutomaticMode.cs")
        capture = code(ROOT/"windows/GameLingo.Windows/Capture.cs")
        for marker in ("GetWindowDisplayAffinity", "CaptureClean", "window.Hide()", "Native.DwmFlush()", "return Capture.ReadGdi(bounds)", "finally", "window.Show()", "RunCaptureFallbackSmoke()", "WaitForColor"):
            self.assertIn(marker, overlay)
        self.assertIn("SetLastError=true", native)
        self.assertIn("Overlay.Create(p,zone.ReplaceOriginal)", manual)
        self.assertIn("Overlay.Create(profile,profile.ReconstructBackground,true)", automatic)
        self.assertIn("Overlay.CaptureClean(overlays,r)", manual)
        self.assertIn("Overlay.CaptureClean(overlays,bounds)", automatic)
        self.assertIn("cleanFallback||lastVersion!=gpu.FrameVersion", automatic)
        self.assertIn("cleanCapture!=null?cleanCapture(rect)", capture)
        self.assertIn("!string.Equals(line.Text,v.Key.Text", automatic)

    def test_native_update_requires_verified_apk_and_system_installer(self):
        for path in (TOOLS/"GameLingoTVUpdater.kt",
                     ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoTVUpdater.kt",
                     ROOT/"android/mobile/app/src/main/java/cz/titulky/tv/GameLingoTVUpdater.kt"):
            updater = code(path)
            for marker in ("Intent.ACTION_VIEW", "application/vnd.android.package-archive",
                           "Intent.FLAG_GRANT_READ_URI_PERMISSION", "FileProvider.getUriForFile",
                           "hex(digest.digest()) == expectedHash", "signers(archive) == signers(current)",
                           "code(archive) > code(current)", "a.applicationContext.startActivity(intent)",
                           "confirmInstall(a, apk)", "Intent.FLAG_ACTIVITY_NEW_TASK"):
                self.assertIn(marker, updater)
            for marker in ("PackageInstaller.SessionParams", "session.commit(", "GameLingoInstallReceiver"):
                self.assertNotIn(marker, updater)
        for platform in ("tv", "mobile"):
            manifest = code(ROOT/"android"/platform/"app/src/main/AndroidManifest.xml")
            self.assertIn("androidx.core.content.FileProvider", manifest)
            self.assertIn('android:grantUriPermissions="true"', manifest)
            self.assertNotIn("GameLingoInstallReceiver", manifest)

    def test_updater_dialog_theme_is_platform_specific(self):
        shared = code(TOOLS/"GameLingoTVUpdater.kt")
        mobile = code(ROOT/"android/mobile/app/src/main/java/cz/titulky/tv/GameLingoTVUpdater.kt")
        tv = code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoTVUpdater.kt")
        for source in (shared, mobile):
            self.assertNotIn("R.style.GameLingoTVAlert", source)
        self.assertIn("R.style.GameLingoTVAlert", tv)

    def test_about_notices_and_update_installation_guards(self):
        about = code(TOOLS/"GameLingoAbout.kt")
        updater = code(TOOLS/"GameLingoTVUpdater.kt")
        mobile = code(TOOLS/"wire_mobile_update.py")
        packaging = code(TOOLS/"package_license_notices.py")
        self.assertIn("while (start < content.length)", about)
        self.assertIn("content.substring(start, end)", about)
        self.assertIn('link("Historie vydání"', about)
        for name in ("show", "install", "confirmInstall", "download"):
            body = updater.split("fun " + name + "(", 1)[1].split("\n", 4)
            self.assertIn("if (busy())", "\n".join(body[:4]))
        self.assertIn("GameLingoLanguages.translationSettingsBusy()", mobile)
        self.assertIn("Missing bundled project notice:", packaging)

    def test_update_system_installer_and_resume_keep_verified_apk(self):
        for path in (TOOLS/"GameLingoTVUpdater.kt",
                     ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoTVUpdater.kt",
                     ROOT/"android/mobile/app/src/main/java/cz/titulky/tv/GameLingoTVUpdater.kt"):
            source = code(path)
            install = source.split("private fun install(a:", 1)[1].split("private fun pendingPrefs", 1)[0]
            self.assertIn("confirmInstall(a, apk)", install)
            for forbidden in ("canRequestPackageInstalls()", "ACTION_MANAGE_UNKNOWN_APP_SOURCES", "requestInstallPermission"):
                self.assertNotIn(forbidden, source)
            pending = source.split("private fun pendingPrefs", 1)[1].split("private fun confirmInstall", 1)[0]
            for marker in ("pendingApk", "canonicalFile.parentFile == root.canonicalFile",
                           "hashPattern.matches(hash)", "apk.lastModified()", "clearPending(a, apk)",
                           "a.hasWindowFocus()", "HANDED_OFF", "PENDING_CODE", "fun resumePending"):
                self.assertIn(marker, pending)
            self.assertIn('setPositiveButton(tr(a, "Pokračovat"))', pending)
            self.assertIn("confirmInstall(a, apk)", pending)
            self.assertNotIn("if (clearPending(a, apk)) install(a, apk)", pending)
            confirm = source.split("private fun confirmInstall", 1)[1].split("private fun download", 1)[0]
            self.assertNotIn("canRequestPackageInstalls()", confirm)
            self.assertIn("putBoolean(HANDED_OFF, true).commit()", confirm)
            self.assertIn("remove(HANDED_OFF).commit()", confirm)
            self.assertIn("alreadyInstalled", pending)
            download = source.split("private fun download", 1)[1]
            self.assertIn("putString(PENDING, apk.name).putLong(PENDING_CODE, next.code)", download)
            self.assertLess(download.index("hex(digest.digest()) == next.hash"), download.index("putString(PENDING, apk.name)"))
            self.assertNotIn("registerActivityLifecycleCallbacks", source)
            self.assertIn("hex(digest.digest()) == expectedHash", source)
            self.assertIn("cancelled.get()", source)

    def test_update_resume_and_tv_owner_permission_hint(self):
        for platform in ("mobile", "tv"):
            activity = code(TOOLS/"android-resources"/platform/"MainActivity.kt")
            self.assertIn("GameLingoTVUpdater.resumePending(this)", activity)
            self.assertIn("override fun onWindowFocusChanged(hasFocus: Boolean)", activity)
        self.assertIn("appops set --user 0", TV_HOME)

    def test_tv_updater_requires_signed_newer_apk_and_system_consent(self):
        updater = code(TOOLS/"GameLingoTVUpdater.kt")
        wiring = code(TOOLS/"direct_tv_mode.py")
        publisher = code(ROOT/".github/workflows/publish-gamelingo-current.yml")
        for marker in ("code(archive) > code(current)", "archive.packageName == ID",
                       "signers(archive) == setOf(next.cert)", "signers(current) == setOf(next.cert)",
                       "hex(digest.digest()) == next.hash", "confirmInstall(a, apk)",
                       "Intent.ACTION_VIEW", "MAX_APK", "instanceFollowRedirects = false"):
            self.assertIn(marker, updater)
        self.assertIn("GameLingoTVUpdater.checkAtStartup", TV_HOME)
        for marker in ("GameLingoTVUpdater.show",
                       "REQUEST_INSTALL_PACKAGES", "gamelingo-updates/", 'android:exported="false"'):
            self.assertIn(marker, wiring)
        self.assertIn("create_tv_update_manifest.py", publisher)
        self.assertIn("GameLingo-TV-update.json", publisher)
        self.assertIn("GameLingoTVUpdater", code(TOOLS/"verify_tv_ui_apk.py"))

    def test_tv_update_manifest_rejects_wrong_cert_and_package(self):
        import importlib.util
        import tempfile
        spec = importlib.util.spec_from_file_location("tv_update_metadata", TOOLS/"create_tv_update_manifest.py")
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        with tempfile.TemporaryDirectory() as directory:
            apk = Path(directory)/"GameLingo-GoogleTV-v1.2.3-dev-TEST.apk"
            apk.write_bytes(b"test fixture only")
            tag = "v1.2.3-test-abcdef12-r123"
            badging = "package: name='cz.caseycz.gamelingo.tv' versionCode='123' versionName='1.2.3-dev.123-abcdef12'"
            cert = "a"*64
            info = module.metadata(apk,tag,"1.2.3",badging,cert,cert)
            self.assertEqual(info["versionCode"],123)
            self.assertEqual(info["size"],len(b"test fixture only"))
            with self.assertRaises(ValueError):
                module.metadata(apk,tag,"1.2.3",badging,cert,"b"*64)
            with self.assertRaises(ValueError):
                module.metadata(apk,tag,"1.2.3",badging.replace(".tv",".mobile"),cert,cert)

    def test_publisher_verifies_draft_before_exposing_and_cleanup(self):
        workflow = code(ROOT/".github/workflows/publish-gamelingo-current.yml")
        self.assertIn("--draft --prerelease", workflow)
        self.assertIn('gh release upload "$TAG" "release/$name"', workflow)
        self.assertLess(workflow.index('cmp "release/$name" "published/$name"'),
                        workflow.index('gh release edit "$TAG"'))
        self.assertLess(workflow.index('gh release edit "$TAG"'),
                        workflow.index('gh release delete "$old"'))

    def test_release_tag_cleanup_is_conservative_and_preserves_current(self):
        import runpy
        plan = runpy.run_path(str(TOOLS/"cleanup_release_tags.py"))["plan_cleanup"]
        names = ("GameLingo-iOS-v0.5.16-dev-unsigned.ipa",
                 "GameLingo-Android-v0.5.16-dev-TEST.apk",
                 "GameLingo-GoogleTV-v0.5.16-dev-TEST.apk", "SHA256SUMS.txt",
                 "GameLingo-Windows-x64-Setup.exe",
                 "GameLingo-TV-update.json", "GameLingo-Android-update.json",
                 "GameLingo-iOS-update.json")
        current = "v0.5.16-test-446c68ca-r45974974161"
        release = {"tag_name": current, "draft": False,
                   "assets": [{"name": n, "state": "uploaded", "size": 1} for n in names]}
        protected_draft = "v0.5.3-test-abcdef12-r123"
        older = ["v0.5.4-test-6ddf3f16-r45945942215", "v0.5.0-test-81905d9"]
        tags = [current, protected_draft, "v0.5.16-test-abcdef12-r5",
                "v0.5.17-test-abcdef12-r6", "v0.5.1", "custom-test", *older]
        self.assertEqual(plan([release, {"tag_name": protected_draft, "draft": True}], tags),
                         sorted(older))
        self.assertEqual(plan([release], [current]), [])
        for invalid in ([], [release, dict(release, tag_name=older[0])],
                        [dict(release, assets=[])], [dict(release, tag_name="v0.5.16")]):
            with self.assertRaises(ValueError):
                plan(invalid, tags)
        setup = "GameLingo-Windows-x64-Setup.exe"
        archive = {"name": "GameLingo-Windows-x64-TEST.zip", "state": "uploaded", "size": 1}
        without_setup = [a for a in release["assets"] if a["name"] != setup]
        for assets in (without_setup, without_setup + [archive],
                       release["assets"] + [archive],
                       release["assets"] + [release["assets"][0]],
                       [dict(a, size=0) if a["name"] == setup else a for a in release["assets"]],
                       [dict(a, state="new") if a["name"] == setup else a for a in release["assets"]]):
            with self.assertRaises(ValueError):
                plan([dict(release, assets=assets)], tags)
        with self.assertRaises(ValueError):
            plan([release], older)
        workflow = code(ROOT/".github/workflows/publish-gamelingo-current.yml")
        self.assertNotIn("cleanup_only", workflow)
        self.assertIn("workflow_dispatch:\n", workflow)
        self.assertIn("needs: release", workflow)
        self.assertIn("needs.release.result == 'success'", workflow)
        self.assertIn("github.ref == 'refs/heads/Master'", workflow)
        self.assertIn("gh api --paginate --slurp", workflow)
        self.assertIn('gh api --method DELETE "repos/$REPO/git/refs/tags/$old"', workflow)
        self.assertLess(workflow.index("python3 tools/cleanup_release_tags.py releases.json"),
                        workflow.index('gh api --method DELETE "repos/$REPO/git/refs/tags/$old"'))

    def test_tv_pairing_ui_matches_encrypted_protocol_and_saved_device_removal(self):
        ios = code(IOS/"GameLingoTVSetupScreen.swift")
        android = code(TOOLS/"GameLingoTVPairing.kt")
        panel = code(IOS/"GameLingoDevicesPanel.swift")
        receiver = code(IOS/"GameLingoTVReceiver.swift")
        for source in (ios, android):
            self.assertIn("Text titulků na spárovanou TV se šifruje.", source)
            self.assertNotIn("Titulky jsou podepsané, ne šifrované.", source)
        self.assertNotIn("Použij šest číslic z televize.", ios)
        self.assertIn("disabled: isRunning || !tv.receiverPaired || !tv.receiverConnected", ios)
        self.assertIn("model.tv.forgetReceiver(at: record.ipAddress)", panel)
        self.assertIn("ReceiverSecretStore.remove(target)", receiver)
        self.assertIn("Přístup telefonu odvolej také na TV.", panel)

    def test_build_and_publish_workflows_preserve_signing_and_validation(self):
        folder = ROOT/".github/workflows"
        workflow = code(folder/"audit-0.5-ci.yml")
        publisher = code(folder/"publish-gamelingo-current.yml")
        self.assertEqual({p.name for p in folder.glob("*.yml")},
                         {"audit-0.5-ci.yml", "publish-gamelingo-current.yml"})
        self.assertFalse((TOOLS/"chiaki_16kb_candidate.py").exists())
        for platform in ("TV", "MOBILE"):
            for suffix in ("KEYSTORE_B64", "KEYSTORE_PASSWORD"):
                name = f"GAMELINGO_{platform}_{suffix}"
                self.assertEqual(workflow.count(name + ": ${{ secrets." + name + " }}"), 1)
        self.assertEqual(workflow.count("Persistent APK signing secrets missing ("), 2)
        self.assertNotIn("require_permanent_signing", workflow)
        self.assertNotIn("REQUIRE_PERMANENT_SIGNING", workflow)
        self.assertNotIn("temporary debug signature", workflow)
        for platform in ("TV", "MOBILE"):
            self.assertIn(f'[[ -z "$GAMELINGO_{platform}_KEYSTORE_B64" || -z "$GAMELINGO_{platform}_KEYSTORE_PASSWORD" ]]', workflow)
        self.assertEqual(workflow.count('test "$cert" = '), 3)
        self.assertIn("workflow_dispatch:\n", workflow)
        self.assertNotIn("uses: ./.github/workflows/", workflow)
        self.assertIn("verify_tv_navigation.py upstream", workflow)
        self.assertIn("needs: [ios, android_mobile, google_tv]", workflow)
        self.assertIn("needs: [scope, quick]", workflow)
        self.assertEqual(workflow.count("needs: [scope, quick, ps_native_rebuild]"), 2)
        for platform in ("ios", "android", "tv", "windows"):
            self.assertIn(f"needs.scope.outputs.{platform} == 'true'", workflow)
        self.assertIn("-f platform=all -f release_request=", publisher)
        self.assertIn("-dev-four-platforms", publisher)
        self.assertNotIn("feature/independence", workflow.split("  push:", 1)[1].split("  pull_request:", 1)[0])
        self.assertGreaterEqual(workflow.count("github.event_name != 'pull_request'"), 5)
        self.assertIn("needs: [scope, run_link, quick, package, all_four]", workflow)
        self.assertIn("needs: [package, windows_native]", workflow)
        self.assertIn("GameLingo-v${{ env.GAMELINGO_VERSION }}-dev-four-platforms", workflow)
        self.assertNotIn("translumo-patches/prepare.py", workflow)
        self.assertIn("actions/workflows/audit-0.5-ci.yml/runs", publisher)

    def test_czech_workflow_titles_preserve_release_correlation(self):
        workflow = code(ROOT/".github/workflows/audit-0.5-ci.yml")
        publisher = code(ROOT/".github/workflows/publish-gamelingo-current.yml")
        self.assertIn("name: GameLingo · Kompletní test a sestavení", workflow)
        self.assertIn("name: GameLingo · Publikování vydání", publisher)
        self.assertIn("format('Sestavení pro vydání {0}', inputs.release_request)", workflow)
        self.assertIn('--arg title "Sestavení pro vydání $RELEASE_REQUEST"', publisher)
        self.assertIn("select(.display_title == $title)", publisher)

    def test_batched_platform_workflow_and_release_timeout(self):
        folder = ROOT/".github/workflows"
        workflow = code(folder/"audit-0.5-ci.yml")
        publisher = code(folder/"publish-gamelingo-current.yml")
        push = workflow.split("  push:", 1)[1].split("  pull_request:", 1)[0]
        self.assertIn("- Master", push)
        self.assertNotIn("test/**", push)
        self.assertNotIn("fix/ps-16kb", push)
        self.assertIn("format('manual-{0}', github.run_id)", workflow)
        self.assertIn("cancel-in-progress: ${{ github.event_name != 'workflow_dispatch' }}", workflow)
        quick = workflow.split("  quick:", 1)[1].split("  ps_native_rebuild:", 1)[0]
        self.assertIn("Společné regresní testy zdrojového kódu", quick)
        self.assertNotIn("if: needs.scope.outputs.mobile", quick)
        windows = workflow.split("  windows_native:", 1)[1].split("  all_four:", 1)[0]
        self.assertIn("needs: [scope, quick]", windows)
        for title in ("Sestavení samostatné aplikace WPF",
                      "Zobrazení skutečného okna a vytvoření porovnávacího snímku",
                      "Vytvoření samostatného testovacího instalátoru Windows x64",
                      "Uložení otestovaného vývojového balíčku"):
            self.assertIn("- name: " + title + "\n        if: github.event_name != 'pull_request' || github.event.pull_request.head.repo.full_name == github.repository", windows)
        self.assertIn("timeout-minutes: 220", publisher)
        self.assertIn("seq 1 360", publisher)
        self.assertIn("--jq '.status')\" = completed", publisher)

    def test_updater_discards_obsolete_share_link_and_bounds_metadata_reads(self):
        ios = code(IOS/"GameLingoUpdates.swift")
        check = ios.split("func check(passive:", 1)[1].split("func download()", 1)[0]
        self.assertIn("candidate?.metadata.sha256 != result?.metadata.sha256", check)
        self.assertIn("candidate?.metadata.file != result?.metadata.file", check)
        self.assertLess(check.index("downloaded = nil"), check.index("candidate = result"))
        self.assertIn("self.downloadGeneration == generation", ios)
        self.assertIn("max(self.progress, min(1,", ios)
        android = code(TOOLS/"GameLingoTVUpdater.kt")
        metadata = android.split("private fun json(", 1)[1].split("private fun asset(", 1)[0]
        self.assertEqual(metadata.count("SystemClock.elapsedRealtime() - started < 30000L"), 2)
        self.assertIn("out.size() + n <= limit", metadata)

    def test_ocr_preprocessor_is_packaged_and_tested_on_all_platforms(self):
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        workflow = code(ROOT/".github/workflows/audit-0.5-ci.yml")
        self.assertIn('folder/"GameLingoOCRPreprocessor.kt"', wiring)
        self.assertIn('unit_dir/"GameLingoOCRPreprocessorTest.kt"', wiring)
        self.assertIn("GameLingoOCRPreprocessor.swift tests/OCRPreprocessorTests.swift", workflow)
        self.assertEqual(workflow.count("--tests 'cz.caseycz.gamelingo.GameLingoOCRPreprocessorTest'"), 2)

    def test_android_ci_executes_all_game_lingo_jvm_test_classes(self):
        workflow = code(ROOT/".github/workflows/audit-0.5-ci.yml")
        mobile = workflow.split("name: Nativní regresní testy pro Android telefon", 1)[1].split("name: Ověření identity mobilní aplikace Android", 1)[0]
        tv = workflow.split("name: Nativní regresní testy pro Google TV", 1)[1].split("name: Kompilace testů úložiště klíčů přijímače pro zařízení", 1)[0]
        # Device/instrumentation tests are not JVM tests; the zone packet is TV-only.
        device_only = {"GameLingoTranslationCacheTest", "IPhoneTVPairingKeystoreTest"}
        shared = {path.stem for path in TOOLS.glob("GameLingo*Test.kt")} - device_only - {"GameLingoZonePacketTest"}
        for name in shared:
            self.assertIn("--tests 'cz.caseycz.gamelingo." + name + "'", mobile)
            self.assertIn("--tests 'cz.caseycz.gamelingo." + name + "'", tv)
        self.assertNotIn("GameLingoZonePacketTest", mobile)
        self.assertIn("--tests 'cz.caseycz.gamelingo.GameLingoZonePacketTest'", tv)

    def test_mobile_and_ios_updates_share_release_contract(self):
        import runpy
        import tempfile
        import zipfile
        import plistlib
        android = code(TOOLS/"wire_mobile_update.py")
        self.assertIn("GameLingoTVUpdater.kt", android)
        self.assertIn("cz.caseycz.gamelingo.mobile", android)
        self.assertIn("GameLingo-Android-update.json", android)
        self.assertIn("patch_mobile_update(folder)", code(TOOLS/"wire_gamelingo_languages.py"))
        self.assertIn("GAMELINGO_MOBILE_KEYSTORE_B64", code(ROOT/".github/workflows/audit-0.5-ci.yml"))
        publish = code(ROOT/".github/workflows/publish-gamelingo-current.yml")
        self.assertIn("GameLingo-iOS-update.json", publish)
        self.assertIn("GameLingo-Android-update.json", publish)
        ios = code(IOS/"GameLingoUpdates.swift")
        self.assertIn("actual == update.metadata.sha256", ios)
        self.assertIn("manifest.versionCode > build", ios)
        self.assertIn("ShareLink(item: file)", ios)
        self.assertIn("updates.checkAtStartup()", code(IOS/"GameLingoHome.swift"))
        metadata = runpy.run_path(str(TOOLS/"create_ios_update_manifest.py"))["metadata"]
        with tempfile.TemporaryDirectory() as tmp:
            ipa = Path(tmp)/"GameLingo-iOS-v1.2.3-dev-unsigned.ipa"
            tag = "v1.2.3-test-abcdef12-r123"
            with zipfile.ZipFile(ipa, "w") as archive:
                archive.writestr("Payload/Test.app/Info.plist", plistlib.dumps({
                    "CFBundleIdentifier": "cz.caseycz.gamelingo.ios",
                    "CFBundleShortVersionString": "1.2.3", "CFBundleVersion": "7"}))
            manifest = metadata(ipa,tag,"1.2.3",7)
            self.assertEqual(manifest["versionCode"],7)
            self.assertEqual(manifest["size"],ipa.stat().st_size)
            with self.assertRaises(ValueError):
                metadata(ipa,tag,"1.2.3",8)
            with self.assertRaises(ValueError):
                metadata(ipa,tag,"1.2.4",7)
            apk = Path(tmp)/"GameLingo-Android-v1.2.3-dev-TEST.apk"
            apk.write_bytes(b"mobile fixture")
            apk_metadata = runpy.run_path(str(TOOLS/"create_tv_update_manifest.py"))["metadata"]
            badging = "package: name='cz.caseycz.gamelingo.mobile' versionCode='123' versionName='1.2.3-dev.123-abcdef12'"
            cert = "a"*64
            self.assertEqual(apk_metadata(apk,tag,"1.2.3",badging,cert,cert,"mobile")["package"],"cz.caseycz.gamelingo.mobile")
            with self.assertRaises(ValueError):
                apk_metadata(apk,tag,"1.2.3",badging,cert,"b"*64,"mobile")

    def test_tv_remote_control_and_receiver_modes(self):
        tv=code(TOOLS/"GameLingoTVUi.kt")
        for marker in ("nextFocusRightId", "nextFocusLeftId",
                       "Překlad z telefonu", "Přímo na TV",
                       "permissionAction.nextFocusDownId = dlazdiceTel.id",
                       "if (povolitBtn != null) povolitBtn?.requestFocus()",
                       "GameLingoTVUi.tile(",
                       "GameLingoTVSettings.show(this,"):
            self.assertIn(marker,TV_HOME)
        for marker in ("isFocusable = true", "setOnFocusChangeListener",
                       "showWelcome(", "Jazyk hry", "Jazyk překladu",
                       "showSettings(", "R.drawable.gamelingo_xbox",
                       "R.drawable.gamelingo_playstation"):
            self.assertIn(marker,tv)
        for marker in ("IPhoneTVPairing.startCode()", "PrijemService.statistikaPrijmu()",
                       "zpetNaVyber()", "GameLingoTVUi.action("):
            self.assertIn(marker,TV_HOME)
        self.assertIn("GameLingoTVUi.showWelcome(this@MainActivity)",TV_HOME)

    def test_shared_controls_preserve_phone_scale_and_tv_cards_can_grow(self):
        ui = code(TOOLS/"GameLingoTVUi.kt")
        settings = code(TOOLS/"GameLingoTVSettings.kt")
        self.assertIn("textSize = size * menuScale(a)", ui)
        self.assertIn("textSize = 18f * menuScale(a)", ui)
        self.assertIn("minimumHeight = if (isTV(a)) dp(a, 59) else GameLingoVisualKit.dp(a, 48)", ui)
        self.assertIn("cards.chunked(3)", settings)
        self.assertIn("card.minimumHeight = d(a, 110)", settings)
        self.assertIn("rows.addView(row, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)", settings)
        self.assertNotIn("rows.addView(row, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, d(a, 110))", settings)

    def test_tv_audit_followup_has_reachable_controls_and_binary_gate(self):
        settings = code(TOOLS/"GameLingoTVSettings.kt")
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        fit = code(TOOLS/"GameLingoTVFit.kt")
        for value in ("GameLingoTVFit(this, obsah)", "GameLingoQRDisplay.bitmap", "paticka.addView(prijemDiag", "versionName"):
            self.assertIn(value, TV_HOME)
        self.assertIn("cards.chunked(3)", settings)
        self.assertIn("GameLingoTVCaptionStyle.show", settings)
        self.assertIn("GameLingoTVProfiles.show", settings)
        self.assertIn("GameLingoTVSettings.show(this,", TV_HOME)
        self.assertIn("GameLingoScreenTranslationService.open(this)", TV_HOME)
        self.assertIn("createScreenCaptureIntent", capture)
        self.assertIn("registerCallback", capture)
        self.assertNotIn("FLAG_SECURE", capture)
        self.assertIn("content.scaleX=factor", fit)
        self.assertIn("GITHUB_RUN_NUMBER", code(TOOLS/"brand_android.py"))
        self.assertIn("verify_tv_ui_apk.py", code(TOOLS.parent/".github/workflows/audit-0.5-ci.yml"))

    def test_tv_projection_waits_for_typed_foreground_and_success_before_background(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        activity = capture.split("class GameLingoScreenTranslationService", 1)[0]
        session = activity.split("private fun startSession", 1)[1]
        self.assertNotIn("OverlayService.spust", session)
        self.assertNotIn("moveTaskToBack", session)
        self.assertIn("GameLingoScreenTranslationService.running ->", activity)
        self.assertIn("GameLingoScreenTranslationService.startupFailed ->", activity)
        consent = activity.split("private fun requestCaptureConsent()", 1)[1].split("private fun startSession", 1)[0]
        self.assertIn("startActivityForResult(manager.createScreenCaptureIntent(), 9231)", consent)
        self.assertIn('if (requestCode != 9231 || phase != "system") return', consent)
        self.assertIn('if (resultCode == RESULT_OK && data != null) startSession(data)', consent)
        self.assertIn('else showFailure("Snímání nebylo povoleno")', consent)
        self.assertIn('showFailure("Dialog snímání: " + e.javaClass.simpleName)', consent)
        self.assertIn("onSaveInstanceState", activity)
        self.assertIn("!isChangingConfigurations", activity)
        self.assertIn("showFailure(GameLingoScreenTranslationService.status)", activity)
        self.assertIn("GameLingoScreenTranslationService.resetDiagnostics()", activity)
        actual = code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoScreenTranslationService.kt")
        self.assertEqual(activity, actual.split("class GameLingoScreenTranslationService", 1)[0])

        service = capture.split("class GameLingoScreenTranslationService", 1)[1]
        self.assertLess(service.index("notification()", service.index("starting = true")), service.index("ui.postDelayed(task, 500L)"))
        self.assertIn("foregroundServiceType", service)
        start = service.split("private fun beginCapture", 1)[1].split("private fun failStartup", 1)[0]
        self.assertLess(start.index("getMediaProjection"), start.index("createVirtualDisplay"))
        self.assertLess(start.index("createVirtualDisplay"), start.index("OverlayService.spust"))
        self.assertIn("pendingStart?.let", service)
        self.assertIn("FOREGROUND_SERVICE_MEDIA_PROJECTION", code(TOOLS/"direct_tv_mode.py"))

    def test_standalone_tv_ocr_and_translation_are_independent_and_menu_filtered(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        wiring = code(TOOLS/"direct_tv_mode.py")
        self.assertIn("prectiPosledniTitulek(cropped, hotovo", capture)
        self.assertIn("standaloneScreen = true", capture)
        self.assertIn("if (!paused && !ocrBusy && !capturePending && wantFrame.get() == 0 && ocr?.ready() == true)", capture)
        actual = code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoScreenTranslationService.kt")
        self.assertIn("if (!paused && !ocrBusy && !capturePending && wantFrame.get() == 0 && ocr?.ready() == true)", actual)
        self.assertIn("translationBusy", capture)
        self.assertIn("value == candidate", capture)
        self.assertIn("Starý výsledek zahozen", capture)
        self.assertIn("coverOriginal = settings.prekryvat", capture)
        self.assertIn("getRealMetrics(metrics)", capture)
        self.assertIn("kusy.size > 8", wiring)
        self.assertIn("kod == sourceLanguage", wiring)
        self.assertNotIn("fun prectiSamostatnyTitulek", wiring)
        self.assertIn("lastOcrMs", capture)
        self.assertIn("lastTranslationMs", capture)

    def test_standalone_tv_reuses_all_four_profile_regions(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        layout = code(TOOLS/"GameLingoDirectTVLayout.kt")
        profiles = code(TOOLS/"GameLingoTVProfiles.kt")
        for marker in ("GameLingoDirectTVLayout.blue(this)", "GameLingoDirectTVLayout.green(this)",
                       "GameLingoDirectTVLayout.yellow(this)", "GameLingoDirectTVLayout.orange(this)",
                       "Volby.zapnuto", "Volby.rezimText", "prectiVolby(cropped", "ACTION_SET_VOLBY",
                       "GameLingoTVProfiles.chooseForStart(a)", "if (yellow) yellowRoi else roi"):
            self.assertIn(marker, capture)
        chooser = profiles.split("fun chooseForStart(", 1)[1].split("fun saveCurrent(", 1)[0]
        self.assertIn("names.getOrNull(index - 1)", chooser)
        self.assertIn("val items = all(a) ?: run { profileError(a); return }", chooser)
        self.assertIn("all(a)?.optJSONObject(it)", chooser)
        self.assertIn("name != null && profile != null && restore(a, profile)", chooser)
        self.assertIn("restore(a, profile)", chooser)
        self.assertNotIn("getJSONObject(", chooser)
        self.assertIn("if (busy()) return@select", chooser)
        self.assertIn("fun greenBounds", layout)
        self.assertIn("wantFrame.getAndSet(0)", capture)
        self.assertIn("yellowEpoch", capture)
        self.assertIn("GameLingoTVProfiles.chooseForStart(this)", TV_HOME)
        self.assertIn("suppressStandaloneCapture(true)", capture)
        self.assertIn("settings.casPribehuProcenta", capture)
        self.assertIn("PribehovaRelace(", capture)
        self.assertIn("shownUntil", capture)

    def test_tv_uses_shared_mobile_settings_and_persists_layout_locks(self):
        tv = code(TOOLS/"GameLingoTVSettings.kt")
        settings = code(TOOLS/"GameLingoSettings.kt")
        profiles = code(TOOLS/"GameLingoTVProfiles.kt")
        layout = code(TOOLS/"GameLingoDirectTVLayout.kt")
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        self.assertIn("GameLingoOCRSettings.show(a)", tv)
        self.assertIn("GameLingoSettings.showTranslation(a", tv)
        for marker in ("settings.napovedy", "settings.prekryvat", "settings.casPribehuProcenta",
                       "Volby.rezimText", "OblastTitulku.rucne"):
            self.assertIn(marker, settings)
        for marker in ("blueLocked", "yellowLocked", "greenLocked", "orangeLocked"):
            self.assertIn(marker, profiles)
        self.assertIn("Obnovit oblast", layout)
        self.assertIn("GameLingoTVProfiles.saveCurrent(a)",layout)
        self.assertIn("fun saveCurrent",profiles)
        for marker in ("KEYCODE_DPAD_LEFT", "KEYCODE_DPAD_CENTER", "TYPE_APPLICATION_OVERLAY", "FLAG_NOT_TOUCHABLE", "Uložit do profilu", "removePreview()", "30000L"):
            self.assertIn(marker, layout)
        self.assertIn("GameLingoOCRConfig.expandSearch", capture)
        self.assertIn("blockedHome", capture)
        self.assertIn("clearHint()", capture)

    def test_tv_help_has_single_focus_style_and_fullscreen_destination(self):
        help_ui=code(TOOLS/"GameLingoHelp.kt")
        self.assertIn("fun layout(activity: Activity",help_ui)
        self.assertIn("GameLingoTVUi.panel(activity,focused)",help_ui)
        self.assertIn("setOnFocusChangeListener",help_ui)
        self.assertIn('GameLingoTVUi.page(activity,GameLingoLanguages.ui(activity, "Nápověda") + " · " + title',help_ui)
        self.assertIn('GameLingoTVUi.header(a, heading, back, help)',code(TOOLS/"GameLingoTVSettings.kt"))
        self.assertIn('helpTopic = "ocr"',code(TOOLS/"GameLingoOCRSettings.kt"))
        self.assertIn("GameLingoTVUi.header(a, GameLingoTVUi.title",code(TOOLS/"GameLingoDirectTVLayout.kt"))
        self.assertIn("Independent help glyph",code(TOOLS/"audit_tv_ui.py"))

    def test_tv_receiver_and_editor_fixed_header_and_separate_stop(self):
        editor = code(TOOLS/"GameLingoDirectTVLayout.kt")
        self.assertIn('GameLingoTVUi.header(this, logo, zastav, GameLingoHelp.button(this, "tv"))',TV_HOME)
        self.assertNotIn("paticka.addView(zastav)",TV_HOME)
        self.assertIn("paticka.addView(zastavPrijem)", TV_HOME)
        self.assertIn('val cancel = button("Zrušit"){dialog.dismiss()}',editor)
        self.assertIn("GameLingoTVUi.header(activity, heading, back",code(TOOLS/"GameLingoFirstRun.kt"))

    def test_profile_confirmation_and_glossary_list_lifecycle(self):
        ios = code(IOS/"SettingsHomeView.swift")
        model = code(IOS/"GameLingoIOSApp.swift")
        tv = code(TOOLS/"GameLingoTVProfiles.kt")
        glossary = code(TOOLS/"GameLingoGlossaryUi.kt")
        self.assertIn('pendingOverwrite = existing.name', ios)
        self.assertIn('pendingDeletion = profile', ios)
        self.assertIn('.alert("Přepsat profil"', ios)
        self.assertIn('.alert("Smazat profil"', ios)
        self.assertIn('name.utf16.count <= 64', model)
        self.assertIn('name.length > 64', tv)
        self.assertNotIn('input.text.toString().trim().take(64)', tv)
        self.assertNotIn('GameLingoGlossaryUi.edit(a,name){activateGlossary(a,name)}', tv)
        self.assertIn('fun refresh() { page?.dismiss(); show(a) }', glossary)
        self.assertIn('it.equals(value, ignoreCase = true)', glossary)
        self.assertNotIn('page?.dismiss();choose(index)', glossary)

    def test_automatic_conflict_grace_and_unchanged_frame_readback(self):
        android = code(TOOLS/"GameLingoAutomaticTracker.kt")
        ios = code(IOS/"AutomaticBlockTracker.swift")
        self.assertIn("now-since < 3000L", android)
        self.assertIn("now - since < 3.0", ios)
        capture = code(ROOT/"windows/GameLingo.Windows/DesktopGpuCapture.cs")
        self.assertLess(capture.index("if(knownVersion==FrameVersion)"), capture.index("context!.CopySubresourceRegion"))
        runtime = code(ROOT/"windows/GameLingo.Windows/AutomaticMode.cs")
        self.assertIn("gpu.Read(bounds,retainedFrame==null?-1:lastVersion,out unchanged)", runtime)
        self.assertIn("bool unchanged=false;", runtime)
        self.assertIn("retainedFrame?.Dispose();retainedFrame=null;", runtime)

    def test_profile_storage_blocks_corrupt_replacement(self):
        model = code(IOS/"GameLingoIOSApp.swift")
        self.assertIn("guard gameProfileStorageValid else { return false }", model)
        self.assertIn("if gameProfileStorageValid, let data", model)
        tv = code(TOOLS/"GameLingoTVProfiles.kt")
        self.assertNotIn("getOrDefault(JSONObject())", tv)
        self.assertIn("val latest=all(a) ?: run", tv)
        self.assertIn('putString("profiles",latest.toString()).commit()', tv)
        mobile = code(TOOLS/"GameLingoProfiles.kt")
        self.assertIn("snapshot(activity,settings).toString()).commit()", mobile)
        self.assertIn("readable(saved.all[name]) == null", mobile)
        self.assertIn("GameSubtitleProfile.decodeStore(data)", model)
        self.assertIn("validGeometry(latest.getJSONObject(name))", tv)
        for config in (code(TOOLS/"GameLingoAutomaticConfig.kt"), code(ROOT/"android/tv/app/src/main/java/cz/titulky/tv/GameLingoAutomaticConfig.kt")):
            self.assertIn("decode(raw.toString())?.size == raw.length()", config)
            self.assertIn("if (!validProfile(data)) return false", config)
        for platform in ("mobile", "tv"):
            ui = code(ROOT/"android"/platform/"app/src/main/java/cz/titulky/tv/GameLingoTVUi.kt")
            self.assertIn("value: Int): Boolean {", ui)
            self.assertIn(".putInt(MENU_PERCENT, value).commit()", ui)
        glossary = code(TOOLS/"GameLingoGlossaryStore.kt")
        self.assertIn("return ok", glossary)
        self.assertNotIn(".toString()).apply()", glossary)

    def test_tv_profile_cancel_keeps_parent_and_editor_returns_to_list(self):
        source = code(TOOLS/"GameLingoTVProfiles.kt")
        lane = source.split("fun show(a: Activity, onApplied:",1)[1]
        self.assertNotIn("page?.dismiss()\n                    when(action)",lane)
        self.assertIn("all(a)?.optJSONObject(name)",lane)
        self.assertIn('onClose = { if (!a.isFinishing && !a.isDestroyed) { onApplied(); show(a, onApplied) } }',source)
        self.assertIn("GameLingoGlossaryUi.edit(a,name){page?.dismiss();show(a, onApplied)}",lane)

    def test_tv_fullscreen_pages_and_global_dialog_theme(self):
        ui=code(TOOLS/"GameLingoTVUi.kt")
        wiring=code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("fun page(a: Activity",ui)
        for module in ("GameLingoTVCaptionStyle.kt","GameLingoHistoryUi.kt","GameLingoTVSettings.kt","GameLingoTranslationCache.kt"):
            self.assertIn("GameLingoTVUi.page(a",code(TOOLS/module))
        for marker in ("install_tv_theme(root)","GameLingoTVTheme","GameLingoTVAlert","state_focused","gamelingo_tv_focus"):
            self.assertIn(marker,wiring)
        self.assertIn('GameLingoTVUi.mountPage(activity, dialog, tr("Překlad"), content, helpTopic = "translation")',code(TOOLS/"GameLingoSettings.kt"))

    def test_tv_diagnostics_distinguishes_stopped_resources_from_last_session_counters(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        service = capture.split("class GameLingoScreenTranslationService",1)[1]
        cleanup = service.split("override fun onDestroy()",1)[1].split("companion object",1)[0]
        for marker in ("releaseDisplay.isSuccess", "releaseProjection.isSuccess",
                       "stopForeground(STOP_FOREGROUND_REMOVE)", "stopForegroundResult.isSuccess"):
            self.assertIn(marker, cleanup)
        self.assertIn("reportView.text = report(a)", service)
        self.assertIn("reportView.removeCallbacks(reportRefresh)", service)

    def test_tv_diagnostic_display_localizes_without_rewriting_capture_state(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        settings = code(TOOLS/"GameLingoTVSettings.kt")
        languages = code(TOOLS/"GameLingoLanguages.kt")
        self.assertIn('localizedStatus(a, GameLingoScreenTranslationService.status)', settings)
        self.assertIn('reportView.text = report(a)', capture)
        self.assertIn('status.startsWith("Systém ukončil")', capture)
        self.assertIn('foregroundState.startsWith("Aktivní")', capture)
        self.assertIn('if (lastRaw.isNotBlank()) "\\nOCR: $lastRaw"', capture)
        for key in ("Samostatný překlad TV", "Diagnostika TV", "Čekám na první snímek", "Přijaté snímky:"):
            self.assertIn(key, json.loads(code(ROOT/"shared/locales/cs.json")))

    def test_tv_standalone_requires_consent_and_uses_only_ocr(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        wiring = code(TOOLS/"direct_tv_mode.py")
        self.assertFalse((TOOLS/"GameLingoSubtitleAccessibility.kt").exists())
        for forbidden in ("takeScreenshot(", "dispatchGesture(", "performAction(", "AudioRecord", "RECORD_AUDIO",
                          "GameLingoSubtitleAccessibility", "Pouze text titulků"):
            self.assertNotIn(forbidden, capture)
        for marker in ("resultCode == RESULT_OK", "HandlerThread", "setOnImageAvailableListener",
                       "acquireLatestImage", "finally { image.close() }", "plane.rowStride",
                       "received.incrementAndGet()", "decoded.incrementAndGet()", "ticket == epoch",
                       "Spustit překlad TV", "Diagnostika samostatného OCR", "Test překryvu"):
            self.assertIn(marker, capture)
        for marker in ("ACTION_TEST_OVERLAY", "ACTION_STOP_TEST_OVERLAY", 'showText("Testovací titulek", 0L)',
                       "TYPE_APPLICATION_OVERLAY", "FLAG_NOT_TOUCHABLE", "recordOverlayTest"):
            self.assertIn(marker, wiring)
        self.assertNotIn("android.permission.BIND_ACCESSIBILITY_SERVICE", wiring)
        self.assertIn('android:foregroundServiceType="mediaProjection"', wiring)
        self.assertIn("GameLingoScreenTranslationService.running ||", wiring)
        self.assertIn("Obsolete accessibility implementation included", code(TOOLS/"verify_tv_ui_apk.py"))

    def test_tv_home_only_shows_real_saved_consoles_and_does_not_redirect(self):
        for marker in ("GameLingoPlayStationConsoles.list(this)", "consoleCards.isNotEmpty()",
                       "Zatím nemáš přidanou žádnou konzoli.", "it.first !in hiddenXboxIds",
                       "else if (PrijemService.bezi) ukazPrijem() else hratSTelefonem()"):
            self.assertIn(marker,TV_HOME)
        self.assertIn("Active phone reception stays in the background",TV_HOME)
        self.assertNotIn("Přidat PlayStation a spárovat osmimístným PINem",TV_HOME)

    def test_mobile_onboarding_resume_and_real_source_selection(self):
        first = code(TOOLS/"GameLingoFirstRun.kt")
        center = code(TOOLS/"GameLingoDeviceCenter.kt")
        self.assertIn('savedChoices.getInt("step", 0)', first)
        self.assertIn("activeDialog?.isShowing", first)
        self.assertIn("if (telefon && !GameLingoFirstRun.completed(this)) ui.post", MOBILE_HOME)
        self.assertIn("store.zapamatujVyber(candidate.id)", first)
        self.assertIn("RemotePlayService.preferXbox(this)", MOBILE_HOME)
        self.assertIn('RemotePlayService.prepni(this, primaryFamily == "Xbox")', MOBILE_HOME)
        self.assertIn("RemotePlayService.prepni(c, false)", center)
        self.assertIn("RemotePlayService.prepni(c, true)", center)
        self.assertIn("translationLanguageEditable", code(TOOLS/"GameLingoLanguages.kt"))

    def test_mobile_tv_manual_pairing_and_forget_without_delete(self):
        center = code(TOOLS/"GameLingoDeviceCenter.kt")
        self.assertIn('TvProfil("manual:" + ip', center)
        self.assertIn('android.util.Patterns.IP_ADDRESS.matcher(ip).matches()', center)
        unpair = center.split("pinSupported && option == 4", 1)[1].split("} else {", 1)[0]
        self.assertIn("GameLingoTVPairing.forget(c, tv.ip)", unpair)
        self.assertNotIn("tvStore.odeber", unpair)
        preview = center.split("private fun showTestCaption", 1)[1].split("/** Shared content", 1)[0]
        self.assertIn("GameLingoTVPairing.verify(c, tv)", preview)
        self.assertIn("Propojeni.Vysilac.ukazka(sample)", preview)
        self.assertIn("RemotePlayService.aktivni", preview)

    def test_mobile_and_tv_device_rename_share_actions(self):
        center = code(TOOLS/"GameLingoDeviceCenter.kt")
        self.assertNotIn('if(tenFoot) arrayOf(GameLingoLanguages.ui(c, "Použít")', center)
        self.assertIn('rename(c,"ps",ps.ip,ps.name)', center)
        self.assertIn('rename(c,"xbox",xbox.id,xbox.jmeno)', center)
        self.assertIn("bytes.size != 8", MOBILE_HOME)
        self.assertIn("android.util.Base64.encodeToString(bytes", MOBILE_HOME)

    def test_android_playstation_registration_and_login_pin(self):
        wiring = code(TOOLS/"wire_android_devices.py")
        prompt = code(TOOLS/"GameLingoPSLoginPIN.kt")
        for screen in (MOBILE_HOME, TV_HOME):
            for marker in ("psHost", "psType", "psName", "consoleName, ip",
                           "GameLingoPSLoginPIN.resume(this)", "GameLingoPSLoginPIN.pause(this)"):
                self.assertIn(marker, screen)
        for marker in ("requesting.setLoginPin(pin)", "session === requesting", "GameLingoPSLoginPIN.clear(this)"):
            self.assertIn(marker, wiring)
        self.assertIn("InputFilter.LengthFilter(4)", prompt)
        self.assertIn("isSaveEnabled = false", prompt)
        self.assertIn("pending !== request", prompt)
        self.assertIn("field?.text?.clear()", prompt)

    def test_mobile_console_uses_shared_timing_and_ocr_presets(self):
        settings = code(TOOLS/"GameLingoSettings.kt")
        ocr = code(TOOLS/"GameLingoOCRSettings.kt")
        profile = code(TOOLS/"GameLingoProfiles.kt")
        direct = code(TOOLS/"direct_tv_mode.py")
        self.assertNotIn('if(television) {\n            add(row(activity,"Pevná doba titulku"', settings)
        self.assertNotIn('if(GameLingoTVUi.isTV(activity)) {\n            action("Výchozí oblast"', ocr)
        for key in ("autoRegion", "fixedTiming", "seconds", "skipOld", "maxAge"):
            self.assertIn('put("' + key + '"', profile)
            self.assertIn('data.opt', profile)
        self.assertIn('GameLingoOCRConfig.saveTiming(c,', profile)
        self.assertIn('} else GameLingoOCRConfig.preset(this)', direct)
        self.assertIn('ukaz(cesky, GameLingoOCRConfig.displayMs(this,4000L)', direct)
        self.assertIn('if (GameLingoOCRConfig.expired(this,', direct)
        self.assertNotIn('if (!telefon && GameLingoOCRConfig.expired', direct)
        self.assertNotIn('if (telefon) 4000L else GameLingoOCRConfig.displayMs', direct)

    def test_tv_ios_parity_settings_are_persisted_and_used(self):
        config=code(TOOLS/"GameLingoOCRConfig.kt")
        capture=code(TOOLS/"GameLingoScreenTranslationService.kt")
        profile=code(TOOLS/"GameLingoTVProfiles.kt")
        for key in ("autoRegion","fixedTiming","seconds","skipOld","maxAge"):
            self.assertIn(key,profile)
        self.assertIn("GameLingoOCRConfig.preset(this)",capture)
        self.assertIn("GameLingoOCRConfig.displayMs",capture)
        self.assertIn("GameLingoOCRConfig.expired",capture)
        self.assertIn("GameLingoGlossaryStore.apply",capture)
        self.assertIn("activateGlossary",profile)
        self.assertIn("GameLingoOCRConfig.displayMs",code(TOOLS/"direct_tv_mode.py"))
        self.assertIn("Náhled na TV",code(TOOLS/"GameLingoTVCaptionStyle.kt"))
        self.assertIn("Přejmenovat konzoli",code(TOOLS/"GameLingoDeviceCenter.kt"))
        self.assertIn("GameLingoDeviceCenter.consoleName",TV_HOME)

    def test_caption_style_low_font_range_and_live_preview_safety(self):
        profiles = code(TOOLS/"GameLingoTVProfiles.kt")
        self.assertIn("it[4] in 0.1f..2f", profiles)
        self.assertIn("it[3] in 0.1f..2f", profiles)
        self.assertNotIn("0.6f..2f", profiles)
        phone = code(TOOLS/"GameLingoPhoneSubtitleStyle.kt")
        self.assertIn("safeScale(prefs(c).getFloat", phone)
        style = code(TOOLS/"GameLingoTVCaptionStyle.kt")
        self.assertIn("geometryRefreshers.forEach { it() }", style)
        self.assertIn("geometryRefreshers.add(::syncGeometry)", style)
        settings = code(IOS/"SettingsHomeView.swift")
        self.assertIn("guard !model.isRunning, let selected = model.devices.chosenTelevision", settings)
        self.assertIn("guard tvPreviewAllowed else { return }", settings)

    def test_tv_review_fixes_focus_opacity_and_profile_editing(self):
        style=code(TOOLS/"GameLingoTVCaptionStyle.kt")
        self.assertIn("opacityBar.progress=percent",style)
        self.assertIn('label.text = "${tr("Neprůhlednost pozadí")}: $percent %"',style)
        self.assertIn('(p.getInt("opacity",230).coerceIn(0,255)*100+127)/255',style)
        self.assertIn("ViewGroup.FOCUS_BLOCK_DESCENDANTS",code(TOOLS/"GameLingoOCRSettings.kt"))
        self.assertIn("ViewGroup.FOCUS_BLOCK_DESCENDANTS",code(TOOLS/"GameLingoSettings.kt"))
        self.assertIn("Upravit další nastavení",code(TOOLS/"GameLingoTVProfiles.kt"))
        self.assertIn("GameLingoTVUi.panel(a,focused)",code(TOOLS/"GameLingoDirectTVLayout.kt"))

    def test_tv_device_manager_shows_phones_instead_of_other_tvs(self):
        manager=code(TOOLS/"GameLingoDeviceCenter.kt")
        tv=code(TOOLS/"direct_tv_mode.py")
        self.assertIn('arrayOf("Xbox", "PlayStation 5 / 4", GameLingoLanguages.ui(c, "Telefon · QR / PIN"))',manager)
        self.assertIn('label(c, GameLingoLanguages.ui(c, "Telefony"), 16f)',manager)
        self.assertIn("TV_RECEIVER_PHONE_ROWS",manager)
        self.assertIn("IPhoneTVPairing.phones(c)",tv)
        self.assertIn("IPhoneTVPairing.unpair(c, phone.id)",tv)
        self.assertIn("return root",manager.split("TV_RECEIVER_PHONE_ROWS",1)[1].split('label(c, GameLingoLanguages.ui(c, "Televize")',1)[0])

    def test_tv_mobile_downloads_use_public_prerelease_assets_and_two_home_actions(self):
        qr=code(TOOLS/"GameLingoQRDisplay.kt")
        for marker in ("GameLingoMobileDownloads", "/releases?per_page=20",
                       "GameLingo-iOS-", "GameLingo-Android-", "published_at",
                       'release.optBoolean("draft")', "QRCodeWriter().encode(target",
                       "Znovu ověřit vydání"):
            self.assertIn(marker,qr)
        self.assertNotIn('"/releases/latest"',qr)
        for marker in ("GameLingoMobileDownloads.show(this)", "Stáhnout aplikaci",
                       'GameLingoTVUi.action(this, GameLingoLanguages.ui(this, "Zařízení"))', "dlazdiceTel.nextFocusDownId=stahnoutMobil.id",
                       "dlazdiceTv.nextFocusDownId=spravaZarizeni.id"):
            self.assertIn(marker,TV_HOME)

    def test_add_device_uses_shared_branded_picker(self):
        home = code(IOS/"GameLingoHome.swift")
        panel = code(IOS/"GameLingoDevicesPanel.swift")
        android = code(TOOLS/"GameLingoDeviceCenter.kt")
        self.assertNotIn('.confirmationDialog("Přidat zařízení"', panel)
        self.assertIn("onAddDevice()", panel)
        self.assertNotIn('"Spárovat Google TV"', panel)
        self.assertIn("ForEach(GLSubtitleOutput.allCases)", panel)
        self.assertIn('selectionRow("Google TV / Android TV"', panel)
        self.assertIn("struct GLAddDevicePicker: View", panel)
        settings = code(IOS/"SettingsHomeView.swift")
        for caller in (home, settings):
            self.assertIn("if addDevicePicker", caller)
            self.assertIn("onAddDevice: { addDevicePicker = true }", caller)
            self.assertIn("GLAddDevicePicker(onCancel:", caller)
            self.assertNotIn("addTV:", caller)
        # Check every actual panel initializer, not just the main dashboard.
        for path in IOS.glob("*.swift"):
            source = code(path)
            if "GameLingoDevicesPanel(" in source:
                self.assertEqual(source.count("GameLingoDevicesPanel("), source.count("onAddDevice: {"), str(path))
        self.assertIn('GameLingoVisualKit.selectSourceOrOutput(c, "Přidat zařízení"', android)

    def test_tv_device_management_uses_branded_picker_for_all_device_lists(self):
        manager=code(TOOLS/"GameLingoDeviceCenter.kt")
        self.assertIn("GameLingoTVUi.select(c, heading, options, onSelect = onSelect)",manager)
        for marker in ('chooseDevice(c, GameLingoLanguages.ui(c, "Přidat zařízení"), options)', 'chooseDevice(c, consoleName(c,"ps",ps.ip,ps.name)',
                       'chooseDevice(c, consoleName(c,"xbox",xbox.id,xbox.jmeno)', "chooseDevice(c, tv.jmeno"):
            self.assertIn(marker,manager)

    def test_android_can_remove_and_restore_xbox_without_signing_out(self):
        manager=code(TOOLS/"GameLingoDeviceCenter.kt")
        for marker in (
            'arrayOf(GameLingoLanguages.ui(c, "Použít"), GameLingoLanguages.ui(c, "Připojit"), GameLingoLanguages.ui(c, "Odebrat"), GameLingoLanguages.ui(c, "Přejmenovat"))',
            '"hiddenXboxIds"',
            'filterNot { it.id in hiddenXboxIds }',
            '"Vrátit odebrané Xboxy"',
            'update.remove("selectedXboxId")',
            'RemotePlayService.aktivni',
            'getStringSet("hiddenXboxIds"',
        ):
            self.assertIn(marker,manager)
        self.assertNotIn("XboxUcet.odhlas",manager)

    def test_single_native_playstation_login_pin_prompt(self):
        home=code(IOS/"GameLingoHome.swift")
        self.assertIn('.alert("Přihlašovací PIN PlayStation"',home)
        self.assertIn('model.playStation.submitLoginPIN(psLoginPIN)',home)
        self.assertNotIn('playStationLoginPIN',home)
        self.assertNotIn('GLHeader(title: "PIN PlayStation"',home)

    def test_original_neon_screens_are_native_swiftui(self):
        theme=code(IOS/"GameLingoVisualSystem.swift")
        home=code(IOS/"GameLingoHome.swift")
        setup=code(IOS/"GameLingoSetupView.swift")
        regions=code(IOS/"SubtitleSettingsView.swift")
        devices=code(IOS/"GameLingoDevicesPanel.swift")
        settings=code(IOS/"SettingsHomeView.swift")
        for component in ("GLNeonBackground", "GLNeonPanel", "GLBrandWordmark",
                          "GLPlatformBadge", "GLDetailRow"):
            self.assertIn("struct "+component,theme)
        for marker in ("heroBanner", "GLBrandWordmark(compact: true)",
                       "GLPlatformBadge(family: .xbox",
                       "GLPlatformBadge(family: .playStation",
                       "GLNeonPanel(emphasized: connected)", "GLNeonBackground()"):
            self.assertIn(marker,home)
        for marker in ("GLBrandWordmark()", "GLPlatformBadge(family: family",
                       "case 1: languageStep", "consoleStep", "outputStep",
                       "ForEach(GameLingoUIContract.setupSteps.indices", "GLNeonBackground()"):
            self.assertIn(marker,setup)
        for marker in ("GLNeonTitle(", "GLNeonPanel(emphasized: true)",
                       "ForEach(Area.allCases", "model.choicesOutputArea"):
            self.assertIn(marker,regions)
        self.assertIn("GLPlatformBadge(family: console.family",devices)
        for marker in ("GLDetailRow(icon:", "GameLingoLanguageSettingsView",
                       "GameLingoLicenseView", "GLNeonBackground()"):
            self.assertIn(marker,settings)

    def test_configured_languages_change_real_ocr_and_translation(self):
        language=code(IOS/"GameLingoLanguages.swift")
        model=code(IOS/"GameLingoIOSApp.swift")
        pipeline=code(IOS/"CaptionPipeline.swift")
        settings=code(IOS/"SettingsHomeView.swift")
        setup=code(IOS/"GameLingoSetupView.swift")
        self.assertIn("enum GLGameLanguage",language)
        self.assertIn("enum GLTargetLanguage",language)
        for needle in ("@Published var gameLanguage", "@Published var targetLanguage",
                       "gameLanguage: activeGameLanguage", "to: activeTargetLanguage"):
            self.assertIn(needle,model)
        for needle in ("gameLanguage.visionIdentifier", "source.rawValue",
                       "target.rawValue", 'URLQueryItem(name: "sl"',
                       'URLQueryItem(name: "tl"'):
            self.assertIn(needle,pipeline)
        for view in (settings,setup):
            self.assertIn("$model.gameLanguage",view)
            self.assertIn("$model.targetLanguage",view)
        self.assertIn('selection: $model.appLanguage',setup)
        self.assertIn('selection: $model.appLanguage',settings)
        self.assertIn('Vítej v GameLingo',setup)
        self.assertIn('ForEach(GameLingoUIContract.setupSteps.indices',setup)

    def test_pinned_native_source_and_build(self):
        workflow=code(ROOT/".github/workflows/audit-0.5-ci.yml")
        project=code(ROOT/"ios/GameLingoIOS/project.yml")
        self.assertIn('482611539977496cad047560c9bc1ebc5809a566',workflow)
        self.assertIn('Sestavení nativního jádra Chiaki pro PlayStation',workflow)
        self.assertIn('GameLingoPSBridge.h',project)
        self.assertIn('CFBundleShortVersionString: "$(MARKETING_VERSION)"', project)

    def test_caption_retransmission_preserves_original_expiry(self):
        ios = code(IOS/"GameLingoTVReceiver.swift")
        android = code(TOOLS/"wire_android_devices.py")
        self.assertIn("let expiry = ProcessInfo.processInfo.systemUptime", ios)
        self.assertIn("repeatFields[2] = String(remaining)", ios)
        self.assertIn("guard remaining > 0 else { break }", ios)
        self.assertIn("captionDeadline - android.os.SystemClock.elapsedRealtime()", android)
        self.assertIn("text.isNotEmpty() && remaining == 0L", android)
        self.assertIn('text = ""; doba = 0L; barvy = null; captionDeadline = 0L', android)
        self.assertIn("checkedPortAt == 0L", code(TOOLS/"GameLingoTVPairing.kt"))

    def test_point17_blue_menu_switch_controls_android_column_rejection(self):
        import runpy
        patch = runpy.run_path(str(TOOLS/"redesign_gamelingo.py"))["wire_dialogue_menu_filter"]
        condition = "if (vybrane.size >= 3 && vybrane.count { VyberTitulku.pocetSlov(it.text) <= 2 } >= vybrane.size - 1) {"
        yellow = "fun prectiVolby(obraz: Bitmap, hotovo: (List<Pair<String, Rect>>) -> Unit, chyba: (String) -> Unit) {}"
        fixture = yellow + "\nfun prectiPosledniTitulek() {\n    " + condition + "\n    }\n}"
        patched = patch(fixture)
        self.assertEqual(patched, fixture.replace("if (vybrane.size", "if (GameLingoOCRConfig.filterMenuText && vybrane.size"))
        self.assertIn(yellow, patched)
        with self.assertRaises(RuntimeError):
            patch(yellow)
        with self.assertRaises(RuntimeError):
            patch(fixture + fixture)
        self.assertIn("wire_dialogue_menu_filter(reader.read_text", code(TOOLS/"redesign_gamelingo.py"))
        ios = code(IOS/"CaptionPipeline.swift")
        self.assertIn("if filterMenus && looksLikeMenu", ios)
        self.assertNotIn("filterMenus", ios.split("func recognizeOptions(", 1)[1].split("private func looksLikeMenu", 1)[0])

    def test_point18_yellow_filter_is_opt_in_and_independent(self):
        import runpy
        patch = runpy.run_path(str(TOOLS/"redesign_gamelingo.py"))["wire_yellow_control_filter"]
        yellow = "    fun prectiVolby() {\n                })\n            }\n            .addOnFailureListener"
        dialogue = "    class Titulek(\n                })\n            }\n            .addOnFailureListener"
        result = patch(yellow + "\n" + dialogue)
        self.assertTrue(result.endswith(dialogue))
        self.assertIn("GameLingoYellowOCRFilter.keeps(it.first, GameLingoOCRConfig.filterChoiceControls)", result)
        self.assertIn('store.getBoolean("filterChoiceControls", false)', code(TOOLS/"GameLingoOCRConfig.kt"))
        self.assertIn("YellowOCRFilter.keeps($0, enabled: filterControls)", code(IOS/"CaptionPipeline.swift"))
        self.assertIn("if oldValue != filterChoiceControls { invalidateOptions() }", code(IOS/"GameLingoIOSApp.swift"))
        for profile in ("GameLingoTVProfiles.kt", "GameLingoProfiles.kt"):
            self.assertIn('optBoolean("filterChoiceControls", false)', code(TOOLS/profile))

    def test_point20_blue_minimum_height_is_persistent_and_opt_in(self):
        config = code(TOOLS/"GameLingoOCRConfig.kt")
        self.assertIn('store.getInt("minBlueHeight", 0).coerceIn(0, 5)', config)
        self.assertIn("GameLingoOCRConfig.minBlueHeight", code(TOOLS/"redesign_gamelingo.py"))
        pipeline = code(IOS/"CaptionPipeline.swift")
        lane = pipeline.split("func recognize(", 1)[1].split("func recognizeOptions(", 1)[0]
        self.assertIn("if minimumHeight > 0 { request.minimumTextHeight", lane)
        self.assertIn("minimumHeight: Int = 0", lane)
        for profile in ("GameLingoProfiles.kt", "GameLingoTVProfiles.kt"):
            self.assertIn('optInt("minBlueHeight", 0)', code(TOOLS/profile))

    def test_point21_yellow_minimum_height_is_persistent_and_opt_in(self):
        config = code(TOOLS/"GameLingoOCRConfig.kt")
        self.assertIn('store.getInt("minYellowHeight", 0).coerceIn(0, 5)', config)
        self.assertIn("GameLingoOCRConfig.minYellowHeight", code(TOOLS/"redesign_gamelingo.py"))
        pipeline = code(IOS/"CaptionPipeline.swift")
        lane = pipeline.split("func recognizeOptions(", 1)[1]
        self.assertIn("if minimumHeight > 0 { request.minimumTextHeight", lane)
        self.assertIn("minimumHeight: Int = 0", lane)
        for profile in ("GameLingoProfiles.kt", "GameLingoTVProfiles.kt"):
            self.assertIn('optInt("minYellowHeight", 0)', code(TOOLS/profile))

    def test_point23_filter_resets_preserve_other_area_and_geometry(self):
        android = code(TOOLS/"GameLingoOCRSettings.kt")
        blue = android.split('action("Obnovit filtry modré oblasti"', 1)[1].split('action("Obnovit filtry žluté oblasti"', 1)[0]
        yellow = android.split('action("Obnovit filtry žluté oblasti"', 1)[1].split('toggle("Rozšířit hledání"', 1)[0]
        self.assertIn("setIgnoredLines(activity, false", blue)
        self.assertIn("setIgnoredLines(activity, true", yellow)
        self.assertNotIn("setMinYellowHeight", blue)
        self.assertNotIn("setMinBlueHeight", yellow)
        self.assertNotIn("OblastTitulku", blue + yellow)
        self.assertNotIn("Volby.oblast", blue + yellow)
        ios = code(IOS/"SettingsHomeView.swift")
        self.assertIn('Button("Obnovit filtry modré oblasti")', ios)
        self.assertIn('Button("Obnovit filtry žluté oblasti")', ios)

    def test_point24_previous_dialogue_only_changes_display(self):
        model = code(IOS/"GameLingoIOSApp.swift")
        self.assertIn("self.dialogueWindow.render(source: reading.english, translation: czech", model)
        self.assertIn("original: reading.english, translated: czech", model)
        self.assertIn("self.tv.sendSubtitle(displayText", model)
        self.assertIn("dialogueWindow.reset()", model)
        wiring = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("if (dobry) dialogueWindow.render(original, corrected", wiring)
        self.assertIn("!nast.prekryvat", wiring)
        self.assertIn("translationContext.toString()", wiring)
        self.assertIn("!coverOriginal && !useAutomaticOutput", code(TOOLS/"GameLingoScreenTranslationService.kt"))

    def test_point26_source_disappearance_is_opt_in(self):
        config = code(TOOLS/"GameLingoOCRConfig.kt")
        self.assertIn('getBoolean("hideOnSourceGone", false)', config)
        model = code(IOS/"GameLingoIOSApp.swift")
        self.assertIn("guard hideOnSourceGone, let deadline = dialogueDisplayDeadline", model)
        self.assertIn("if (GameLingoOCRConfig.hideOnSourceGone(this))", code(TOOLS/"wire_gamelingo_languages.py"))
        standalone = code(TOOLS/"GameLingoScreenTranslationService.kt")
        self.assertIn("!storyMode && GameLingoOCRConfig.hideOnSourceGone(this)", standalone)

    def test_point27_source_gone_delay_never_extends_display_deadline(self):
        model = code(IOS/"GameLingoIOSApp.swift")
        self.assertIn("let target = min(deadline, now + Double", model)
        self.assertIn("latestDeadline: target", model)
        self.assertIn("let deadline = min(now + seconds, latestDeadline ?? .infinity)", model)
        android = code(TOOLS/"wire_gamelingo_languages.py")
        self.assertIn("sourceGoneDeadline == 0L", android)
        self.assertIn("minOf(zbyva, (sourceGoneDeadline - now)", android)
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        self.assertIn("shownUntil = minOf(shownUntil, now + GameLingoOCRConfig.sourceGoneDelay(this)", capture)

    def test_review_confirmed_absence_rearms_same_dialogue_and_short_yellow_choices(self):
        capture = code(TOOLS/"GameLingoScreenTranslationService.kt")
        blank = capture.split("if (value.isBlank()) {", 1)[1].split("blankFrames = 0;", 1)[0]
        self.assertIn('epoch++; candidate = ""; shown = ""', blank)
        self.assertNotIn("shownUntil =", blank)
        self.assertNotIn('render("")', blank)
        pipeline = code(IOS/"CaptionPipeline.swift")
        yellow = pipeline.split("func recognizeOptions(", 1)[1]
        self.assertIn("YellowOCRFilter.hasReadableText($0)", yellow)
        self.assertIn(">= 2", code(IOS/"YellowOCRFilter.swift"))

    def test_051_bounded_discovery_diagnostics_and_frame_latency(self):
        pairing = code(TOOLS/"GameLingoTVPairing.kt")
        self.assertIn("val remaining = deadline - SystemClock.elapsedRealtime()", pairing)
        self.assertIn("if (remaining <= 0L) return@use cached", pairing)
        self.assertIn("packet.address == address && packet.port == port", pairing)
        diagnostics = code(TOOLS/"GameLingoDiagnostics.kt")
        self.assertIn("GameLingoTVPairing.connected(savedTv.ip)", diagnostics)
        self.assertIn("GameLingoTVPairing.verify(activity, selected)", diagnostics)
        model = code(IOS/"GameLingoIOSApp.swift")
        self.assertEqual(model.count("frameReceivedAt: frame.receivedAt"), 2)
        for metric in ("Dialog od snímku k předání", "Herní text od snímku k předání"):
            self.assertIn(f'recordPerformance("{metric}", milliseconds: (ProcessInfo.processInfo.systemUptime - frameReceivedAt) * 1000)', model)
        self.assertIn("let age = ProcessInfo.processInfo.systemUptime - frameReceivedAt", model)

    def test_release_version_consistency(self):
        subprocess.run([sys.executable, str(TOOLS/"sync_version.py"), "--check"], check=True, cwd=ROOT)
        sys.path.insert(0, str(TOOLS))
        try:
            from sync_version import bumped, ios_project
            self.assertEqual(bumped({"version": "0.5.9", "build": 9}, "patch"), {"version": "0.5.10", "build": 10})
            self.assertEqual(bumped({"version": "0.5.9", "build": 9}, "minor"), {"version": "0.6.0", "build": 10})
            self.assertEqual(bumped({"version": "0.5.9", "build": 9}, "major"), {"version": "1.0.0", "build": 10})
            prepared = ios_project(code(ROOT/"ios/GameLingoIOS/project.yml"), {"version": "9.8.7", "build": 42})
            self.assertIn('CFBundleShortVersionString: "9.8.7"', prepared)
            self.assertIn('CFBundleVersion: "42"', prepared)
            with self.assertRaises(ValueError):
                bumped({"version": "0.5.9", "build": 2000}, "patch")
        finally:
            sys.path.pop(0)

    def test_no_fake_ps5_readiness(self):
        all_ios="\n".join(code(path) for path in IOS.rglob("*.swift"))
        self.assertNotIn('PS5 – coming soon',all_ios)
        self.assertNotIn('GameLingoPlayStationStatus.isReady',all_ios)

if __name__=="__main__":
    unittest.main()
