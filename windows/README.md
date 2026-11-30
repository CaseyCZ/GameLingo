# GameLingo for Windows — native development candidate

The packaged application is GameLingo.Windows.exe (WPF / .NET 10, x64). Extract the entire test ZIP and run the EXE from the GameLingo directory. It is unsigned, not an installer. The native updater checks published GitHub test releases and can verify and prepare a newer ZIP in a separate per-user directory. It never executes unsigned code or overwrites the running folder. Close the old app and manually launch the new EXE; the old folder remains available. The old Translumo installer and patch workflow are not part of this integration.

Standard mode uses Windows OCR with Tesseract fallback; full-source automatic mode uses DXGI and Windows OCR. Select the source and grant explicit consent before translation. Stop with Ctrl+Alt+F8. Profiles live in %LOCALAPPDATA%\\GameLingo\\Windows\\profiles.json. No source or consent is persisted. Avoid sensitive content. See NATIVE_UI.md and ACCEPTANCE.md. Physical gaming performance, security and distribution clearance are not established by CI.

Build: dotnet run --project windows/GameLingo.Tests/GameLingo.Tests.csproj -c Release; ./windows/package-native-test.ps1 on Windows. CI builds the four-platform development candidate without publishing a release.
