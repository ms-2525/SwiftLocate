# HiBit Uninstaller 4.0.x — release history, maintenance status, known bugs and reviewer standing (as of 16 November 2026)

Scope note: web sources were read between 2026-11-13 and 2026-11-16. Two kinds of evidence appear below: (a) public web sources with URLs, and (b) direct inspection of the HiBit Uninstaller 4.0.10 installation present on the research machine (`C:\Program Files (x86)\HiBit Uninstaller\HiBitUninstaller.exe`, file version 4.0.10.0, dated 2026-02-10, `%APPDATA%\HiBit Uninstaller`, `HKCU\Software\HiBit Uninstaller`). Local observations are labelled **[local inspection]** and have no URL; they are reproducible on any 4.0.10 install.

---

## 1. Release history of HiBit Uninstaller 4.x — is 4.0.10 the latest, and is development active?

### Takeaway
4.0.10 (10 February 2026) is still the newest build as of 16 November 2026 — nine months without a release, against a prior cadence of one release every 1–2 months. The gap is explained by the developer's location in Iran and repeated nationwide internet blackouts, not by an announced end-of-life, but the practical result is a frozen product whose official site and updater are intermittently unreachable.

### Cited Findings
- Official changelog lists `HiBit Uninstaller 4.0.10 (2026-02-10)` as the newest entry, with the previous release `3.2.70 (2025-08-24)`; there is no 4.0.11/4.1 entry — [HiBit changelog](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)
- The official product page, fetched on 2026-11-16, states “Latest version: 4.0.10 | Size: 4.32 MB” and offers only `HiBitUninstaller-setup-4.0.10.exe` / `HiBitUninstaller-Portable-4.0.10.zip` — [hibitsoft.ir/Uninstaller.html](https://www.hibitsoft.ir/Uninstaller.html)
- 4.0.10 release date corroborated by Neowin (article dated 11 Feb 2026), Softpedia (“Updated: Feb 10, 2026”), MajorGeeks (“Date: 02/10/26”), Uptodown (“Feb 20, 2026”) and winget’s package metadata (“4.0.10 · February 10, 2026”) — [Neowin](https://www.neowin.net/software/hibit-uninstaller-4010/); [Softpedia](https://www.softpedia.com/get/Tweak/Uninstallers/HiBit-Uninstaller.shtml); [MajorGeeks](https://www.majorgeeks.com/files/details/hibit_uninstaller.html); [Uptodown](https://hibit-uninstaller.en.uptodown.com/windows); [pkgs.win](https://pkgs.win/packages/h/HiBitSoftwareHiBitUninstaller/)
- TechSpot’s download page still shows 4.0.10 with “Last updated: July 17, 2026” (page refresh, not a new build) — [TechSpot downloads](https://www.techspot.com/downloads/7889-hibit-uninstaller.html)
- Prior cadence, from the changelog: 3.2.10 (2024-04-08), 3.2.20 (2024-05-19), 3.2.30 (2024-07-07), 3.2.40 (2024-09-25), 3.2.50 (2025-01-15), 3.2.55 (2025-02-18), 3.2.70 (2025-08-24) — roughly one release every 1–2 months, with a 6-month gap already in 2025 — [HiBit changelog](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)
- 4.0.10 is the first 4.x release; the changelog jumps straight from 3.2.70 to 4.0.10 with no 4.0.0/4.0.1 entries — [HiBit changelog](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)
- On 2026-01-26 a Reddit user asked “Is the official website down for any reason?”; the reply attributed it to the situation in Iran — [r/software, 26 Jan 2026](https://www.reddit.com/r/software/comments/1qnckjz/hibit_uninstaller/)
- A Chinese blog reproduces the developer’s email: “I didn’t have internet access for a few weeks… Internet access in my country, Iran, has been completely cut off… the website server, which is based in Iran, has also gone offline. I was working on a new version as well, but for now it’s unclear when it will be released.” — [886a.top, 9 May 2026](https://www.886a.top/archives/890.html)
- Wilders Security thread: a member posted “I have a feeling that this app is discontinued”, then the same dev email, then “The HiBit Uninstaller website is down again at the time of this post” after the 4.0.10 release — [Wilders, page 4](https://www.wilderssecurity.com/threads/hibit-uninstaller-releases-discussion.451499/page-4)
- Uninstalr’s March 2026 benchmark had to download HiBit “from a third party website because its official website seemed to be offline” — [Uninstalr, 1 Apr 2026](https://uninstalr.com/blog/windows-uninstaller-performance-comparison-2026/)
- Portable Freeware comments: “The site is down” (2026-05-13) and “The homepage resides in an iranian domain, probably a collateral victim of the ongoing war” (2026-05-14) — [Portable Freeware entry](https://www.portablefreeware.com/index.php?id=3108)
- `winget install HiBitSoftware.HiBitUninstaller` failed in April 2026 with `InternetOpenUrl() failed 0x80072ee7` because `hibitsoft.ir` was unreachable; the issue was closed as a mirror problem, not fixed — [microsoft/winget-pkgs #358245](https://github.com/microsoft/winget-pkgs/issues/358245)
- Japanese review site, 3 March 2026: the official `.ir` server “appears to be down”; recommends Softpedia as the safest source — [hiskip.com](https://www.hiskip.com/free/freesoft/app/uninstall/21294.html)
- As of 2026-11-16 `https://www.hibitsoft.ir/Uninstaller.html` did resolve and serve the 4.0.10 page, so the outage is intermittent rather than permanent — [hibitsoft.ir/Uninstaller.html](https://www.hibitsoft.ir/Uninstaller.html)

### Inferences
- Development is **paused, not formally abandoned**. The developer shipped 4.0.10 during a brief connectivity window in February 2026 and has published nothing since; no “discontinued” notice exists anywhere on the official site.
- A nine-month freeze on a tool that previously shipped every few weeks is a maintenance red flag regardless of cause: no 24H2/25H2-specific fixes, no new AV false-positive submissions, no update to the bundled program-leftover database since Feb 2026.
- Because the updater and download host share the same `.ir` domain, the freeze also disables the in-app “Check for updates” path for many users (see Q2).

### Gaps
- No public statement from HiBitSoft after 10 February 2026 confirming whether 4.0.10 will be the final release. The last known developer message (January 2026) only says a new version was in progress with no date.
- No archived copy of a 4.0.11 changelog or beta build was found on Neowin, Softpedia, MajorGeeks, Uptodown, winget or Portable Freeware.

---

## 2. Known bugs in 4.x — especially “runs but the window does not appear”, off-screen position, DPI, tray, single instance, crashes, update checks, Windows 11 24H2/25H2

### Takeaway
No public bug tracker exists for HiBit and no 4.x-specific “window does not appear” report could be found. The strongest concrete cause is the program's own persisted window geometry: 4.0.10 stores each window's pixel position and size in `HKCU\Software\HiBit Uninstaller\<window>` and reuses it blindly, and on the inspected machine the main and Registry Cleaner windows held negative (off-desktop) coordinates and the Junk Files Cleaner held a 0×0 size. Secondary causes with public evidence are antivirus/EDR interference, the unsigned admin-only executable being blocked or its UAC prompt dismissed, and minimise-to-tray hiding the window behind a possibly-hidden notification icon.

### Cited Findings
- HiBit has remembered main-window position since 2018: changelog entry “Remember sort criteria and main window position between app launches” — [HiBit changelog 1.4.40, 2018-03-19](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)
- **[local inspection]** 4.0.10 stores geometry per window as DWORDs under `HKCU\Software\HiBit Uninstaller\<window>`: `WidthForm`, `HeightForm`, `TopForm`, `LeftForm`. On the inspected machine the main window key held `WidthForm=1005`, `HeightForm=670`, `TopForm=4294966363`, `LeftForm=4294967256` — i.e. signed values **Top = −933, Left = −40**, which places a 1005×670 window entirely above a 1280×800 primary display (bottom edge at y = −263). The Registry Cleaner key held `TopForm=4294966387`, `LeftForm=4294967224` (**−909, −72**). `TopForm`/`LeftForm` are two's-complement DWORDs of negative coordinates.
- **[local inspection]** The Junk Files Cleaner key held `WidthForm=0`, `HeightForm=0` while other windows held sane sizes (e.g. Context Menu Manager 1010×651, Disk Analyzer 1154×710) — evidence that saved geometry can become invalid, not just off-screen.
- **[local inspection]** When relaunched on the single 1280×800 display, the main window came up at (30,30)–(1035,700), i.e. it was clamped back on-screen (by the app or by Windows). So stale off-screen coordinates are a real stored state but did not, on this build, reproduce an invisible main window by themselves.
- **[local inspection]** 4.0.10’s embedded manifest requests `requireAdministrator` and declares **no** `dpiAware`/`dpiAwareness`/`PerMonitor` entry. The executable is PE32 (32-bit) and is **not digitally signed** (`Get-AuthenticodeSignature` → `NotSigned`). Consequence: on any display scaling above 100% Windows bitmap-stretches the whole UI (blurry text, and pixel geometry saved in virtualised 96-DPI units), and the process cannot start without an elevated token.
- **[local inspection]** The binary contains the UI string `MinTrayLabel.caption=Minimize to Tray` (plus translations) — a minimise-to-notification-area command exists — but no “start minimised”/“run at Windows start” string and no tray-related value in `HKCU\Software\HiBit Uninstaller`; there is no documented setting to start hidden.
- **[local inspection]** Launch behaviour is not a clean single-instance model: one second launch exited immediately leaving the existing window untouched, while another second launch created a second process and a second visible window at the same coordinates. No “activate existing window” path was observed.
- Antivirus/EDR blocking is a repeatedly reported cause of “nothing appears”: VoodooShield blocked HiBit portable on roughly every second reboot until whitelisted, and blocked Installation Monitoring outright; F-Secure quarantined HiBit on release; Bitdefender’s firewall silently blocked HiBit’s update connection — [MalwareTips thread p.14](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-14); [p.15](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-15)
- On Windows 11, a user reported the portable build being blocked by a Windows Security notification at launch (2023, older build) — [ElevenForum, 21 Sep 2023](https://www.elevenforum.com/t/hibit-uninstaller-portable-doesnt-work-why.18142/)
- Update-check failures are a long-standing complaint: “when I check for updates, I get an error telling me to check my internet connection… I uninstalled and reinstalled it again but same problem”; the developer’s answer was that something blocked internet access, and another user identified Bitdefender’s firewall — [MalwareTips p.14](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-14)
- In 2026 the same symptom has an infrastructure cause: the updater contacts `hibitsoft.ir`, which was down for months — [winget-pkgs #358245](https://github.com/microsoft/winget-pkgs/issues/358245); [r/software](https://www.reddit.com/r/software/comments/1qnckjz/hibit_uninstaller/)
- Old, fixed destructive-scan bugs (context for “known bugs”, not 4.x): a user reported HiBit removing Spotify and Vivaldi when uninstalling Firefox; another reported it proposing to delete TurboTax data files and missing files on a secondary drive; a later poster confirmed “one of the updates fixed a problem I had with Hibit where it tried to delete my Vivaldi mp3 files” — [MalwareTips p.13](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-13); [p.11](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-11); [p.16](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-16)
- Installation Monitoring has been reported to crash or stall while writing logs for very large installs (Genshin Impact), and forum users in 2026 still describe it as capable of causing issues and “maybe left to advanced user[s]” — [MalwareTips p.13](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-13); [p.15](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-15)
- The 4.0.10 changelog claims only “Fixed all known bugs” with no itemised fixes — [HiBit changelog](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)

### Inferences
- The “runs but no window” failure has **no single documented HiBit bug**. The plausible causes, in order of evidence strength on 4.0.10, are:
  1. **Stale/corrupt per-window geometry** in `HKCU\Software\HiBit Uninstaller\Uninstaller` (`TopForm`/`LeftForm` negative, or `WidthForm`/`HeightForm` = 0). This is the only cause with direct state evidence, and it matches the classic “last used on a monitor that no longer exists” pattern: a window on a display arranged above/left of primary is stored with negative coordinates, and the layout later disappears.
  2. **Antivirus/EDR blocking or quarantining the unsigned, admin-only executable** (VoodooShield, F-Secure, Bitdefender firewall, Windows Security/SmartScreen). The process can appear in Task Manager while no UI is drawn if a security product suspends/blocks it.
  3. **UAC/elevation**: because the manifest is `requireAdministrator`, a suppressed or declined elevation prompt leaves no window at all; running from a non-elevated shortcut always shows a UAC dialog first.
  4. **Minimise to Tray**: the app supports minimising to the notification area; with Windows’ “hidden icons” overflow the app looks like it failed to start. There is no “start minimised” option, so this requires a user action, not an automatic start state.
  5. **Second launch while an instance exists**: one observed launch exited silently without raising the existing window, so double-clicking the icon can look like nothing happened.
- DPI is a cosmetic/geometry risk, not a cause of invisibility: the manifest has no DPI awareness, so at 125%/150% the UI is bitmap-stretched and saved pixel geometry corresponds to virtualised coordinates. A scaling change between sessions can therefore make a saved rectangle wrong even on the same monitor.
- No evidence was found that 4.0.10 specifically breaks on Windows 11 24H2 or 25H2; third-party guides used it successfully on 23H2/24H2/25H2 for Edge removal in April 2026.

### Gaps
- **No public forum/Reddit/Superuser thread was found that names HiBit Uninstaller with an off-screen or invisible main window.** The off-screen conclusion rests on the registry state observed locally plus the documented “remember window position” behaviour, not on a vendor acknowledgement or a second user report.
- No crash-on-start reports specific to 4.0.10 were found; the only crash reports located are 2021-era Installation Monitoring log crashes.
- No vendor statement, FAQ or KB article about Windows 11 24H2/25H2 compatibility, high-DPI rendering, or tray behaviour was found.
- Single-instance behaviour could not be characterised reliably (two contradictory observations on the same build); treat “second launch does nothing” as plausible but unproven.

---

## 3. Where does HiBit store window position and settings — registry or `%APPDATA%` — and how do you reset them?

### Takeaway
Both, for the installed edition: **all user settings and every window's geometry live in `HKCU\Software\HiBit Uninstaller` (14 subkeys on 4.0.10)**, while `%APPDATA%\HiBit Uninstaller` holds caches, language files, logs, registry-cleaner backups and uninstall reports. The portable edition can instead keep everything in a folder beside the EXE. There is an in-app “Reset settings” button in the About window, but no documented registry-level reset and no way to reach About if the window is invisible.

### Cited Findings
- **[local inspection]** `HKCU\Software\HiBit Uninstaller` on 4.0.10 has 14 subkeys, one per window/tool: `Uninstaller`, `Browser Extension`, `Context Menu Manager`, `Disk Analyzer`, `Empty Folder Cleaner`, `HConnection Manager`, `Junk Files Cleaner`, `Processes Manager`, `Registry Cleaner`, `Services Manager`, `Shortcuts Cleaner`, `UBackup Manager`, `UStartup Manager`, `Windows Store Apps`. Each holds `WidthForm/HeightForm/TopForm/LeftForm`; the `Uninstaller` key additionally holds `ThemeName`, `Language`, `UpdateCheck`, `AdvancedS`, `AutoClean`, `RegBackup`, `SearchEngine`, `LastUpdateCheck`, `BuildNumber=4010`.
- **[local inspection]** `%APPDATA%\HiBit Uninstaller` contains `Uninstaller\LocalDB.ini` (366 KB), `EnglishLang.ini`, `Icon24.dat`, `Icon32.dat`, `ListCach.dbu`, `ListN.dbu`, `SuggestionsList.dbu`, per-tool `*.dbs` lists, `Uninstaller\Reports\*.txt` (40+ uninstall reports since Dec 2025), `Uninstaller\Backup`, `Uninstaller\InstallMonitor`, and `Registry Cleaner\Backup\*.ini` (30+ backup files). No settings/geometry files are stored there.
- HiBit documents the portable alternative: “Added the ability to save app settings and data next to the program executable file in the portable version” — [HiBit changelog 2.7.10, 2021-11-29](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)
- Portable Freeware independently records the same: “Writes settings to: Application folder… when prompted choose: Save the app settings and data in a folder next to the app executable file” — [Portable Freeware](https://www.portablefreeware.com/index.php?id=3108)
- HiBit added an in-app reset: “Added reset settings button in About window” — [HiBit changelog 2.7.10](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)
- HiBit added settings backup/restore: “Added Backup/Restore settings button in About window” — [HiBit changelog 3.0.25, 2022-12-17](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)

### Inferences
- The practical reset for an installed copy is: exit HiBit, export then delete `HKCU\Software\HiBit Uninstaller` (or delete only `HKCU\Software\HiBit Uninstaller\Uninstaller` to reset just the main window), relaunch. Deleting the whole key also resets theme, language and tool preferences; `%APPDATA%\HiBit Uninstaller` can be left alone (it holds reports/backups, not geometry) unless a full clean is wanted.
- For a single mis-placed window, deleting just that window's subkey (e.g. `...\Registry Cleaner`) is the minimal fix; deleting `Uninstaller` resets the main window and general settings.
- The About-window “Reset settings” button is unusable in the exact failure mode it would fix (no visible window), which is why registry editing is the only self-service recovery. That is a design gap, not a documented procedure.
- Portable-mode reset is simply deleting the side-by-side settings folder/INI next to the EXE, since that build never touches HKCU.

### Gaps
- No official HiBit documentation of the registry key, its values, or a supported “delete this key to reset” procedure exists — this section is reconstructed from the live installation.
- Exact file name used for portable settings (a folder named `HiBitUninstaller` next to the EXE, per Wilders) could not be verified on this machine because only the installed edition is present; Wilders user report: “If you use the portable version, it creates a HiBitUninstaller subfolder in the folder where the HiBit Uninstaller portable exe file is” — [Wilders thread](https://www.wilderssecurity.com/threads/hibit-uninstaller-releases-discussion.451499/)

---

## 4. What do HiBit’s own documentation, support and FAQ say about resetting settings, portable mode, and off-screen windows?

### Takeaway
HiBit publishes almost no support documentation: a product page, a changelog, an About page and an email address. There is **no FAQ, no knowledge base, no troubleshooting page and no mention anywhere of windows appearing off-screen**. Reset and portable behaviour are documented only as one-line changelog entries.

### Cited Findings
- Official site navigation is limited to Home, the three products (Uninstaller, Startup Manager, System Information), Donate and About, plus `Support@HiBitSoft.ir` — [hibitsoft.ir](https://www.hibitsoft.ir/)
- The About page identifies the author: “My name is Mohammed Raee and I started programming in 2010… I created this website in 2017 to share some of my programs with others for free”, with contact addresses `Support@HiBitSoft.ir`, `HiBitSoftware@gmail.com`, `HiBitSoftware@proton.me` — [hibitsoft.ir/About.html](https://www.hibitsoft.ir/About.html)
- The product page lists features and two download links only; it contains no FAQ or troubleshooting section — [hibitsoft.ir/Uninstaller.html](https://www.hibitsoft.ir/Uninstaller.html)
- Reset settings and settings backup/restore are documented **only** as changelog lines (“Added reset settings button in About window”, “Added Backup/Restore settings button in About window”) — [HiBit changelog](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)
- Portable mode is documented only as a changelog line and as a second download link; there is no portable-mode guide — [HiBit changelog 2.7.10](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt); [product page](https://www.hibitsoft.ir/Uninstaller.html)
- Automatic update is advertised as a feature (“Automatic update to the latest version”) but there is no page describing what URL it contacts or how to update manually when the site is down — [hibitsoft.ir/Uninstaller.html](https://www.hibitsoft.ir/Uninstaller.html)
- Third-party “HiBit” sites that look official (`hibit-uninstaller.com`, `hibit-uninstaller.net`, `hibit-uninstaller.org`, `hibit-uninstaller.app`) are **not** HiBitSoft; one of them states it is “an independent informational site rather than the software author’s official website” — [rottenwifi.com review](https://rottenwifi.com/hibit-uninstaller-for-windows-features-safety-download-advice-and-alternatives/); [hibit-uninstaller.com](https://hibit-uninstaller.com/)

### Inferences
- A user whose window is off-screen has **no official remedy**. The only vendor-provided recovery (About → Reset settings) requires the window that is missing; the changelog gives no registry path or command-line switch.
- The absence of a support KB compounds the maintenance problem: when the site is down there is no cached help content, only the changelog text file.
- None of the SEO-style “HiBit” sites can be treated as vendor documentation; several push their own downloads, which is exactly the channel that has been abused (see Q7).

### Gaps
- No official statement about off-screen windows, DPI, tray icons, or resetting via the registry exists to cite. This is a genuine documentation void, not a missed search.
- No official portable-mode manual (command-line switches, settings location, upgrade procedure) was found.

---

## 5. Feature depth versus competing free uninstallers

### Takeaway
On raw feature count HiBit is the broadest free uninstaller available: leftover scan, force removal, batch uninstall, install monitoring, Store apps, browser extensions, startup/services/process/task managers, registry/junk/empty-folder/shortcut cleaners, file shredder, restore-point manager, and (new in 4.0.10) file/registry finder, duplicate finder, disk analyzer and connection manager — all free, no Pro tier. Its measured leftover-removal accuracy is good but second to Uninstalr, and its “one suite replaces five utilities” breadth is also its weakness: a busy UI and registry tools that reviewers advise leaving alone.

### Cited Findings
- Official feature list: fully uninstall without leftovers, forced uninstall, batch removal, installation monitoring, quick search, Store apps, browser extensions, file shredder, registry repair, junk files, invalid shortcuts, empty folders, startup/services management, restore points, automatic update — [hibitsoft.ir/Uninstaller.html](https://www.hibitsoft.ir/Uninstaller.html)
- 4.0.10 added File & Registry Finder, Duplicate File Finder, Disk Analyzer, Connection Manager, tree view for leftovers, custom folders in Empty Folder/Shortcuts cleaners, a donation feature and a redesigned Process Manager — [HiBit changelog](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)
- TechSpot: “possibly the most feature-packed free option in this group… batch removal, a ‘force uninstall’ mode… installation monitoring, and leftover scans… can specifically remove Windows Store apps and browser extensions… its interface is a tad busy and many people will not need every module… Its registry tools are best left alone unless you are diagnosing a specific problem.” — [TechSpot, 27 Aug 2026](https://www.techspot.com/article/3153-windows-uninstallers/)
- 2026 independent benchmark (26 March 2026, HiBit 4.0.10): leftovers remaining after uninstall — Uninstalr 23 (94.33%), **HiBit 41 (89.90%)**, Total Uninstall 57 (85.96%), Geek 127 (68.72%), Revo Free 143 (64.78%), BCUninstaller 157 (61.33%), Windows Settings 165 (59.36%). HiBit placed 2nd of 10 on accuracy — [Uninstalr, 1 Apr 2026](https://uninstalr.com/blog/windows-uninstaller-performance-comparison-2026/)
- Same benchmark: HiBit detected **none** of Notepad++ Portable, Brave Portable or CCleaner leftovers, as did every tool except Uninstalr — [Uninstalr, 1 Apr 2026](https://uninstalr.com/blog/windows-uninstaller-performance-comparison-2026/)
- 2025 benchmark (HiBit 3.2.50): 103 leftovers vs Windows Installed Apps 118, Geek 102, Revo Free 119, Total Uninstall 39, Uninstalr 17 — “Most of the uninstallers provided very little to no benefit over simply using the normal Windows Installed Apps view” — [Uninstalr, 13 Feb 2025](https://uninstalr.com/blog/uninstaller-benchmark-what-is-the-best-uninstaller-for-windows/)
- Purge’s comparison (13 Nov 2026): HiBit is “free, with donations”, “no limit stated”, has leftover scan, batch, force uninstall, browser extensions, install monitoring and portable build, but “Its page doesn’t describe a backup made before a clean” and “Support: not stated”; no paid edition — [Purge Uninstaller, 13 Nov 2026](https://purgeuninstaller.com/blog/best-free-uninstaller)
- Rankite: “It uninstalls desktop programs and Windows Store apps, force-removes broken ones, cleans leftovers, and throws in genuinely useful extras: a startup manager, empty-folder cleaner and context-menu editor. All in a 4 MB download that runs without installation.” Its “No install monitoring” criticism is factually wrong — [Rankite, 14 Oct 2026](https://rankite.com/blog/best-uninstaller-software)
- iTechGuides: “HiBit combines standard uninstalling, forced removal, leftover scanning, batch removal, Microsoft Store-app management, startup management, process management, file shredding, and optional Registry and junk-cleaning tools” — [iTechGuides, 8 Aug 2026](https://www.itechguides.com/10-best-uninstallers-for-windows-11/)
- HiBit has no paid “Pro” edition; pricing trackers record a single free plan — [TheGeeksClub, read 2 Oct 2026](https://www.thegeeksclub.com/platforms/hibit-uninstaller/pricing/)

### Inferences
- Feature-for-feature, HiBit beats Geek (no batch, no monitoring), Revo Free (force/batch/monitoring are Pro-only) and Wise (no batch/monitoring) among free tools; only Bulk Crap Uninstaller matches breadth, and only Uninstalr beats it on measured leftover accuracy.
- The depth is real but uneven: leftover accuracy is strong (2nd), portable-app detection is absent, and the registry/system cleaners are the risky, least-necessary modules — reviewers consistently say the core uninstall path is what matters.
- “No backup before clean” (Purge) conflicts with HiBit’s own registry-backup/restore feature and session backups; the reviewer likely means no automatic full-system backup. Treat the claim as imprecise rather than a hard defect.

### Gaps
- No 2026 head-to-head that measures force-removal success, batch throughput, Store-app removal, or install-monitor accuracy — only leftover counts.
- No independent test of the four new 4.0.10 modules (File & Registry Finder, Duplicate Finder, Disk Analyzer, Connection Manager).

---

## 6. How independent reviewers rate HiBit in 2025–2026 — is it ever named “best free uninstaller”, and what are the criticisms?

### Takeaway
HiBit is consistently described as the most feature-packed **free** uninstaller and is recommended as a top portable/all-in-one pick, and one 2026 comparison names it the overall best free choice. But it is not the default “best uninstaller” of the big English-language outlets (TechRadar’s 2026 list does not include it at all), and the recurring criticisms are a busy interface, a small/opaque developer, thin review coverage, and risky registry tools.

### Cited Findings
- **Named best overall:** freewarehome.tw’s June 2026 comparison gives HiBit ★★★★★ and “最佳整體推薦” (best overall recommendation), with BCUninstaller as best for batch and Revo as most famous — [freewarehome.tw, 18 Jun 2026](https://freewarehome.tw/pc/best-uninstaller-software/)
- **Strongest English praise:** TechSpot’s August 2026 uninstaller round-up calls it “possibly the most feature-packed free option in this group” and says its core uninstall/force-removal/startup features “are the real reasons to use HiBit”; criticisms: busy interface, many unused modules, registry tools best left alone — [TechSpot, 27 Aug 2026](https://www.techspot.com/article/3153-windows-uninstallers/)
- Rankite (Oct 2026): “the free portable tool that keeps showing up in ‘actually, try this one’ forum replies… punches well above its weight, and it deserves a spot on any rescue USB”; criticisms: “Smaller developer, less review coverage… Interface is plain” — [Rankite, 14 Oct 2026](https://rankite.com/blog/best-uninstaller-software)
- iTechGuides (Aug 2026) ranks it **#4 of 10**, “Best completely free all-in-one package”, behind Revo, BCUninstaller and Geek; warns its registry/system tools “require careful judgment” — [iTechGuides, 9 Aug 2026](https://www.itechguides.com/top-10-uninstaller-software-for-windows-11-free-premium/)
- A second iTechGuides piece says HiBit’s “current version is not clearly published”, reflecting how hard the product is to verify while the official site is unstable — [iTechGuides, 8 Aug 2026](https://www.itechguides.com/10-best-uninstallers-for-windows-11/)
- Purge (13 Nov 2026) lists HiBit **#6 of 8**, recommending it only “if you want browser extensions and install monitoring in a free tool”; flags no stated pre-clean backup and no stated support — [Purge Uninstaller, 13 Nov 2026](https://purgeuninstaller.com/blog/best-free-uninstaller)
- IObit’s own vendor blog rates HiBit **4.3/5**, below IObit and Revo (4.5) and Geek (4.4), while acknowledging its free force-uninstall and extras — a self-interested source — [IObit blog, 28 Oct 2026](https://www.iobit.com/en-blog/force-uninstaller.php)
- **Not on the biggest list:** TechRadar’s “Best free software uninstaller of 2026” (last updated 30 May 2024) covers IObit, Wise, Revo, Advanced Uninstaller Pro and Geek — HiBit is absent — [TechRadar](https://www.techradar.com/best/best-free-software-uninstallers)
- Long-form positive review: “I do not believe there is a better or more effective free uninstaller available” — but dated 2021 and pre-4.x — [Dave’s Computer Tips, 10 Aug 2021](https://davescomputertips.com/hibit-uninstaller-freeware-review/)
- A September 2026 safety-focused review declines to call it safe or official: “The available HiBit-branded material… does not reliably establish the current version, publisher identity, digital signature, release history, or whether the download is hosted by the original developer” — [rottenwifi.com, 8 Sep 2026](https://rottenwifi.com/hibit-uninstaller-for-windows-features-safety-download-advice-and-alternatives/)
- Neowin continues to repost each release changelog (4.0.10, 11 Feb 2026) without a scored review — [Neowin](https://www.neowin.net/software/hibit-uninstaller-4010/)

### Inferences
- The “best free uninstaller” title is **contested and source-dependent**: yes from freewarehome.tw (2026) and Dave’s Computer Tips (2021, outdated); “most feature-packed free option” from TechSpot; #4/#6 from iTechGuides/Purge; absent from TechRadar. No 2025–2026 PCWorld/TechRadar/CNET lab review naming it #1 was found.
- Review coverage is thin and partly unreliable: Rankite gets a core feature wrong (says no install monitoring), iTechGuides cannot pin the current version, Purge repeats a backup claim that conflicts with HiBit’s own backup features. This matches the “small developer, less press” criticism.
- The consensus criticism is not that it fails at uninstalling; it is that it is an over-broad suite from a tiny vendor, with registry cleaning as the main risk and no professional support.

### Gaps
- No 2025 or 2026 hands-on review from PCWorld, TechRadar, CNET, Ghacks or Windows Central was found. Ghacks appears to have no HiBit review at all.
- No reviewer has re-tested HiBit after the February 2026 freeze, so all 2026 ratings describe a build that has had no updates for nine months.

---

## 7. Antivirus/Defender flags and HiBitSoft’s reputation as a vendor

### Takeaway
The genuine 4.0.10 build is **unsigned** (compiled by a solo Iranian developer, apparently because code-signing is unobtainable under sanctions) and draws occasional single-engine heuristic detections plus repeated behaviour-based blocks from HIPS/firewall products; no evidence was found of Microsoft Defender broadly detecting the genuine 4.0.10 installer. The bigger security problem is the ecosystem: with the official `.ir` site frequently down, fake “HiBit” sites and cracked “Pro” builds distribute actual malware, and search engines surface them.

### Cited Findings
- **[local inspection]** `HiBitUninstaller.exe` 4.0.10.0: `Get-AuthenticodeSignature` → `NotSigned`; manifest `requestedExecutionLevel level="requireAdministrator"`; PE32 (32-bit).
- Independent file analysis of the official setup (`SHA-256 ef4f82968d2ab81e574d8cddd433c66190947ba5d28ca83bec8034d124a007dc`): “No Digital Signatures… This file is not digitally signed”, `FileVersion 4.0.10.100`, `CompanyName HiBitSoftware`, and a Gridinsoft heuristic label `Hack.Win32.Patcher.dd!n` with “N/A detection rate” — [Gridinsoft file analysis](https://gridinsoft.com/online-virus-scanner/id/ef4f82968d2ab81e574d8cddd433c66190947ba5d28ca83bec8034d124a007dc)
- VirusTotal results recorded by a Japanese review on 13 Feb 2026: setup **1/72** engines, portable ZIP **0/67**; hashes `ef4f82…` (setup) and `986b1e…` (portable) — [hiskip.com](https://www.hiskip.com/free/freesoft/app/uninstall/21294.html)
- VirusTotal count from the same hash is also published by pkgs.win (winget manifest) — [pkgs.win](https://pkgs.win/packages/h/HiBitSoftwareHiBitUninstaller/)
- Behaviour-based blocks: VoodooShield repeatedly blocked HiBit portable (roughly every second reboot) and blocked Installation Monitoring; F-Secure “detected and quarantined Hibit immediately after the distribution started”; ESET and Bitdefender users reported blocks; Bitdefender’s firewall silently blocked HiBit’s update connection — [MalwareTips p.14](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-14); [p.15](https://malwaretips.com/threads/hibit-uninstaller-thread-changelogs-and-discussion.103720/page-15)
- A heuristic web-reputation report on the 3.2.55 portable ZIP (old build) shows a YARAhub alert for “Detect files disabling or modifying Windows Defender, Windows Firewall, or Microsoft Smartscreen” — a generic uninstaller-capability rule, not a malware verdict — [URLQuery report](https://urlquery.net/report/f845b216-1665-4b2d-9aec-b0a4834341bd)
- Fake-site campaign: July 2026 MalwareTips thread — `hibit-uninstaller.com` looks like an official redesign, download triggered ESET, the executable was “detected by many” on VirusTotal; a GitHub “HiBit Uninstaller 3.2.20 Pro Edition Crack” repo spread the same payload; Cloudflare Gateway blocked `direct-download.giize.com` as malware — [MalwareTips “Hibit Uninstaller fake website”, 4 Jul 2026](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/)
- Same thread: “Only hibitsoft.ir is the legit website. Anything else is fake. I just confirmed that the program itself connects to hibitsoft.ir when you check for updates.” Another member: “My only reservation about it is the fact it is not digitally signed (I believe it had sth to do with the imposed sanctions).” — [MalwareTips](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/)
- Search results in 2026 are polluted with look-alike domains (`hibit-uninstaller.com`, `.net`, `.org`, `.app`, `hibituninstaller.com`) that publish “reviews”, “guides” and their own downloads; one openly says it is “an independent informational site rather than the software author’s official website” — [rottenwifi.com](https://rottenwifi.com/hibit-uninstaller-for-windows-features-safety-download-advice-and-alternatives/); [hibituninstaller.com](https://www.hibituninstaller.com/)
- Vendor identity: solo developer Mohammed Raee, Iran; site since 2017; three products (HiBit Uninstaller, HiBit Startup Manager, HiBit System Information); contact via `Support@HiBitSoft.ir`, Gmail and Proton Mail; no company registration, address, VAT number or support portal published — [hibitsoft.ir/About.html](https://www.hibitsoft.ir/About.html)
- Update mechanism: in-app automatic update plus a “Check for updates” menu item that contacts `hibitsoft.ir`; on 4.0.10 the registry keeps `UpdateCheck=1` and a binary `LastUpdateCheck` timestamp under `HKCU\Software\HiBit Uninstaller\Uninstaller` — **[local inspection]**; the domain dependency is confirmed by the winget failure and the MalwareTips statement above — [winget-pkgs #358245](https://github.com/microsoft/winget-pkgs/issues/358245)
- A separate sandbox report of the SnapFiles HiBit download page (June 2026) shows a deceptive download funnel dropping “Pulse Browser” — evidence that even reputable-looking mirrors can serve bundled downloaders for this product — [Joe Sandbox analysis 1901564](https://www.joesandbox.com/analysis/1901564/0/html)

### Inferences
- The **program itself** is not currently mass-flagged by Defender: the two independent VirusTotal snapshots show 1/72 and 0/67, and the only named detection is a single-engine “patcher” heuristic. Users reporting blocks are mostly running HIPS/firewall products reacting to an unsigned admin tool that writes to Program Files and the registry.
- The **distribution channel** is the real risk. A user searching for HiBit in 2026 is more likely to land on a look-alike domain than on the intermittently-dead official site, and at least one such campaign delivered malware in July 2026.
- Being unsigned is both a trust problem and a practical one: SmartScreen/USER_ASSIST warnings, repeated HIPS prompts after every update, and no way for a cautious user to verify publisher identity.
- Vendor reputation: honest, responsive solo developer with a long track record (2018–2026) and unusually generous free feature set, but with no corporate structure, no signed builds, no support SLA, and a single-country hosting dependency that has already taken the product offline for months.

### Gaps
- No Microsoft Defender detection name or Defender-specific false-positive report for the **genuine 4.0.10** installer was found; claims of “Defender flags HiBit” could not be substantiated for 4.x.
- No VirusTotal scan of the current portable 4.0.10 dated later than February 2026 was found, and VirusTotal cannot be queried directly here.
- No public sanctions/legal analysis confirming why the binary is unsigned; the “sanctions” explanation is a forum member’s belief, not a vendor statement.

---

## 8. Bottom line — is HiBit Uninstaller 4.0.10 a healthy, maintained program or a problematic one?

### Takeaway
**Technically healthy, operationally stranded.** 4.0.10 is a capable, stable-feeling build with the deepest free feature set on the market and second-best measured leftover accuracy, but as of November 2026 it is nine months without an update, its official site and updater are intermittently unreachable, its binaries are unsigned, and its look-alike download sites are actively malicious. For a user who already has it installed, it remains usable; for a new deployment in late 2026 it is a maintenance and provenance risk.

### Cited Findings
- Latest release 4.0.10, 2026-02-10; nothing newer on the official changelog/product page, Softpedia, MajorGeeks, Neowin, Uptodown, winget or TechSpot as of 2026-11-16 — [HiBit changelog](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt); [product page](https://www.hibitsoft.ir/Uninstaller.html); [Softpedia](https://www.softpedia.com/get/Tweak/Uninstallers/HiBit-Uninstaller.shtml); [MajorGeeks](https://www.majorgeeks.com/files/details/hibit_uninstaller.html); [Uptodown](https://hibit-uninstaller.en.uptodown.com/windows)
- Nine-month gap against a prior 1–2-month cadence — [HiBit changelog](https://hibitsoft.ir/HiBitUninstaller/Changelog.txt)
- Official site repeatedly offline through 2026 (Jan–May at least), with the developer citing Iran’s internet shutdown — [Reddit](https://www.reddit.com/r/software/comments/1qnckjz/hibit_uninstaller/); [886a.top](https://www.886a.top/archives/890.html); [Portable Freeware](https://www.portablefreeware.com/index.php?id=3108); [winget-pkgs #358245](https://github.com/microsoft/winget-pkgs/issues/358245); [Uninstalr](https://uninstalr.com/blog/windows-uninstaller-performance-comparison-2026/)
- No Pro tier, no ads, donation-funded — [Purge](https://purgeuninstaller.com/blog/best-free-uninstaller); [HiBit product page](https://www.hibitsoft.ir/Uninstaller.html)
- Best-in-class feature breadth, 2nd-of-10 leftover accuracy (89.90%) — [TechSpot](https://www.techspot.com/article/3153-windows-uninstallers/); [Uninstalr 2026](https://uninstalr.com/blog/windows-uninstaller-performance-comparison-2026/)
- Unsigned binaries and an active fake-site malware campaign — [Gridinsoft](https://gridinsoft.com/online-virus-scanner/id/ef4f82968d2ab81e574d8cddd433c66190947ba5d28ca83bec8034d124a007dc); [MalwareTips fake site](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/)
- Window geometry persisted in HKCU with no documented reset; observed stale off-screen and 0×0 values on 4.0.10 — **[local inspection]**
- No vendor FAQ, KB, bug tracker or public issue list; only changelog + email — [hibitsoft.ir](https://www.hibitsoft.ir/); [About](https://www.hibitsoft.ir/About.html)

### Inferences
- “Healthy” in the sense of “does its job”: yes. The core uninstall/leftover/force/batch paths work, the UI is responsive, and the code has not regressed into crashes in 4.0.10.
- “Maintained” in the sense a 2026 buyer should care about: **no**. No security fixes, no compatibility updates, no fresh leftover database, no refreshed AV reputation, and no support channel that survives the site being down.
- For the specific “runs but window does not appear” symptom, the most actionable fix is to reset the persisted window state: exit HiBit and delete `HKCU\Software\HiBit Uninstaller\Uninstaller` (main window) or the offending tool's subkey, then relaunch. If that fails, check Task Manager for an existing hidden instance, check the notification-area overflow for a “Minimize to Tray” icon, and check Defender/HIPS quarantine and the UAC prompt — in that order.
- A cautious 2026 recommendation is: keep 4.0.10 only if already installed and working, download exclusively from `hibitsoft.ir` (or Softpedia/MajorGeeks when it is down) and verify SHA-256, and prefer an actively maintained alternative (Uninstalr for accuracy, BCUninstaller for batch, Geek for a minimal portable tool) for new setups.

### Gaps
- No evidence either way on whether 4.0.10 will receive a 4.1 or security update; the developer’s last message said timing was unknown.
- No confirmed report of a specific 4.0.10 crash-on-start, Windows 11 24H2/25H2 breakage, or Defender detection of the genuine build — absence of reports is not proof of absence, especially with a product this poorly covered.
