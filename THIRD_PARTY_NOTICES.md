# Third-party notices

Veylo is licensed under the GNU General Public License v3.0 (see `LICENSE`). It includes, or is ported from, the following third-party work, each under its own license.

Add an entry here whenever a package or a file from someone else is added. Every new package needs a license compatible with GPL-3.0.

## Triwarden

Veylo's vault logic, cryptography and features are a port to C# of Triwarden, commit `cbe3750ac4b1b4ee2fb28f27f56993a8fe053a61`. <https://github.com/sinhong2011/triwarden>. Copyright the Triwarden authors. GNU General Public License v3.0; the license text is in `LICENSE`.

## Bitwarden sdk-internal test vectors

`tests/Veylo.Crypto.Tests/Resources/VaultV2.json` holds public V2 account interoperability fixtures from Bitwarden's `sdk-internal` (commit `20eab3e9`, `bitwarden-core/src/key_management/crypto.rs`), taken by way of Triwarden. <https://github.com/bitwarden/sdk-internal>. Copyright Bitwarden Inc. GNU General Public License v3.0 only; the license text is in `LICENSE`. Used for tests, not part of the program.

## EFF Large Wordlist

`src/Veylo.Crypto/Resources/eff_large_wordlist.txt`, used for passphrases and random usernames: "EFF's Long Wordlist" by the Electronic Frontier Foundation (<https://www.eff.org/dice>), licensed under Creative Commons Attribution 3.0 United States (<https://creativecommons.org/licenses/by/3.0/us/>). Used unmodified.

## Public Suffix List

`src/Veylo.Vault/Resources/public_suffixes.txt`, used to decide which domains share an owner. <https://publicsuffix.org>, git revision `d6c92f1bbb7433e5db7b8405c25d4035fb8ff376`. The file holds the list's rules, one per line, sorted, without comments and with international names in punycode, as prepared by Triwarden.

This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed with this file, You can obtain one at <https://mozilla.org/MPL/2.0/>.

## oauth-remember-extension

Detection of "Sign in with Google/Apple/…" buttons in the browser extension (`sign-in-with.ts`, ported by Triwarden with a closed provider list; Veylo copies the extension in a later phase). <https://github.com/icaroharry/oauth-remember-extension>. MIT License, as stated in its README (the repository has no separate license file):

```
Copyright (c) the oauth-remember-extension authors

Permission is hereby granted, free of charge, to any person obtaining a copy of
this software and associated documentation files (the "Software"), to deal in
the Software without restriction, including without limitation the rights to
use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## AwAUI

The user interface framework (NuGet packages `AwAUI.*` and the `awaui.cli` tool). <https://github.com/AwAUI/AwAUI>, commit `fe7fdf9faf3518da217ff6f9f142d506f7cb8d0b`. The repository states the MIT License; the NuGet packages declare none.

The copies of AwAUI's documentation in `.agents/awaui` have no license stated on awaui.com. Settle this before the repository is made public.

```
MIT License

Copyright (c) 2026 AwAUI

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
SOFTWARE.
```

## Bouncy Castle for .NET

Argon2id, Ed25519, ML-DSA-44 and ChaCha20-Poly1305 (NuGet package `BouncyCastle.Cryptography`). <https://www.bouncycastle.org>. MIT License:

```
Copyright (c) 2000-2026 The Legion of the Bouncy Castle Inc. (https://www.bouncycastle.org).
Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction,
including without limitation the rights to use, copy, modify, merge, publish, distribute,
sub license, and/or sell copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions: The above copyright notice and this
permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT
NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,
DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT
OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```
