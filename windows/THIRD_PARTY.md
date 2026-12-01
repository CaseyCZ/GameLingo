# GameLingo pro Windows – licence a závislosti

Vývojové vydání; veřejná distribuce není licenčně uzavřena. GameLingo používá AGPL-3.0. Upravený kód Translumo z připnuté revize `dc7fe322d68ec5d7d2664a0fa044770bdfe0141d` (Apache-2.0) zachovává původní atribuci a zdrojové podklady.

Nativní aplikace WPF používá Tesseract wrapper 5.2.0 a Tesseract OCR (Apache-2.0), Leptonica (BSD-2-Clause), Vortice.Direct3D11 3.8.3 (MIT), přibalený .NET 10 runtime a Windows OCR (funkce systému). Modely tessdata_fast pocházejí z připnuté revize `65727574dfcd264acbb0c3e07860e4e9e9b22185` (Apache-2.0); kontroluje je `fetch-models.ps1`. Přesný inventář runtime, nativních a tranzitivních závislostí, oznámení, odpovídající zdroje, zranitelnosti a práva k distribuci zbývá prověřit. Starý archiv komponent a instalátor Translumo se nepoužívají.

Google GTX je neoficiální překladové rozhraní; oprávnění k použití poskytovatele není doloženo. Nepřidáváme placenou službu.

Testovací Setup.exe obsahuje `WindowsNuGetPackages.json` (vyřešené identifikátory balíčků, verze a obsahové hashe NuGet) a `WindowsNativeProvenance.json` (SHA-256 inventář připravených souborů). Kontrola NuGet je při publikaci zapnutá pro přímé i tranzitivní závislosti. Varování je nutné posoudit; audit nedokládá nepřítomnost zranitelností ani nepokrývá všechny nativní knihovny. Inventář není úplný SBOM ani licenční schválení.

[Licence](licenses/) · [Společná licenční oznámení](../THIRD_PARTY_NOTICES.md).
