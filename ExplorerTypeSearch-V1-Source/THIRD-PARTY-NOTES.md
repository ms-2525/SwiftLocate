# Third-party notes

This project uses the Everything SDK from voidtools.

Official SDK:
https://ftp.voidtools.com/support/everything/sdk/

The SDK DLL is intentionally not committed. Run `scripts/Get-EverythingSdk.ps1` on Windows to obtain the official `Everything64.dll`.

The application is an independent implementation and is not affiliated with Listary or voidtools.

Bundled font: JetBrains Mono (Regular, Italic, SemiBold, SemiBoldItalic, Bold, BoldItalic TTF in `src/ExplorerTypeSearch/Assets/Fonts/`), Copyright 2020 The JetBrains Mono Project Authors, licensed under SIL Open Font License 1.1 (https://openfontlicense.org). The full licence text ships with the program as `Licenses/JetBrainsMono-OFL.txt` (source: `src/ExplorerTypeSearch/Assets/Fonts/OFL.txt`, copied unchanged from the JetBrains Mono repository). No modification. Used as the app-wide font for every window, chip, badge and count (`AppMonoFontFamily` in `UI/Design/Tokens.xaml`, code access via `UI/AppTheme.cs`).
