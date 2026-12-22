# Third-party notices

## Microsoft Rocketbox

This repository contains **no** Rocketbox files (no FBX, textures or animations).
`tools/fetch.py` downloads them from <https://github.com/microsoft/Microsoft-Rocketbox> on your machine,
and `tools/prepare_rocketbox.py` copies Rocketbox's `LICENSE.md` next to the prepared files.

Microsoft Rocketbox is licensed under the MIT License, Copyright (c) 2020 Microsoft.
If you redistribute Rocketbox avatars or animations (for example inside a game build or a repository),
include the full Rocketbox `LICENSE.md` (copyright notice and permission notice) as it requires.

The scripts here derive from nothing in the Rocketbox repository; the import settings were written for URP
(Rocketbox's own `FixRocketboxMaxImport.cs` targets the Built-in pipeline).
