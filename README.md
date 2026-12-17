# Leafre Controllers

Leafre Controllers is the small Windows app from [leafre.gg](https://leafre.gg), an unofficial
MapleStory fan site. It reads **GameCube controller adapters** and **wired Switch / Switch 2 Pro
Controllers** for Battle Square, the site's platform fighter, in browsers that can't read them by
themselves (Firefox). Xbox, PlayStation and most other USB controllers don't need it: every browser
reads those by itself.

This repository is all of the app's code, so you can read it, check it, and build your own copy.

| File | What it is |
| --- | --- |
| `LeafreControllers.cs` | All of its code, in one file (C#). The notes at the top say what it does. |
| `app.manifest` | Tells Windows it never needs administrator rights. |
| `icon.ico`, `logo.png` | The pictures in its window and by the clock. |
| `build.cmd` | Builds your own `LeafreControllers.exe` from these files. |

## What it does, in short

- It listens only on your own computer (127.0.0.1, port 28337), and only pages of leafre.gg (or of
  your own computer) may connect. Nothing goes over the internet.
- It opens the controllers only while a Battle Square page is listening, and lets go of them a few
  seconds after, so Steam, Dolphin and other games have them the rest of the time.
- It writes only to your own part of the registry (`HKEY_CURRENT_USER`): the
  `leafre-controllers:` link so the page can start it, the site it was last used from, and, only if
  you tick it, "Start with Windows". "Remove from this computer" in its window takes all of that away.

## Checking the file from the site

Version 5 of the app on leafre.gg has this SHA-256 fingerprint:

```
1809ec76ad6646a0b5396d5cafa995d35c2f6ca4daf1acca732984614dec839c
```

- In PowerShell: `Get-FileHash LeafreControllers.exe`
- On VirusTotal: <https://www.virustotal.com/gui/file/1809ec76ad6646a0b5396d5cafa995d35c2f6ca4daf1acca732984614dec839c>

### What virus scanners say

VirusTotal checked this exact file on 16 December 2026: 65 of its 69 virus scanners found nothing,
including Avast, AVG, Avira, BitDefender, ClamAV and Dr.Web. 4 flagged it: AhnLab, CrowdStrike,
SecureAge and Trapmine.

Why those four: none of them named a known virus. Each result is a guess from what a new app could
do. Two say so in their result: CrowdStrike is “60% sure”, and Trapmine gives a “low score”.
AhnLab’s “Trojan/Win.Generic” only means it matched a broad pattern, and that is where VirusTotal’s
“trojan” label comes from. SecureAge gives no name at all, only “Malicious”.

What they react to: this app is new, has been downloaded by few people and isn’t signed (signing is
a paid seal that names who made a program). It also does things that look risky out of context: it
reads USB devices, listens for the Battle Square page on your own computer, can start with Windows
if you tick it, and checks whether Steam is running. It needs each of those for its job, and the
code shows all of it.

## Building your own copy

Download this repository (Code › Download ZIP), unpack it, and double-click `build.cmd` (or read it
first: it is one call of `csc.exe`, the C# compiler of the .NET Framework 4 that comes with
Windows). Nothing is downloaded and nothing is installed. It makes `LeafreControllers.exe` in the
same folder, and that copy works exactly like the one from the site. Its fingerprint will differ from
the one above, because the compiler writes the time of the build into the file.

## Who made it

Made for leafre.gg. MapleStory is a game and trademark of NEXON; this app and the site are
unofficial and not made or endorsed by NEXON.

This code is shared so you can read it, build it and run it to check it. It isn't under an
open-source licence, so it isn't offered for other use. The pictures (`icon.ico`, `logo.png`) are the
site's logo.
