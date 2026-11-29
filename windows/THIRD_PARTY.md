# Windows third-party components

- Tesseract .NET wrapper (charlesw/tesseract), NuGet Tesseract 5.2.0, Apache-2.0. https://github.com/charlesw/tesseract
- Tesseract OCR, Apache-2.0, https://github.com/tesseract-ocr/tesseract ; bundled wrapper native dependencies include Leptonica, BSD-2-Clause, https://github.com/DanBloomberg/leptonica .
- Language models: tesseract-ocr/tessdata_fast pinned commit 65727574dfcd264acbb0c3e07860e4e9e9b22185, Apache-2.0. Original model license included in tessdata/LICENSE.
- .NET and WPF runtime: Microsoft .NET, MIT; runtime third-party notices supplied with self-contained distribution where available. https://github.com/dotnet/wpf

Native package provenance, all transitive license notices and distribution obligations must be audited before stable/public release. Existing GameLingo AGPL-3.0 license and attribution remain applicable. The Google endpoint is unofficial, not guaranteed or a paid API.

- Vortice.Direct3D11 / DXGI 3.8.3, MIT, https://github.com/amerkoleci/Vortice.Windows . Included Vortice MIT notice; audit transitive package notices before release.

- Translumo (ramjke and contributors), Apache-2.0, https://github.com/ramjke/Translumo/tree/dc7fe322d68ec5d7d2664a0fa044770bdfe0141d . Adapted Windows OCR engine only, changes documented in WindowsOcr.cs. Full original license bundled in licenses/Translumo-Apache-2.0.txt. No upstream NOTICE file was found in the inspected tree. Windows OCR is an operating-system capability, not a redistributed OCR model. SharpDX/OpenCV/TTS and other upstream dependencies are not imported.

## Full upstream application candidate

The Windows build now uses the original Translumo source pinned at dc7fe322d68ec5d7d2664a0fa044770bdfe0141d (Apache-2.0, Aleksei Vekhov and contributors). It retains upstream WPF dependencies, native SharpDX/OpenCV and assets referenced by that source; no upstream component bundle, Python binaries or models are fetched. The previous Tesseract/Vortice notices above describe the retained legacy source, not the new package. The upstream license is copied from the pinned checkout. Full transitive license, trademark/asset and vulnerability audit is required before public distribution; this is a private development candidate. Modified files are identified in the reproducible patch script and the added source directory. GameLingo AGPL remains applicable to the combined project.
