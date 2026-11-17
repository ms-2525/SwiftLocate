# Trustworthiness, Safety and Privacy of Free Windows Uninstallers (position as of November 2026)

Scope note: covers IObit Uninstaller, Piriform/Gen CCleaner, Revo Uninstaller (VS Revo Group), WiseCleaner (Wise Registry Cleaner / Wise Care 365 / Wise Force Deleter), HiBit Uninstaller (HiBitSoft), Bulk Crap Uninstaller (BCUninstaller/BCU) and, where relevant, Geek Uninstaller. "Current" means the vendor's shipping product as of Nov 2026; older incidents are labelled with their year and whether they were fixed.

Epistemic warning that shapes several findings: the domains `hibit-uninstaller.net`, `hibit-uninstaller.org` and `hibit-uninstaller.com` are **not** the HiBit publisher's site (the publisher is `hibitsoft.ir`). The first two publish SEO articles about "SmartScreen and Defender false positives" and state on their own download page that they are "**not** the software publisher"; the third was reported in July 2026 to serve a malicious download. Any research that lands on those domains and treats their "it's just a false positive" framing as vendor/AV evidence is being misled.

---

## Q1. Which uninstaller vendors have shipped ads, bundleware, "offers", upsell pop-ups, or unwanted background components — with specifics and dates?

### Takeaway
Four of the six vendors have a documented history of monetising the installer or the UI: IObit (bundled third-party apps in the Uninstaller installer itself, plus a PUP classification by Malwarebytes), Piriform/CCleaner (Microsoft ships a Defender detection specifically for CCleaner installers that bundle third-party software), WiseCleaner (multiple AV vendors classify its registry cleaner as a PUP/junkware), and Revo (a free-version ad panel in 2016, withdrawn within weeks). HiBit's official installer is clean in the AV sense but unsigned and impersonated by malware sites; BCU is ad-free and open source. "Upsell" is universal and mostly benign; "bundleware" is the line that matters, and only IObit and CCleaner have primary-source evidence of it.

### Cited Findings

