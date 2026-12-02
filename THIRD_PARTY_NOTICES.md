# Third-party notices

## Microsoft silicon-rans

The 128 rANS probability models at the start of
`crates/victory-formats/src/bcpack-tables.bin` (the first 2,304 bytes:
128 models x 9 u16 frequencies) are the `freq_table` of `mdu_minirans.v` in
Microsoft's public rANS reference decoder,
<https://github.com/microsoft/silicon-rans>, used under its licence:

```
MIT License

Copyright (c) Microsoft Corporation.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE
```

## Leila launcher

NightFox Manager adapts the GPL-3.0-or-later code of [Leila](https://github.com/tshadofr/Leila/tree/9f22c1ab143fc49abb7dbb12741015423403ca4c), by tshadofr, specifically the particle backdrop, button ripple, glow card and hardware detection. Modified for NightFox. Source is available in this repository under GPL-3.0-or-later. No Leila logos, game files or proprietary artwork are included.

## NightFox / VIP Nebula visual lineage

The original NightFox branding and Nebula/Vice design are restored from the existing NightFox VIP launcher branch (`785c821601397c8010642988d0f0c0831c578fe3`), which documents the owner's authorization in `launcher/VIP-ORIGIN.md`. NightFox remains independent; no Mozilla branding or game artwork is included.

## NightFox Nebula Coast

`launcher/manager/src/assets/nightfox-coast.svg` and `coast-palms.svg` adapt the owner's original VIP-Manager `ui/assets/nebula-coast.svg` at commit `94d551915ed113dd8a8998035da0a61d1567be3b` (source blob `45d5517598655e032f221569c5a4249d70913ac3`). The original palm, city and shoreline geometry is retained, with a NightFox sky, fox-and-crescent silhouette and separated parallax layers. This is authorized project-owned artwork under the NightFox GPL-3.0-or-later terms; no game assets or remote imagery are included. See the existing NightFox VIP lineage notice.

## Optional MFG Unlocker

MFG integration is restored from NightFox's existing `feature/mfg-unlocker` (`069c80569d9105bd674c0839162bfb4a460effc6`) and managed-proxy engine changes from `feature/nightfox-vip-launcher` (`785c821601397c8010642988d0f0c0831c578fe3`), adapted from [VIctory-NVIDIA](https://github.com/trustno1-coder/VIctory-NVIDIA) (GPL-3.0). The optional third-party [MFG Unlocker v1.7.2](https://github.com/dashdogy/MFG-Unlocker) is not bundled or enabled by default; the original pinned archive and DLL digest verification are retained. The mod is not official NVIDIA support.
