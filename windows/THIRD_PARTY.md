# Windows third-party components — actual packaged candidate

**Development only. Public distribution review is not complete.** A package hash
or license declaration is not proof of redistribution rights.

## Current packaged application
- Translumo (Aleksei Vekhov, ramjke and contributors), pinned source
  https://github.com/ramjke/Translumo/tree/dc7fe322d68ec5d7d2664a0fa044770bdfe0141d,
  Apache-2.0 source license copied from pinned checkout. GameLingo modifications are
  in translumo-patches and GameLingo.Core; preserve original notices and corresponding source.
- Windows OCR is an OS capability. The original prediction files under models/Prediction
  are extracted from official _components_v.1.0.0.zip (SHA-256
  cd2999b5db179d8ebc13069a1397d1b81e612ea327978a356def132dba324535).
  Their separate redistribution terms and training provenance are **unverified**.
- Direct package references include Extended.Wpf.Toolkit 4.5.0, MaterialDesignThemes
  4.2.1, MaterialDesignExtensions 3.3.0, MaterialDesignColors 2.0.3, Hardcodet.NotifyIcon.Wpf
  1.1.0, SharpDX/Direct3D11/XInput 4.2.0, OpenCvSharp4/Extensions/runtime.win
  4.7.0.20230115, Microsoft.ML 2.0.1, pythonnet 3.0.1, System.Speech 7.0.0,
  System.Drawing.Common 7.0.0, Microsoft.Extensions packages, Toolkit.Mvvm,
  Xaml.Behaviors and Serilog. These are declarations, not a complete shipped inventory.
- **Extended.Wpf.Toolkit 4.5.0** is offered under the Xceed Community License with
  non-commercial restrictions. See https://www.nuget.org/packages/Extended.Wpf.Toolkit/4.5.0
  and https://xceedsoftware.github.io/wpftoolkit/. Compatibility with AGPL distribution
  is unresolved; replace with compatible controls/version after UI regression tests.
- The Python distribution/EasyOCR models are not bundled; pythonnet and TTS
  dependencies still exist in upstream references. Disabling a feature does not remove its DLL.
- .NET/WPF runtime and native packages: review self-contained runtime notices, native
  OpenCV dependencies, assets, icons and all transitively resolved licenses.
- WindowsProvenance.json contains actual staged file hashes, restored package IDs,
  versions, NuGet content hashes and license metadata. Available package license/notice
  files are copied under licenses/nuget. Review missing or restrictive terms manually.
- Google translation endpoint is unofficial; local OCR text and language codes are
  sent after consent, no image upload by the added automatic service. Service terms
  and availability still require review. No new paid service or AI API.

## Retained standalone source (not current packaged application)
- Tesseract wrapper 5.2.0 and Tesseract OCR Apache-2.0; Leptonica BSD-2-Clause.
  https://github.com/charlesw/tesseract ; https://github.com/tesseract-ocr/tesseract
- tessdata_fast pinned commit 65727574dfcd264acbb0c3e07860e4e9e9b22185, Apache-2.0.
- Vortice.Direct3D11/DXGI 3.8.3, MIT. https://github.com/amerkoleci/Vortice.Windows

GameLingo AGPL-3.0 obligations and original attributions remain. No independent
RSTGameTranslation/LunaTranslator code has been copied into the new capture patch.
Do not treat this inventory as legal approval.
