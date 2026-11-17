# Free Windows application uninstallers — landscape and feature matrix (position as of 16 November 2026)

All vendor pages below were fetched on **16 November 2026** unless a different check date is stated.
Legend for the matrix: **Yes** = vendor documents it in the free product; **Lim.** = present but limited, or only in the paid tier; **No** = vendor documents its absence, or the paid tier is the only place it appears; **n/d** = not documented on any page I could reach (this is *not* proof the feature is missing).

---

## 1. Which free uninstallers exist and are actively maintained as of November 2026?

### Takeaway
Eight free products remain credible, but only **two are free with no feature paywall**: Bulk Crap Uninstaller (open source) and Uninstalr (freeware with an optional support licence). Geek Uninstaller Free is the best no-cost portable, but its Pro tier owns batch removal and install monitoring. Revo, IObit, Wise, Soft Organizer and CCleaner all keep their strongest removal features behind a paid tier; **Total Uninstall is not free at all** (30-day trial only) and should be dropped from any "free uninstaller" shortlist.

### Cited Findings — catalogue

| Product | Latest version (date) | Licence / price of free tier | What the FREE tier cannot do | Maintained in 2026? |
|---|---|---|---|---|
| **Bulk Crap Uninstaller (BCU)** | **6.3** (7 Sep 2026) — [GitHub release](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller/releases/tag/v6.3) | Apache-2.0, free private **and commercial**, no paid edition — [bcuninstaller.com](https://www.bcuninstaller.com/) | Nothing is held back; there is no paid tier | Yes — 6.0 (3 Mar), 6.1 (6 Mar), 6.2 (9 Jun), 6.3 (7 Sep 2026) — [GitHub API](https://api.github.com/repos/BCUninstaller/Bulk-Crap-Uninstaller/releases?per_page=8) |
| **Uninstalr** | **3.2** (20 Jul 2026) — [uninstalr.com](https://uninstalr.com/) | Freeware; Pro is a **$39 one-time** licence for 5 PCs — [pricing](https://uninstalr.com/pricing/) | Vendor states the free version "currently includes the **same software removal features**"; Pro adds priority support + lifetime updates only | Yes — 3.1 (Jul 2026), 3.2 (20 Jul 2026) — [changelog/blog](https://uninstalr.com/) |
| **Geek Uninstaller Free** | **1.6.0.200** (14 Oct 2026) — [download page](https://geekuninstaller.com/download) | Free **for personal use only**, "No support"; Pro (Uninstall Tool) from **$24.95 lifetime** | No batch removal, no real-time install monitor, no startup manager, no support; commercial use not licensed | Yes — 1.5.4 (19 Aug 2026), 1.5.5 (22 Sep 2026), 1.6.0 (14 Oct 2026) |
| **Revo Uninstaller Free** | **2.7.2** (6 Oct 2026) — [version history](https://www.revouninstaller.com/version-history/) | Freeware; Pro **$24.95** (1 yr, 1 PC) — [free page](https://www.revouninstaller.com/products/revo-uninstaller-free/) | No Forced Uninstall, no Quick/Multiple Uninstall, no extended leftover scan, no real-time monitor/Logs DB, no multi-level backup (secondary sources; Revo's own comparison table renders without check marks — see Gaps) | Yes — 2.6.8 (Feb 2026), 2.7.0 (May 2026), 2.7.2 (Oct 2026) |
| **IObit Uninstaller Free** | **16.1.0** (date not published) — [free page](https://www.iobit.com/en/advanceduninstaller.php) | Freeware; Pro **$16.77/yr** promotional (list $59.93 for 3 PCs) — [Pro page](https://www.iobit.com/en/advanceduninstallerpro.php) | No force-removal of the 4,000+ stubborn-app database, no deep hidden-leftover scan, no preinstalled/bundleware removal, no malicious-extension removal, no real-time monitoring, no 1-click updater, no premium support | Yes (v16 shipped 2025/26; no dated changelog on page) |
| **Wise Program Uninstaller** | **3.3.1** (20 Oct 2026) — [release log](https://www.wisecleaner.com/blog_sort_11.html) | Freeware; PRO **$14.95/yr** (1 yr, 3 PCs) — [product page](https://www.wisecleaner.com/wise-program-uninstaller.html) | Vendor's own Free vs PRO table lists **identical** capabilities for both (see Gaps) | Yes — 3.2.7 (Oct 2025), 3.2.8 (Jan 2026), 3.2.9 (May 2026), 3.3.1 (Oct 2026) |
| **Soft Organizer (free tier)** | **10.50** (date not published) — [chemtable.com](https://www.chemtable.com/soft-organizer.htm) | Free tier with real capabilities; Pro **€6.30** (2 PCs) / **€9** (5 PCs), lifetime use, 1 yr updates — [store](https://www.chemtable.com/order_soft_organizer_online.htm) | No cleanup of leftovers from apps uninstalled *before* Soft Organizer was installed, no silent install, no one-click "new version" installs | Yes (10.x line active) |
| **CCleaner Free** | **7.13.1591** (7.13.1573 released 21 Oct 2026) — third-party tracking, vendor site blocks bots | Freeware; Professional ~$29.95–$44.95/yr — [Softpedia listing](https://www.softpedia.com/get/Security/Secure-cleaning/CCleaner.shtml) | No Software Updater, Driver Updater, Performance Optimizer, full Health Check, scheduled cleaning or priority support; free build shows upgrade prompts | Yes — 7.0 (Oct 2025), 7.11 (Sep 2026), 7.13 (Oct 2026) |
| **Total Uninstall** | **7.6.2** (24 Dec 2025) — [download/release history](https://www.martau.com/uninstaller-download.php) | **NOT free** — "functional for 30 days", then purchase: Essential **$24.95**, Professional **$49.95** (1 PC) — [buy page](https://www.martau.com/uninstaller-buy.php) | Everything after day 30; even the paid Essential edition has no install monitoring | Only just — last release 24 Dec 2025, ~11 months old |
| **Windows Settings > Apps** | Ships with Windows 11 | Included with Windows | No leftover scan, no force removal, no batch, no logging | Microsoft-serviced |
| **winget** | **1.29.380** (21 Sep 2026) — [winget-cli releases](https://api.github.com/repos/microsoft/winget-cli/releases/latest) | Included with Windows (App Installer) | No leftover scan, no backup/restore point, no install monitor | Yes |

Additional catalogue facts:

- **BCU** has **22,520 GitHub stars, 984 forks, 185 open issues**, is **not archived**, last push 7 Sep 2026, Apache-2.0 — [GitHub API](https://api.github.com/repos/BCUninstaller/Bulk-Crap-Uninstaller).
- **BCU 6.3** added custom notes on entries, JSON output and **dry-run** in BCU-console, and **Windows ARM64 support in the portable launcher** — [release notes](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller/releases/tag/v6.3).
- **BCU** detects normal, hidden/protected, damaged, portable apps, Chocolatey, Oculus, Steam, Windows Features, **Windows Store (UWP)** apps and **Windows Updates** in one list — [bcuninstaller.com](https://www.bcuninstaller.com/).
- **Uninstalr** covers 16 app types including Microsoft Store, portable, leftovers, Chocolatey, Ninite, PortableApps.com, Steam, EA, Epic, Riot, GOG, Wargaming, Battle.net, itch.io and Big Fish — [features](https://uninstalr.com/features/).
- **Geek Uninstaller Free** is a **single portable EXE** (4.64 MB ZIP / 3.08 MB 7z) and its 1.6.0.200 build ships a **native ARM64** binary launched by the same EXE — [download](https://geekuninstaller.com/download).
- **Geek Free** explicitly requires **administrator permissions** and supports "32 & 64-bit Windows 11/10/7/8/8.1, including Windows 11/10 on ARM" — [download page compatibility block](https://geekuninstaller.com/download).
- **Revo** ships Free and Pro as separate codebases with different version numbers (Free **2.7.2**, Pro **5.5.4**) — [Pro page](https://www.revouninstaller.com/products/revo-uninstaller-pro/).
- **Soft Organizer** requires **administrator rights** and supports Windows 11/10/8/7 32- and 64-bit — [system requirements](https://www.chemtable.com/soft-organizer.htm).
- **winget** can uninstall apps it did not install ("`winget list` will display more than just apps installed with winget… you may still use winget commands to remove these apps"), and supports multiple IDs in one command — [Microsoft Learn](https://learn.microsoft.com/en-us/windows/package-manager/winget/uninstall).

### Inferences
- The actively-maintained, free-without-paywall set in Nov 2026 is exactly **BCU and Uninstalr**. Geek Free is free for personal use but gates batch removal and install monitoring behind Pro. Everything else is either feature-gated (Revo, IObit, Wise, Soft Organizer, CCleaner) or trialware (Total Uninstall).
- Release cadence is a decent maintenance proxy: BCU 4 releases in 2026, Wise 4, Revo 3, Geek 3, Uninstalr 2, CCleaner 3+; Total Uninstall has shipped nothing in 11 months.
- Two vendors' own pages are internally inconsistent (IObit free-vs-Pro, Wise free-vs-Pro), which means "free tier limits" for those two cannot be stated with full confidence from vendor material alone.

### Gaps
- **Revo Free's exact boundary is unverifiable from Revo's own HTML.** The comparison table on the Free/Pro pages renders as empty cells (checkmark images are stripped), so row-to-edition assignment is lost. Secondary sources disagree: [iTechGuides (9 Nov 2026)](https://www.itechguides.com/bulk-crap-uninstaller-or-revo-uninstaller-which-windows-tool-should-you-use) says Free has **no** forced or batch uninstall, as does [bretech (22 Aug 2026)](https://www.bretech.net/blog/revo-uninstaller-free-vs-pro); but a different [iTechGuides article (9 Aug 2026)](https://www.itechguides.com/revo-uninstaller-for-windows) says Free **does** include Quick/Multiple and Forced Uninstall. [RottenWiFi (19 Sep 2026)](https://rottenwifi.com/revo-uninstaller-review-is-it-the-right-tool-for-you) calls them "edition-limited". Treat Revo Free's forced/batch support as **unconfirmed**.
- **Wise Free vs PRO is undefined.** Wise's pricing block lists the same five capabilities ("Securely and completely uninstall apps / Delete stubborn or unlisted apps / Remove browser extensions / Analyze software health / Premium Technical Support") under **both** Free and PRO at $14.95/yr — [product page](https://www.wisecleaner.com/wise-program-uninstaller.html). No page states what the money buys beyond support.
- **IObit contradicts itself on real-time monitoring and force removal.** The Free 16 page markets "Real-Time Install Monitoring" and "Force Removal" as free features, while the Pro page's own "Free vs PRO" block lists *real-time monitoring of system changes* and *4,000+ stubborn apps* as **PRO** — [free page](https://www.iobit.com/en/advanceduninstaller.php) vs [Pro page](https://www.iobit.com/en/advanceduninstallerpro.php).
- **IObit, Wise, Soft Organizer, CCleaner publish no release date** on the pages I could reach for their current build; only version strings (16.1.0, 3.3.1, 10.50, 7.13.1591). Wise's date comes from its blog, CCleaner's from third parties.
- **No Uninstalr source-code repository was found.** `github.com/marcusportmann/uninstalr` returns 404; no official repo is linked from uninstalr.com. It appears to be closed-source freeware.

---

## 2. Feature matrix — what each free tier actually does

### Takeaway
Only **BCU** and **Uninstalr** combine leftover scanning, forced removal, batch and unattended/quiet uninstall **at zero cost**. Geek Free is the best single-file portable. Install monitoring (tracing new installs) is effectively a **paid-only** feature across the board — only Soft Organizer's free tier documents it. No vendor publishes certification for specific Windows 11 builds (24H2/25H2/26H2); ARM64 builds are documented only by Geek (native) and BCU (portable launcher).

### Cited Findings — matrix

| Product (free tier) | Leftover / residue scan | Forced removal of broken entries | Batch / bulk uninstall | Quiet / silent / unattended | Install monitor (trace) | Restore point / backup before removal | Portable mode | Store / UWP apps | Win 11 builds certified | Native ARM64 | Digitally signed (evidence) | Admin rights required |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| **BCU 6.3** | Yes | Yes | Yes | Yes | n/d | Partial (file backups; no restore point documented) | Yes (settings in one file) | Yes | "Windows Vista or newer" (no build list) | Yes (portable launcher, 6.3) | n/d | n/d |
| **Uninstalr 3.2** | Yes | Yes | Yes | Yes (unattended) | No | No built-in; vendor advises manual backup | Yes (single EXE) | Yes | "Windows 11, 10, 8 and 7" | n/d | n/d | n/d |
| **Geek Free 1.6.0.200** | Yes ("Clean Removal") | Yes ("Force Removal") | Lim. (Pro only) | n/d | Lim. (Pro only) | n/d | Yes (single EXE) | Yes | "Windows 11/10/7/8/8.1 incl. ARM" | Yes (native) | Signed since 1.3.0.30 / SHA2 since 1.3.5.56 (historical) | **Yes** |
| **Revo Free 2.7.2** | Yes | Lim. (Pro, unconfirmed) | Lim. (Pro, unconfirmed) | n/d | No (Pro) | n/d | Yes (free portable ZIP) | Yes | "Windows 7, 8, 8.1, 10, 11, Server" | n/d | Signed since v1.80 (2009, historical) | n/d |
| **IObit Free 16.1.0** | Yes ("auto leftover cleanup") | No (Pro) | Yes | n/d | No (Pro; free page claims otherwise) | n/d (Pro page: Pro creates restore point) | n/d | Yes (39+ preinstalled + Store) | "Windows 11/10/8.1/8/7/Vista/XP" | n/d | n/d | n/d |
| **Wise WPU 3.3.1** | Yes | Yes | n/d (batch extension removal only) | n/d | n/d | n/d (Restore Center exists) | Yes ("installation-free") | Yes (UWP/Universal) | "Windows 11, 10, Vista and up" | n/d | n/d | n/d |
| **Soft Organizer 10.50** | Yes (for untracked apps) | n/d | Yes | n/d | **Yes** (tracked installs) | Yes (automatic backups) | n/d | Yes (UWP) | "Windows 11/10/8/7" | n/d | n/d | **Yes** |
| **CCleaner Free 7.13** | Yes (v7 uninstall engine) | n/d | Yes (batch mode, v7) | n/d | n/d | n/d | No (v7 has no portable) | n/d | "Windows 11, 10, 8.1" | Yes (since 7.0) | n/d | n/d |
| **Total Uninstall 7.6.2** (trial) | Yes | Yes | n/d | n/d | Lim. (Professional/Ultimate only) | Yes (backup + restore) | Lim. (paid Technician) | n/d | "Windows 11 … Server 2025" | n/d | n/d | n/d |
| **Settings > Apps** | No | No | No | No | No | No | n/a | Yes | Ships with Windows | n/a | Microsoft-signed OS component | Per-app prompt |
| **winget 1.29.380** | No | Yes (`--force`) | Yes (multiple IDs) | Yes (`--silent`) | No | No | n/a | n/d | Ships with Windows | n/a | Microsoft-signed OS component | Per-app prompt |

**Per-row sources**

- **BCU** — features list ("find and remove leftovers", "force uninstall", "uninstall any number of applications in a single batch", "quietly uninstall many uninstallers that don't support silent uninstallation", "fully portable, settings are saved to a single file", Windows Store apps, Windows Updates) — [bcuninstaller.com](https://www.bcuninstaller.com/); ARM64 launcher — [v6.3 notes](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller/releases/tag/v6.3); a file-backup mechanism is implied by the v6.3 fix "Do not offer to send access denied error during junk backup creation". BCU verifies *other* apps' uninstaller certificates ("verification of uninstaller certificates") but publishes nothing about signing its own binaries.
- **Uninstalr** — batch, unattended, leftovers, portable-or-setup, 16 app types, removal preview with exclusions — [features](https://uninstalr.com/features/); install monitoring **not available** — [everythingxiaomi fact table, checked 23 Sep 2026](https://everythingxiaomi.com/apps/uninstalr/) (low-authority aggregator; flagged), contradicted by a **2024** German review that says it "supports monitoring of new installations" — [IT-Administrator, 17 Apr 2024](https://www.it-administrator.de/Download-der-Woche-Uninstalr) (historical).
- **Geek Free** — clean + force removal, Store apps, portable single EXE, native x64/ARM64, admin required — [geekuninstaller.com](https://geekuninstaller.com/) and [download](https://geekuninstaller.com/download); Pro-only batch/monitor/startup manager — [download page comparison](https://geekuninstaller.com/download); signature history — release notes 1.3.0.30 (18 Apr 2014) and 1.3.5.56 (31 Jan 2015).
- **Revo Free** — leftovers, Windows Apps, Hunter Mode, 8 tools — [free page](https://www.revouninstaller.com/products/revo-uninstaller-free/); Pro-only extended scan / real-time monitor + Logs DB / multi-level backup — [Pro page](https://www.revouninstaller.com/products/revo-uninstaller-pro/); restore-point creation has existed in the Freeware line since v1.40 (29 Nov 2007) and was reinforced in 2.6.0 (17 Jun 2025) — [version history](https://www.revouninstaller.com/version-history/).
- **IObit Free** — free list: "batch uninstall, Windows app removal, drag & drop app to uninstall, auto leftover cleanup" vs Pro list — [Pro page](https://www.iobit.com/en/advanceduninstallerpro.php); free marketing claims real-time monitoring and force removal — [free page](https://www.iobit.com/en/advanceduninstaller.php).
- **Wise** — force uninstall, custom uninstall, Software Health, browser-extension batch removal, "installation-free", Windows 11/10/Vista+ — [product page](https://www.wisecleaner.com/wise-program-uninstaller.html); Restore Center referenced in 3.2.8 notes — [release log](https://www.wisecleaner.com/blog_sort_11.html).
- **Soft Organizer** — free capabilities list (trace search, UWP removal, automatic backups, multi-select removal, tracked installation), Pro-only leftovers-of-removed-apps / silent install / version updates, "Administrator rights" — [chemtable.com](https://www.chemtable.com/soft-organizer.htm); pricing — [store](https://www.chemtable.com/order_soft_organizer_online.htm).
- **CCleaner** — v7 uninstaller "new built-in uninstall engine… batch mode… clean up leftover files", ARM64 since 7.0, no portable in v7, free tier shows upgrade prompts — [free-codecs CCleaner 7.13 review](https://free-codecs.com/download/ccleaner.htm) (independent download portal, not vendor); version 7.13.1591.0 listed 3 Nov 2026 — [Softpedia](https://www.softpedia.com/get/Security/Secure-cleaning/CCleaner.shtml). The vendor page `ccleaner.com/ccleaner/version-history` exists but returns **HTTP 403** to automated fetches.
- **Total Uninstall** — feature/edition table ("Monitor installation of new programs: No / Yes / Yes" for Essential/Professional/Ultimate; "Backup the uninstalled program: Yes") — [buy page](https://www.martau.com/uninstaller-buy.php); 7.6.2 dated 2025-12-24, "Windows 11 and Windows Server 2025 compatibility update" — [release history](https://www.martau.com/uninstaller-download.php).
- **Settings > Apps** — the Settings path "Start > Settings > Apps > Apps & features > More > Uninstall" is documented by Microsoft as the alternative to `winget uninstall` — [Microsoft Learn](https://learn.microsoft.com/en-us/windows/package-manager/winget/uninstall).
- **winget** — `--silent`, `--force`, `--purge`, multiple IDs in one invocation, and removal of apps not installed by winget — [Microsoft Learn](https://learn.microsoft.com/en-us/windows/package-manager/winget/uninstall).

### Inferences
- For a home user the practical differentiator is **batch + forced + leftovers at $0**, which only BCU and Uninstalr deliver. Revo/IObit/Geek make you choose between "free but one-at-a-time" and paying.
- "Install monitor" is the single feature that is almost never free: Geek, Revo and IObit gate it; Uninstalr does not have it; only Soft Organizer's free tier documents it. If tracing installs matters, Soft Organizer Free is the only zero-cost option found.
- **Windows 11 build support is marketing, not certification.** Every vendor says "Windows 11" and stops there; none names 24H2, 25H2 or 26H2. Because 25H2 (build 26200) and 26H2 (build 26300) are annual feature updates on the same Windows 11 platform, both on the General Availability Channel, ordinary Win32 uninstallers are unlikely to break — but that is an inference, not a vendor guarantee. See §5 for Microsoft's own servicing data.
- Portable mode is a genuine tie-breaker: BCU, Uninstalr and Geek Free are all fully portable; Revo offers a free portable ZIP; CCleaner 7 dropped portable; IObit and Soft Organizer document none.

### Gaps
- **No independent lab test of residue-removal accuracy was found.** Uninstalr's own [benchmarks page](https://uninstalr.com/benchmarks/) is vendor-run marketing and should be flagged as such; BCU publishes no benchmark claims. Any "removes more leftovers" statement in the final report must be attributed to the vendor, not treated as measured fact.
- **Digital signatures could not be verified for BCU, Uninstalr, IObit, Wise, Soft Organizer, CCleaner or Total Uninstall.** Vendors do not publish signing statements and I did not download and run `Get-AuthenticodeSignature` on each binary. Only Revo (2009) and Geek (2014–2015) have dated signing claims in their changelogs, and those are historical, not proof about the 2026 builds.
- **Admin-rights requirements are undocumented** for every product except Geek ("requires administrator permissions") and Soft Organizer ("Administrator rights"). BCU/Uninstalr can certainly *launch* unelevated, but whether a machine-wide uninstall completes without elevation is untested here.
- **ARM64 support is only documented by Geek (native) and BCU (portable launcher).** No ARM64 claim exists on the Uninstalr, Revo, IObit, Wise, Soft Organizer or Total Uninstall pages I fetched; absence may reflect page staleness rather than missing builds.
- **Quiet/silent uninstall for the free tiers of Revo, IObit, Wise, Soft Organizer and CCleaner is undocumented.** Revo's silent behaviour is described only for Pro's Quick Uninstall.
- The matrix's **n/d** cells are the weakest part of this research; they should be presented as "not documented", never as "does not exist".

---

## 3. Which are genuinely free forever, and which are freemium that nags?

### Takeaway
Only **BCU** is unambiguously free forever with no commercial tier at all. **Uninstalr** is free forever in practice — the paid licence buys support and updates, not features — and is the only vendor explicitly promising "no nag screens". The rest are freemium: usable free, but with a paid tier that owns the features a home user is most likely to want next.

### Cited Findings

| Class | Products | Evidence |
|---|---|---|
| **Free forever, no paid edition** | **BCU** | Apache-2.0; "free (as in speech *and* beer)"; "can be used in both private and commercial settings for free and with no obligations" — [bcuninstaller.com](https://www.bcuninstaller.com/). Independent confirmation that "there is no paid BCU edition" — [iTechGuides, 9 Nov 2026](https://www.itechguides.com/bulk-crap-uninstaller-or-revo-uninstaller-which-windows-tool-should-you-use) |
| **Free forever, paid tier = support only** | **Uninstalr** | "Freeware. No trials, nag screens or spyware." — [homepage](https://uninstalr.com/); "The free version currently includes the same software removal features" — [pricing](https://uninstalr.com/pricing/); Pro $39 one-time = "Free updates & new features for life", "Lifetime Premium Technical Support" |
| **Free for personal use only, feature-gated Pro** | **Geek Uninstaller Free** | "FREE for personal use… Personal use only. No support." vs Pro "from $24.95 life-time license" with real-time monitor, startup manager, batch removal — [download page](https://geekuninstaller.com/download) |
| **Freemium, feature-gated** | **Revo Free** | Free 2.7.2 vs Pro 5.5.4; Pro adds extended scan, real-time monitor + Logs DB, multi-level backup, unlimited PCs, USB use; Pro $24.95/yr — [free](https://www.revouninstaller.com/products/revo-uninstaller-free/) / [Pro](https://www.revouninstaller.com/products/revo-uninstaller-pro/) |
| **Freemium, feature-gated + on-site promotions** | **IObit Free** | Pro-only list includes 4,000+ stubborn apps, deep hidden leftovers, bundleware removal, malicious extensions, monitoring, updater, support; Pro $16.77/yr promo. The vendor page itself served a Black Friday "90% OFF" interstitial when fetched — [free](https://www.iobit.com/en/advanceduninstaller.php) / [Pro](https://www.iobit.com/en/advanceduninstallerpro.php) |
| **Freemium, boundary unclear** | **Wise Program Uninstaller** | Free and PRO columns list identical capabilities; PRO $14.95/yr — [product page](https://www.wisecleaner.com/wise-program-uninstaller.html) |
| **Freemium, feature-gated** | **Soft Organizer** | Pro-only: leftovers of already-uninstalled apps, silent install, new-version installs; Pro €6.30 / €9 — [chemtable.com](https://www.chemtable.com/soft-organizer.htm) |
| **Freemium, nags documented** | **CCleaner Free** | "The free build has no trial clock and never stops working, but it does show upgrade prompts and promotional offers" — [free-codecs](https://free-codecs.com/download/ccleaner.htm) (independent, not vendor) |
| **Not free at all** | **Total Uninstall** | "Total Uninstall is functional for 30 days. After 30 days… you must purchase and register your copy." — [buy page](https://www.martau.com/uninstaller-buy.php) |

### Inferences
- The only zero-cost, zero-paywall, zero-commercial-pressure option is **BCU**; it is also the only one whose source can be audited, which matters for a tool that deletes registry keys.
- Uninstalr's "same features in free" claim is a vendor promise, not an independently verified one, but it is unusually explicit and paired with a "no nag screens" claim — worth quoting with attribution.
- For a home user, "freemium" here is not a scam: Revo/IObit/Geek free tiers all remove programs and scan basics. The cost is that the *next* problem (a broken uninstaller, 20 apps to clear) is exactly the paywalled one.

### Gaps
- **No measurement of in-app nag frequency** exists for any product. The only nag statements found are vendor self-descriptions (Uninstalr) and one third-party sentence about CCleaner. Claims like "IObit nags constantly" are widely repeated online but were not sourceable to a dated, independent test in this pass.
- **IObit/Wise/CCleaner bundleware in the free installer** (extra offers during setup) was not verified — no source checked and no installer run.

---

## 4. What should a single home/laptop user on Windows 11 pick?

### Takeaway
**Uninstalr Free** is the best default for one home machine: genuinely free with no feature paywall, no nags claimed, portable or installed, batch and unattended removal, and a pre-removal preview of exactly what will be deleted. **BCU** is the better pick for anyone who wants an auditable open-source tool, or who is clearing a whole machine. **Geek Uninstaller Free** is the best "keep it on a USB stick" fallback. Routine removals can stay in **Settings > Apps**; use `winget uninstall --silent` only for scripted clean-up.

### Cited Findings
- Uninstalr requires no purchase for removal features, is 7.8 MB, portable or setup, supports Store apps and 15 other app types, shows removal paths before deleting with per-path exclusion — [uninstalr.com](https://uninstalr.com/), [features](https://uninstalr.com/features/), [pricing](https://uninstalr.com/pricing/).
- Uninstalr's own guidance is to review the removal list and create a backup first ("Uninstalr is like a safety razor… If you don't know what you are doing, you can hurt yourself") — [uninstalr.com](https://uninstalr.com/). This is a candid vendor warning worth passing to the reader.
- BCU is Apache-2.0, 22.5k stars, 6.3 released 7 Sep 2026, handles Store apps/Steam/Chocolatey/portable/Windows Updates, batch + quiet + force + leftovers, fully portable — [bcuninstaller.com](https://www.bcuninstaller.com/), [GitHub](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller).
- Geek Free is a single EXE, native x64 and ARM64, force removal, Store apps, but personal-use-only and no batch/monitor — [geekuninstaller.com](https://geekuninstaller.com/download).
- Windows itself provides a no-tool path: Settings > Apps > Apps & features, or `winget uninstall --silent --force` for scripted cases — [Microsoft Learn](https://learn.microsoft.com/en-us/windows/package-manager/winget/uninstall).

### Inferences
- Recommended stack for one home laptop: **Uninstalr (primary) + Settings > Apps (routine) + Geek on a USB stick (rescue)**. Substitute BCU as primary if open-source auditability or bulk machine-clearing is the priority.
- Do **not** recommend Total Uninstall in a free-tools article; it is trialware and its last release is 11 months old.
- Treat Revo Free and IObit Free as "fine but paywalled at the point of difficulty"; treat CCleaner Free as a cleaner that happens to have an uninstaller, with documented upgrade prompts.

### Gaps
- No hands-on testing was possible in this pass: no installer was downloaded, run, or measured for residue-removal accuracy, speed, or nag behaviour. All capability statements are vendor-documented or third-party-reported, not observed.
- No source establishes which tool is safest on a *specific* 25H2/26H2 build; the recommendation rests on feature fit and maintenance cadence, not on compatibility testing.

---

## 5. Platform context that changes the question: 24H2 is out of servicing for Home/Pro

### Takeaway
As of November 2026 the premise "Windows 11 24H2 and 25H2" is already stale: **24H2 Home/Pro reached end of updates**, 25H2 is supported to Oct 2027, and **26H2 (build 26300) is the current release**, GA on 29 Sep 2026. A November 2026 buyer is on 25H2 or 26H2, not 24H2.

### Cited Findings
- Windows 11 current versions table: **26H2** GA 2026-09-29, end of updates 2028-10-10 (Home/Pro), build 26300.9974; **26H1** GA 2026-02-10, build 28000; **25H2** GA 2025-09-30, end of updates 2027-10-12, build 26200.9974; **24H2** GA 2024-10-01, **"End of updates"** for Home/Pro, Enterprise/Education to 2027-10-12, build 26100.9974 — [Microsoft Learn, Windows 11 release information, page updated 2026-11-13](https://learn.microsoft.com/en-us/windows/release-health/windows11-release-information).
- 26H1 "is scoped to support new devices… and is not designed as a feature update for existing devices. This version is not offered as an in-place update from 24H2 or 25H2" — [same page](https://learn.microsoft.com/en-us/windows/release-health/windows11-release-information).
- Windows 11 feature updates ship annually in H2 with 24 months of Home/Pro support — [same page](https://learn.microsoft.com/en-us/windows/release-health/windows11-release-information).

### Inferences
- Any article framed as "best uninstaller for 24H2/25H2" should be reframed to "25H2/26H2", or written generically as "Windows 11", because 24H2 Home/Pro no longer receives updates.
- Since vendors only claim generic "Windows 11" support, the honest statement is: all eight free tools are expected to work on 25H2/26H2 (same Win32/registry/MSI surface), but none certifies specific builds.

### Gaps
- No vendor publishes a per-build compatibility matrix, and no Microsoft document lists third-party uninstaller compatibility. The 25H2/26H2 expectation is reasoned, not tested.