**IObit — bundleware in the installer, plus PUP classification**
- IObit's own user forum contains a thread titled "Annoyances" in which a user reinstalling IObit Uninstaller from iobit.com reports: "Well, dammit, I got two bundleware apps again" — [IObit forums, topic 28262](https://forums.iobit.com/topic/28262-annoyances) (thread date not shown in retrieved page).
- A January 2022 r/assholedesign post documents IObit Uninstaller offering third-party programs during setup without disclosing them on the install screen — the poster notes IObit Uninstaller "has a 'bundleware' tab, yet doesnt put all the software it bundles itself in there. At no point doing installation does it even tell you about these 3 programs." — [Reddit r/assholedesign, Jan 2022](https://reddit.com/r/assholedesign/comments/s6z80h/iobit_uninstaller_has_a_bundleware_tab_yet_doesnt). Commenters in the same thread and on IObit's forum state the bundle is technically opt-out but buried — [IObit forums profile reply on opt-out visibility](https://forums.iobit.com/profile/86870-soren-arelia).
- Malwarebytes added IObit Advanced SystemCare 10 to its PUP/PUA detections in April 2017; IObit responded with a public press release attacking Malwarebytes — [CitizenWire/IObit statement, 5 Apr 2017](https://citizenwire.com/2017/04/05/news-statement-from-iobit-iobit-to-take-a-stand-against-vicious-competition); Malwarebytes' own forum states "Research has determined Advanced System Care by iObit has enough criteria to be detected as a PUP" — [Malwarebytes forums, topic 198901](https://forums.malwarebytes.com/topic/198901-advanced-system-care-pup/). Malwarebytes staff later clarified the detection is behaviour-based, not a malware verdict — [Malwarebytes forums, topic 249070](https://forums.malwarebytes.com/topic/249070-why-does-advanced-systemcare-keep-being-removed).
- IObit products have also been listed in community "Installers Hall of Shame" for toolbar bundling — [BleepingComputer forum thread citing calendarofupdates.org](https://bleepingcomputer.com/forums/t/623404/iobit-advanced-system-care) (secondary/community source).
- Current product line is IObit Uninstaller 16 — [IObit pressroom](https://www.iobit.com/en/pressroom-iobit-uninstaller-16-brings-advanced-software-uninstall-and-relocation-775.php) (undated on page). No primary source was found showing that bundling was removed in v16.

**Piriform / CCleaner — Microsoft maintains a bundler detection for it**
- Microsoft Defender's encyclopedia entry `PUA:Win32/CCleaner`, published and last updated **19 Aug 2020**, was renamed to `PUA:Win32/PiriformBundler` and "detects installers for Piriform applications that bundle unnecessary applications or applications that are not published by Piriform" — [Microsoft Security Intelligence, PUA:Win32/CCleaner](https://www.microsoft.com/en-us/wdsi/threats/malware-encyclopedia-description?Name=PUA:Win32/CCleaner&ThreatID=277099). This is the single strongest primary-source statement that CCleaner's installer has carried third-party bundles.
- CCleaner's current download page is a dense upsell funnel (Professional "33% off $29.95", Professional Plus "38% off $39.95", "Get CCleaner Pro") — [ccleaner.com/ccleaner/download](https://ccleaner.com/ccleaner/download) (accessed Nov 2026). Upsell, not bundleware.
- No 2025–2026 source was found confirming whether the current CCleaner installer still bundles third-party offers. The Defender PUA definition still exists, which is suggestive but not proof of current behaviour — see Gaps.

**WiseCleaner — registry cleaner classified as PUP/junkware by several vendors**
- Trend Micro's encyclopedia lists `PUA.Win32.WiseCleaner.A` with the alias `Hoax.Win32.DeceptPCClean.lhc` (Kaspersky) — [Trend Micro Threat Encyclopedia](https://trendmicro.com/vinfo/us/threat-encyclopedia/malware/pua.win32.wisecleaner.a) (no publication date shown on the retrieved page).
- Malwarebytes shipped `PUP.Optional.WiseRC` against Wise Registry Cleaner; WiseCleaner published a rebuttal calling it a false positive — [WiseCleaner blog, 7 Dec 2016](https://wisecleaner.wordpress.com/2016/12/07/solution-for-wise-regitery-cleaner-being-reported-as-a-pup-and-blocked-by-antivirus). Malwarebytes users documented 89 detections from Wise Registry Cleaner on one machine — [Malwarebytes forums, topic 195172](https://forums.malwarebytes.com/topic/195172-how-to-permanently-and-completely-allow-wise-registry-cleaner).
- G DATA classified Wise Care 365 as `Junkware (PUP): Win32.Application.Agent.12J`; WiseCleaner's own forum acknowledged the detection and called it incorrect — [WiseCleaner forum thread 18972](https://forum.wisecleaner.com/?/topic/18972-solved-g-data-incorrectly-detects-wise-care-365-as-a-pup-and-removes-it/).
- WiseCleaner's marketing still sells registry cleaning as a benefit ("Easily clean up your Windows PC and fix registry issues—for free") — [wisecleaner.com](https://www.wisecleaner.com/) (accessed Nov 2026).

**Revo — a free-version ad panel, introduced and withdrawn in 2016**
- Revo Uninstaller Free 2.0.0 introduced an advertisement panel in the free app; version 2.0.1 removed it — [Ghacks, 19 Sep 2016](https://www.ghacks.net/2016/09/19/revo-uninstaller-free-2-0-1-removes-ad-panel/). This was a UI ad, not bundleware.
- Current Revo Free (v2.7.2) is a straight free/pro upsell ("You could also try Revo Uninstaller Pro for 30 days... No credit card required") with no third-party offers visible on the product page — [revouninstaller.com Revo Uninstaller Free](https://www.revouninstaller.com/products/revo-uninstaller-free/) (accessed Nov 2026).
- No source was found documenting bundleware, adware or PUP classification for Revo.

**HiBit — no ads/bundleware evidence in the genuine build, but heavy impersonation**
- The official product page lists the installable and portable builds (v4.0.10) with no third-party offer — [hibitsoft.ir/Uninstaller.html](https://hibitsoft.ir/Uninstaller.html) (accessed Nov 2026).
- No ad, bundleware or PUP report was found against the genuine `hibitsoft.ir` build; long-running forum users describe it as "always safe to use" from the official site — [MalwareTips, 4 Jul 2026](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/).
- The lookalike domains `hibit-uninstaller.org` / `.net` publish "SmartScreen and Defender: false positives on small utilities" articles (dated 3 Apr 2026) that coach readers to treat detections as reputation noise — [hibit-uninstaller.net blog](https://hibit-uninstaller.net/blog/smartscreen-and-defender-false-positives.html). The `.org` download page admits "We are **not** the software publisher" — [hibit-uninstaller.org/download.html](https://hibit-uninstaller.org/download.html). These are SEO/affiliate pages, not vendor statements.

**Open source (BCU) — no monetisation at all**
- BCU is Apache-2.0, ad-free, with no installer offers — [GitHub BCUninstaller/Bulk-Crap-Uninstaller](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller) (22.5k stars, accessed Nov 2026).

### Inferences
- Bundleware correlates with business model, not with nationality: IObit and CCleaner monetise the install flow (IObit also sells driver updater/ASC), whereas Revo and BCU monetise via Pro licences/donations.
- A user who clicks "next" through an IObit or CCleaner installer will very likely end up with software they did not intend; the harm is unwanted software and support burden rather than malware.
- The HiBit "false positive" narrative circulating in 2026 comes substantially from lookalike/affiliate sites, so the noise around HiBit is at least partly manufactured.

### Gaps
- No source found confirming whether the **current (2026)** CCleaner or IObit Uninstaller installers still bundle third-party apps; the evidence is 2017–2022 vintage plus a still-live Defender PUA definition.
- No primary source found documenting hidden **scheduled tasks or services** installed by any of these uninstallers specifically. IObit/CCleaner/Wise all ship auto-update/monitoring components in their suites, but I could not verify uninstaller-specific persistence with a dated primary source.
- Thread dates for the IObit forum "Annoyances" post and the Trend Micro PUA page could not be established from the retrieved pages.

---

## Q2. Company history and controversies: IObit (2009–2012 database/certificate claims, FTC), Piriform CCleaner (2017 supply chain, current ownership/telemetry), Revo, WiseCleaner, HiBitSoft, open source

### Takeaway
IObit's documented 2009–2012 controversy is **database/IP theft**, not a certificate incident, and there is **no FTC action against IObit** — the FTC's registry-cleaner/PC-repair enforcement hit Restoro/Reimage and Office Depot/Support.com. CCleaner's 2017 supply-chain compromise is real, was fixed within about a month, and the product now sits inside Gen Digital (Norton/Avast), which also inherited the 2019–2020 Jumpshot telemetry scandal; CCleaner still discloses optional anonymous usage reporting. Revo (Bulgaria) and HiBitSoft (Iran) are small independent shops with no supply-chain incident on record.

### Cited Findings

**IObit: database theft, denial, settlement — no certificate incident, no FTC case**
- Malwarebytes publicly accused IObit of copying its malware-signature database into IObit Security 360 on **3 Nov 2009**, with a formal press release and threat of legal action — [Malwarebytes press release, 3 Nov 2009](https://press.malwarebytes.com/2009/11/03/malwarebytes-iobit-stole-our-signatures-database); contemporaneous CNET coverage — [CNET, Nov 2009](https://www.cnet.com/news/privacy/malwarebytes-accuses-rival-of-software-theft/).
- Malwarebytes documented the method (a unique "canary" signature appearing in IObit's database) — [Malwarebytes forums, "IOBit Theft Conclusion"](https://forums.malwarebytes.com/topic/33217-iobit-theft-conclusion).
- IObit denied it at the time: "We have never used or copied the database of any other company" — [IObit blog declaration, archived 17 Jan 2010](https://web.archive.org/web/20100117070321/http:/blog.iobit.com/archives/95.html).
- A settlement did occur; IObit's own forum states the competing product "was discontinued (alas) as part of the settlement with MBAM" — [IObit forums, final declaration thread](https://forums.iobit.com/topic/6874-the-final-declaration-on-malwarebytes-issue-released-on-nov-13th-2009). Terms and any payment were not disclosed in any source found.
- **No FTC enforcement action against IObit was found.** The FTC's relevant "PC cleaner / repair" cases are Restoro and Reimage ($26 million, March 2024) — [FTC press release, 2024](https://ftc.gov/news-events/news/press-releases/2024/03/tech-support-firms-will-pay-26-million-settle-ftc-charges-they-deceived-consumers-buying-repair) — and Office Depot/Support.com ($35 million) — [FTC coverage](https://www.legal500.com/intelligence/united-states/media-telecoms-it-entertainment/ftc-gets-%2435m-settlement-in-case-alleging-deceptive-marketing-of-computer-repair-services). A separate 2016 lead-generation case named "PC Cleaner, Inc." (Florida AG/FTC), an unrelated company — [Texas AG release](https://texasattorneygeneral.gov/news/releases/texas-ag-files-settlement-against-florida-company-nationwide-tech-support-scam).
- **No evidence of a "certificate" incident at IObit** was found. The only certificate-related facts located are ordinary: IObit binaries are Authenticode-signed by IObit entities ("IObit Information Technology", issued via VeriSign, and a current expectation of an "IObit Co., Ltd" signature) — [shouldiblockit file library](https://shouldiblockit.com/sdlib.dll-18349.aspx); [Echotrail analysis](https://echotrail.io/insights/advanced-systemcare-setup.exe/). The user-facing "certificate incident" may be a conflation with the database episode.
- IObit's community forum was at some point compromised and used to push DeroHE ransomware — [virus-removal.info report](https://virus-removal.info/news/the-iobit-forum-was-hacked-and-used-for-sending-derohe-ransomware) (date not shown on retrieved page); this is a forum compromise, not a product supply-chain compromise.

**Piriform / CCleaner: 2017 supply chain, then ownership churn**
- CCleaner v5.33.6162 (released **15 Aug 2017**) and CCleaner Cloud v1.07.3191 (**24 Aug 2017**) were compromised with the Floxif backdoor; Avast had acquired Piriform in **July 2017**. Affected installs: ~2.27 million downloads, with ~20 machines targeted for second-stage espionage payload — [CIS/MS-ISAC cyber alert](https://cisecurity.org/ms-isac/cyber-alert-ccleaner-software-supply-chain-compromise); [Ars Technica, Sept 2017](https://arstechnica.com/information-technology/2017/09/backdoor-malware-planted-in-legitimate-software-updates-to-ccleaner); [Wired](https://wired.com/story/inside-the-unnerving-supply-chain-attack-that-corrupted-ccleaner).
- Avast published its own incident write-up and remediation — [Avast blog, "Progress on CCleaner Investigation"](https://blog.avast.com/progress-on-ccleaner-investigation); the malicious build was replaced and the update channel cleaned in September 2017 per the CIS alert. **Fixed 2017; no later CCleaner product compromise was found through Nov 2026.**
- Ownership: NortonLifeLock completed its merger with Avast on **12 Sep 2022** and renamed the company Gen Digital on **7 Nov 2022**; CCleaner is listed among its brands alongside Norton, Avast, AVG, Avira and LifeLock — [Gen Digital newsroom, 7 Nov 2022](https://newsroom.gendigital.com/2022-11-07-Introducing-Gen-The-Company-to-Power-Digital-Freedom); [SEC 8-K exhibit](https://sec.gov/Archives/edgar/data/849399/000110465922115277/tm2229813d1_ex99-01.htm).
- Telemetry scandal: Avast/AVG browser data was sold through subsidiary Jumpshot; Avast announced it was shutting Jumpshot down in **January 2020** — [PCWorld](https://pcworld.com/article/398699/report-avast-and-avg-collect-and-sell-your-personal-info-via-their-free-antivirus-programs.html); [BleepingComputer](https://bleepingcomputer.com/news/security/avast-shuts-down-jumpshot-after-getting-caught-selling-users-data/); Avast's own settlement FAQ confirms Jumpshot was closed "over four years ago, in January 2020" — [Avast support](https://support.avast.com/en-us/article/jumpshot-settlement-faqs).
- Current CCleaner telemetry: "CCleaner can only report usage data about itself" and users "can choose whether you'd like CCleaner to report anonymous data in CCleaner's 'Privacy' tab" — [CCleaner Data Factsheet](http://ccleaner.com/about/data-factsheet) (accessed Nov 2026). CCleaner's policy also discloses third-party analytics for "purchase optimization, crash reporting, and trend analytics" applying to "all free users and paid" — [CCleaner "What Happens to Your Data"](https://web.ccleaner.com/about/privacy-policy/what-happens-to-your-data).

**Revo (VS Revo Group)**
- Bulgarian company "VS REVO GROUP" LTD, UIC 200204019, registered in Ruse, 12 Nikolaevska Street — [Revo cookie policy](https://revouninstaller.com/revo_uninstaller_cookie_policy.html); company claims 18+ years in market — [Revo Free product page](https://www.revouninstaller.com/products/revo-uninstaller-free/). No security incident or regulator action found.

**WiseCleaner**
- No supply-chain or regulator incident found. Its controversies are AV **classifications** (PUP/junkware, see Q1) and a kernel-driver vulnerability (see Q5/Q7).
- Wise also ships a "Wise Anti Malware" product that markets PUA/PUP detection — [WiseCleaner product page](https://www.wisecleaner.com/wise-anti-malware-user-guide.html) (accessed Nov 2026).

**HiBitSoft**
- Independent developer Mohammed Raee, contact `Support@HiBitSoft.ir`, site on the Iranian `.ir` ccTLD, copyright 2017–2026 — [HiBitSoft About](https://www.hibitsoft.ir/About.html); [hibitsoft.ir/Uninstaller.html](https://hibitsoft.ir/Uninstaller.html). Community members note the site has been intermittently unreachable during Iran's internet blockages — [MalwareTips, 4 Jul 2026](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/).

**Open source (BCU)**
- Maintained by Marcin Szeniak ("Klocman"), Apache-2.0, with a public "Looking for maintainers" banner — [GitHub repo](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller) (accessed Nov 2026). No incident found.

### Inferences
- The IObit "certificate incident" in the brief does not correspond to any incident I could source; the documented episode is signature-database copying (2009) settled privately (by 2010). Anyone repeating a "certificate" story should be treated as unverified.
- Buying/installing CCleaner today means trusting Gen Digital, a large public company with a documented telemetry history but also a documented, prompt 2017 remediation — a different risk profile from a two-person shop.
- Revo's and HiBit's risk is not corporate misconduct; it is small-team capacity (HiBit) and impersonation (HiBit), plus Revo's own registry-cleaner product line.

### Gaps
- IObit settlement amount/terms and exact date: undisclosed in all sources found.
- Date of the IObit forum compromise/DeroHE campaign: not established.
- WiseCleaner's corporate entity, jurisdiction and ownership: not established from primary sources.
- Whether CCleaner's current installer still bundles (as opposed to upsells) — unresolved.

---

## Q3. Antivirus/EDR false positives: is HiBit Uninstaller flagged by Microsoft Defender, VirusTotal vendors, or enterprise EDR? Is it a false positive from a force-delete engine, and does it matter at home?

### Takeaway
No Microsoft Defender encyclopedia entry and no credible multi-vendor detection of the **genuine** HiBit build was found. The one quantitative scan located (an aggregator's report) shows **0/97** vendors on 28 Aug 2025. The 2026 "HiBit is detected" reports trace to a **fake** `hibit-uninstaller.com` site serving a malicious payload that many engines flag — not to `hibitsoft.ir`. The residual real risk for a home user is not a false positive on the vendor binary but (a) downloading from the wrong domain, and (b) an unsigned binary that trains the user to click through SmartScreen.

### Cited Findings
- Antivirus scan report for HiBit Uninstaller, scan date **28 Aug 2025**: **0 detections / 97 engines** — [UpdateStar virus report](https://hibit-uninstaller.updatestar.com/virus-report) (aggregator page; single point-in-time, version not stated).
- No `HiBit` entry exists in Microsoft's threat encyclopedia (searches of `microsoft.com/wdsi` returned no HiBit PUA/malware page; the relevant entries are CCleaner/Piriform, see Q1) — [Microsoft Security Intelligence threat list](https://www.microsoft.com/en-us/wdsi/threats).
- July 2026: a lookalike site `hibit-uninstaller.com` ranked in the first page of DuckDuckGo results and served a download that ESET detected; the reporter notes "The fake website is detected only by a couple of vendors (kaspersky is one of them), but the executable itself is detected by many", with a VirusTotal URL-analysis link and GitHub "crack" repos also distributing it — [MalwareTips, 4 Jul 2026](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/). BitDefender TrafficLight and Cloudflare Gateway also blocked the linked files in the same thread.
- Community consensus in that thread: the genuine HiBit from `hibitsoft.ir` "has always been safe to use"; the reservations raised are that it is **not digitally signed** and that the .ir site is sometimes unreachable — [MalwareTips, 4 Jul 2026](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/).
- The genuine product includes aggressive capabilities that plausibly explain heuristic flags in general: "Forced Uninstall removes any stubborn software", "Shred sensitive files", registry fixing and junk-file deletion — [hibitsoft.ir/Uninstaller.html](https://hibitsoft.ir/Uninstaller.html). No source documents which driver/API it uses to force-delete, so the "force-delete engine causes FPs" story is a plausible mechanism, not a confirmed one.
- Enterprise EDR: no vendor advisory, EDR detection write-up, or enterprise block-list entry naming genuine HiBit was found (searches returned only consumer forum discussion). Treat "enterprise EDR flags HiBit" as unsupported.

### Inferences
- For a home user, a clean multi-engine result on the genuine binary plus an unsigned publisher means the practical control is **provenance** (exact URL + hash), not the AV verdict.
- An unsigned installer will produce SmartScreen "unrecognised app" prompts; the danger is habituation — the same click-through that lets HiBit in also lets the July 2026 fake payload in.
- The "false positive" articles on `hibit-uninstaller.net/.org` should not be used as evidence; they are third-party SEO pages whose commercial interest is that you download something.

### Gaps
- No Microsoft Defender *detection history* for HiBit (e.g., a `Trojan:Win32/...` or `PUA:Win32/HiBit` entry, current or historical) could be located either way.
- The UpdateStar 0/97 report does not state the file hash/version, so it cannot be tied to v4.0.10.
- No enterprise EDR (CrowdStrike/SentinelOne/Defender for Endpoint) documentation on HiBit was found; absence of evidence, not evidence of absence.

---

## Q4. Open source vs closed, digital signatures and certificate subjects, internet/telemetry requirements, privacy-policy issues

### Takeaway
Only BCU is open source (Apache-2.0) — and it is **no longer code-signed** as of v5.9, which is the opposite of the usual trust trade-off. Everything else is closed source. IObit binaries are signed by IObit entities and CCleaner by its Piriform/Gen corporate line; HiBit is reported unsigned. Telemetry ranges from none-by-design (BCU collects anonymous usage/error stats only, shares with no one) to CCleaner's opt-out anonymous usage reporting plus third-party analytics. None of the uninstallers *requires* internet to uninstall, but all ship update checks.

### Cited Findings

| Tool | Source model | Signing | Telemetry / phone-home |
|---|---|---|---|
| CCleaner (Piriform/Gen) | Closed source | Commercial Authenticode (Piriform/Gen) — exact cert subject not verified here | Opt-out anonymous usage data; third-party analytics disclosed — [factsheet](http://ccleaner.com/about/data-factsheet), [policy](https://web.ccleaner.com/about/privacy-policy/what-happens-to-your-data) |
| IObit Uninstaller | Closed source | Signed by IObit ("IObit Information Technology", VeriSign; current "IObit Co., Ltd") — [shouldiblockit](https://shouldiblockit.com/sdlib.dll-18349.aspx), [Echotrail](https://echotrail.io/insights/advanced-systemcare-setup.exe/) | Auto-update; no public telemetry statement found |
| Revo Uninstaller | Closed source | VS Revo Group Ltd (Bulgaria) commercial signing (not independently inspected) | Update check; no telemetry claim found in policy |
| WiseCleaner | Closed source | WiseCleaner commercial signing (not independently inspected) | Update/monitoring components in suite; no telemetry statement found |
| HiBit Uninstaller | Closed source | **Reported unsigned** — [MalwareTips, 4 Jul 2026](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/) | "Automatic update to the latest version" — [product page](https://hibitsoft.ir/Uninstaller.html) |
| BCUninstaller (BCU) | **Open source, Apache-2.0** | **Unsigned since v5.9** — [release notes](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller/releases/tag/v5.9) | Anonymous usage stats + error reports + user ratings; "shares this information with... No one" — [PrivacyPolicy.txt](https://raw.githubusercontent.com/BCUninstaller/Bulk-Crap-Uninstaller/master/PrivacyPolicy.txt) |

- BCU's signing history is explicitly a trade-off: v4.16 introduced "a new code signing certificate" in 2021 — [v4.16 release](https://github.com/Klocman/Bulk-Crap-Uninstaller/releases/tag/v4.16) — and a later release states "BCU executables and installer are no longer signed. While signing helped reduce false antivirus detections, it also caused some issues" — [BCU releases page](https://github.com/Klocman/Bulk-Crap-Uninstaller/releases?page=1); [v5.9 notes](https://github.com/Klocman/Bulk-Crap-Uninstaller/releases/tag/v5.9).
- Revo's privacy/legal identity is explicit and checkable (Bulgarian UIC, registered address) — [Revo cookie policy](https://revouninstaller.com/revo_uninstaller_cookie_policy.html); its Pro EULA names VS Revo Group, Ltd. as developer — [Revo EULA](https://revouninstaller.com/revo-uninstaller-pro-eula).
- HiBit's publisher identity is a single named individual with an Iranian support address and no corporate entity disclosed — [HiBitSoft About](https://www.hibitsoft.ir/About.html).
- CCleaner's parent is a NASDAQ-listed company (GEN) with SEC filings — [Gen Digital SEC 8-K](https://sec.gov/Archives/edgar/data/849399/000110465922115277/tm2229813d1_ex99-01.htm).

### Inferences
- "Open source" here buys auditability of the uninstall logic, not a trusted signature: BCU users must verify a SHA-256 from GitHub releases, and SmartScreen will warn.
- "Digitally signed" buys provenance and fewer AV false positives, not good behaviour: CCleaner is the best-signed product in the set and also the only one with a named Defender bundler detection.
- The weakest provenance chain is HiBit: unsigned binary, individual publisher, .ir domain, and an active impersonation ecosystem.

### Gaps
- Exact Authenticode certificate **subject strings** for CCleaner, Revo, WiseCleaner and IObit were not verified from a signed binary in this research (no binaries were downloaded/hashed); only IObit's signer is corroborated by third-party file libraries.
- IObit, Revo and WiseCleaner telemetry practices could not be confirmed from their privacy policies within this research; no claim is made either way beyond "no statement found".

---

## Q5. Safety of "leftover" registry/file cleanup: what independent and primary guidance says about registry cleaning, deleting leftover files, and restore points

### Takeaway
Microsoft's position is unusually blunt: it does not support registry cleaners, says mis-cleaning "might require users to reinstall the operating system", and warns that damage "may not be repairable and lost data may not be recoverable". The concrete, high-severity file-cleanup hazard is `C:\Windows\Installer` (the MSI cache), which Microsoft says must not be deleted and whose loss can force a machine rebuild. Restore points are **not on by default** in Windows 11, so the usual safety net may not exist unless the user enables it first.

### Cited Findings
- "Microsoft does not support the use of registry cleaners." "Serious issues can occur when you modify the registry incorrectly using these types of utilities. These issues might require users to reinstall the operating system due to instability." "Microsoft cannot guarantee that problems resulting from the use of a registry cleaning utility can be solved. Issues caused by these utilities may not be repairable and lost data may not be recoverable." — [Microsoft Support KB 2563254, "Microsoft support policy for the use of registry cleaning utilities"](https://support.microsoft.com/en-us/topic/microsoft-support-policy-for-the-use-of-registry-cleaning-utilities-0485f4df-9520-3691-2461-7b0fd54e8b3a) (page live, archived capture 29 Dec 2024).
- Same KB recommends, before any registry modification, to "back it up, create a restore point" — [KB 2563254](https://support.microsoft.com/en-us/topic/microsoft-support-policy-for-the-use-of-registry-cleaning-utilities-0485f4df-9520-3691-2461-7b0fd54e8b3a).
- The Windows Installer cache (`C:\Windows\Installer`) "is used to store important files for applications installed using the Windows Installer technology and should not be deleted"; if it is compromised "you may not immediately see problems until you take an action such as uninstalling, repairing, or updating" — in the worst case "a computer rebuild" — [Microsoft KB 2667628](https://support.microsoft.com/en-us/kb/2667628); [Microsoft Learn: Restore missing Windows Installer cache files](https://learn.microsoft.com/en-us/troubleshoot/windows-client/application-management/missing-windows-installer-cache).
- Deleting the `...\Installer\UserData` registry key "will permanently break your ability to uninstall or patch the affected software" — [Microsoft Q&A answer, 2025/2026](https://learn.microsoft.com/en-us/answers/questions/5845371/c-windowsinstaller-oversized-taking-up-all-the-spa) (community answer on a Microsoft property; consistent with KB 2667628).
- System Protection in Windows 11 "is not enabled by default but is recommended to help quickly recover from system issues" — [Microsoft Support: System Protection](https://support.microsoft.com/en-us/windows/experience/backup-recovery/system-protection) (accessed Nov 2026). Point-in-time restore also "remains off by default" in Windows 11 26H2 — [Microsoft Tech Community, 29 Oct 2026](https://techcommunity.microsoft.com/blog/windows-itpro-blog/point-in-time-restore-for-windows-11-is-now-generally-available/4508101); restore points are kept only ~72 hours by default — [Microsoft Support: Point-in-time restore](https://support.microsoft.com/en-us/windows/experience/backup-recovery/point-time-restore-for-windows).
- Independent measurement of registry-cleaning value: a CCleaner run on a used PC found "329 unnecessary registry keys, totaling 82 bytes... 0.07 percent" of the registry — [Lifewire test](https://lifewire.com/will-a-registry-cleaner-speed-up-my-computer-2625137) (undated on page; treat as illustrative, not current).
- An older comparative test of registry/system cleanup suites found they failed to deliver meaningful benefit and in one case reduced performance — [Windows Secrets, archived 2013](http://web.archive.org/web/20130815190318/https:/windowssecrets.com/top-story/putting-registry-system-cleanup-apps-to-the-test) (secondary, dated 2013).
- Vendors do build safety nets when they choose to: Revo Pro "by default... creates a Windows Restore Point at the start of any uninstall operation", records every deleted registry item, and moves leftover **files** to the Recycle Bin by default — [Revo product FAQ](https://www.revouninstaller.com/products/revo-uninstaller-free/) (vendor claim, accessed Nov 2026).

### Inferences
- The expected benefit of registry cleaning is cosmetic (bytes, not speed); the expected downside is a tail risk of unbootable/unrepairable Windows. A rational home user skips the registry module entirely and uses the uninstaller only for its "run vendor uninstaller + remove leftovers" flow.
- Deleting files is riskier than deleting keys in one specific way: an over-broad leftover sweep can hit `C:\Windows\Installer` or shared runtimes, and the damage is latent — it surfaces months later when an update or repair fails.
- Because restore points are off by default and expire in ~72 hours, "I'll just roll back" is not a plan unless the user turns System Protection on *before* cleaning.

### Gaps
- No 2024–2026 independent lab benchmark of registry cleaners was found; the quantitative evidence located is older (2013 test, undated Lifewire measurement).
- No source quantifies how often uninstaller leftover-scans delete the wrong file; the risk is documented by mechanism (MSI cache) rather than by incident rate.

---

## Q6. Is running these tools elevated necessary, and what can a wrong "force uninstall" actually damage?

### Takeaway
Elevation is genuinely required for per-machine uninstalls (HKLM keys, `Program Files`, services) — which is exactly why a mistake is machine-wide rather than user-scoped. "Force uninstall" bypasses the vendor's own uninstaller, so the realistic damage is orphaned MSI registration, broken repair/patch paths, deleted shared runtimes, and removal of files another app still uses. Wise's force-delete driver has a 2025 CVE for arbitrary file deletion, which is the clearest evidence that force-delete engines are dual-use.

### Cited Findings
- Uninstallers operate on machine-wide state: per-machine installs register under `HKLM` and `C:\Program Files`, and the MSI cache needed to uninstall/repair lives in `C:\Windows\Installer`, which "should not be deleted" — [Microsoft KB 2667628](https://support.microsoft.com/en-us/kb/2667628).
- Force uninstall is defined by vendors as bypassing the normal uninstall path: Revo's "Forced Uninstall feature... does not require a program to be installed or listed properly. Start the Forced Uninstall feature, enter the program's exact name, and/or point to its folder on the hard drive" — [Revo FAQ](https://www.revouninstaller.com/products/revo-uninstaller-free/). Revo positions this as Pro-tier functionality.
- HiBit ships the same capability: "Forced Uninstall removes any stubborn software" — [hibitsoft.ir](https://hibitsoft.ir/Uninstaller.html). BCU likewise advertises removing "orphaned applications" and cleaning leftovers — [BCU repo](https://github.com/BCUninstaller/Bulk-Crap-Uninstaller).
- Wise's force-delete kernel driver has a disclosed arbitrary-file-deletion flaw: `CVE-2025-66680`, "An issue in the WiseDelfile64.sys component of WiseCleaner Wise Force Deleter 7.3.2 and earlier allows attackers to delete arbitrary files via a crafted request" — [NVD](https://nvd.nist.gov/vuln/detail/CVE-2025-66680); [CVE.org record](https://www.cve.org/CVERecord?id=CVE-2025-66680); public PoC notes it requires local administrator access — [GitHub PoC](https://github.com/cwjchoi01/CVE-2025-66680). Root cause per a vendor write-up: missing access control/insufficient path validation in the driver's IOCTL handler — [SentinelOne vulnerability entry](https://sentinelone.com/vulnerability-database/cve-2025-66680).
- OpenCVE's WiseCleaner vendor listing shows additional Wise driver/service issues (including a service-path issue enabling code execution as SYSTEM) — [OpenCVE, vendor WiseCleaner](https://app.opencve.io/cve?vendor=wisecleaner) (mixed CVEs; not all mapped to the uninstaller).
- Microsoft's own guidance for stuck installs/uninstalls is a targeted troubleshooter rather than manual deletion — [Microsoft Support: Fix problems that block programs from being installed or removed](https://support.microsoft.com/en-us/windows/deployment/install-upgrade/fix-problems-that-block-programs-from-being-installed-or-removed).

### Inferences
- Elevation is necessary but should be *narrow*: run the uninstaller elevated only while performing the uninstall, and never leave a force-delete driver/service resident afterwards.
- The highest-probability serious outcome of a wrong force uninstall is not a virus but a **broken Installer state**: an app that can no longer be repaired, updated or cleanly removed, sometimes requiring an in-place Windows repair.
- A kernel force-delete driver that any local admin can weaponise is a meaningful attack-surface addition on a personal laptop — the opposite of what a "cleanup" tool is supposed to provide.

### Gaps
- No incident dataset or vendor post-mortem quantifying damage rates from force uninstall was found; the evidence is mechanism-based plus one CVE.
- Which of these tools install a persistent kernel driver/service (vs. loading one on demand) could not be verified for HiBit, IObit, Revo or CCleaner within this research.

---

## Q7. 2026-specific: newly reported malware-in-installer or compromised-download incidents for these vendors

### Takeaway
The one clear 2026 incident in this space is **impersonation, not vendor compromise**: in July 2026 a fake HiBit site (`hibit-uninstaller.com`) distributed a malicious installer that ESET, Kaspersky, BitDefender and DNS filtering services blocked, while the genuine `hibitsoft.ir` build was not implicated. The other 2026-relevant item is Wise's 2025 force-delete driver CVE. No 2026 supply-chain compromise of CCleaner, IObit, Revo or BCU was found.

### Cited Findings
- **4 Jul 2026** — MalwareTips thread documents `hibit-uninstaller.com` as a fake HiBit site appearing in the first page of DuckDuckGo results; the download was detected by ESET, the site by Kaspersky and others, the linked files by BitDefender TrafficLight and Cloudflare Gateway, and the page by NextDNS — [MalwareTips, 4 Jul 2026](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/). The thread also cites GitHub repos distributing "HiBit Uninstaller 3.2.20 Pro Edition Crack" — e.g. [Okolopeter/hibit-uninstaller-3-2-20-pro-edition](https://github.com/Okolopeter/hibit-uninstaller-3-2-20-pro-edition).
- **Same thread** — a participant attributes the timing to the real HiBit site being unreachable during internet blockages in Iran; the consensus is that the malicious payload is not the vendor's build — [MalwareTips, 4 Jul 2026](https://malwaretips.com/threads/hibit-uninstaller-fake-website.142091/).
- **2025, still relevant in 2026** — `CVE-2025-66680` in `WiseDelfile64.sys` (Wise Force Deleter ≤ 7.3.2) allows arbitrary file deletion via a crafted request; requires local admin — [NVD](https://nvd.nist.gov/vuln/detail/CVE-2025-66680); [GitHub PoC](https://github.com/cwjchoi01/CVE-2025-66680); [VulDB entry](https://vuldb.com/vuln/348570).
- **No 2026 incident** was found for CCleaner/Piriform/Gen, IObit, Revo/VS Revo Group, or BCUninstaller: searches surfaced only the 2017 CCleaner attack (as history) and the 2009 IObit dispute — [CIS alert (2017)](https://cisecurity.org/ms-isac/cyber-alert-ccleaner-software-supply-chain-compromise); [Malwarebytes press release (2009)](https://press.malwarebytes.com/2009/11/03/malwarebytes-iobit-stole-our-signatures-database). Negative finding, not proof of absence.
- **2026 disinformation vector** — lookalike domains `hibit-uninstaller.org`/`.net` publish dated (3 Apr 2026) articles normalising Defender/SmartScreen warnings for "small utilities", while stating elsewhere they are not the publisher — [hibit-uninstaller.net blog](https://hibit-uninstaller.net/blog/smartscreen-and-defender-false-positives.html); [hibit-uninstaller.org download page](https://hibit-uninstaller.org/download.html).

### Inferences
- For 2026, the dominant malware risk for a home user installing an uninstaller is **search-result hijacking of a small, unsigned, geopolitically inconvenient vendor** — exactly the HiBit profile — not a repeat of the 2017 CCleaner supply-chain attack.
- Any recommendation for HiBit must ship with an exact URL + hash-verification step, because the vendor's own site is sometimes unavailable, which is precisely when users land on the fakes.
- Wise's force-delete driver is the only component in this set with a public arbitrary-file-deletion CVE; that argues for avoiding the "force delete" sub-tool as a routine operation.

### Gaps
- No 2026 VirusTotal hash-level report for HiBit **v4.0.10** could be retrieved (VirusTotal GUI pages are JS-rendered); the only scan located is the 28 Aug 2025 aggregator report (0/97, version unstated).
- No 2026 vendor security advisory, regulator notice, or AV-vendor blog specific to any of these uninstaller vendors was found. Absence of reporting is the finding.
- Whether Wise shipped a fixed build (and which version) after CVE-2025-66680 could not be confirmed; the vulnerability databases reviewed list "no published" fix detail — [TridentStack CVE page](https://tridentstack.com/cve/CVE-2025-66680).
