# Third-Party Notices

30 December 2026

Clypher is licensed under the GNU Affero General Public License, version 3 or later
(`LICENSE`). This file lists the third-party components distributed inside the Clypher
executable, with their license and copyright notices. A license text shared by several
components is reproduced once, in [License texts](#license-texts); the copyright line of
each component is given in its own entry.

Not listed: the packages that only build or test the project and are not distributed
(`Microsoft.CodeAnalysis.ResxSourceGenerator`, xunit, Moq, coverlet, FlaUI, the .NET test SDK).

## Contents

- [NuGet packages](#nuget-packages)
- [Native libraries](#native-libraries)
- [Derived source code](#derived-source-code)
- [Color palettes](#color-palettes)
- [License texts](#license-texts)
  - [MIT license](#mit-license)
  - [BSD 2-Clause license](#bsd-2-clause-license)
  - [BSD 3-Clause license (Acornima)](#bsd-3-clause-license-acornima)
  - [BSD 3-Clause license (SQLCipher)](#bsd-3-clause-license-sqlcipher)
  - [Apache License 2.0](#apache-license-20)
  - [LibTomCrypt license](#libtomcrypt-license)

---

## NuGet packages

As resolved for `net10.0-windows` by `dotnet list Clypher/Clypher.csproj package
--include-transitive`. Each license was read in the upstream repository, at the commit or
tag of the version used.

### FuzzySharp 2.0.2

Fuzzy string matching (fuzzy search).

- Author: Jacob Bayer
- Project: https://github.com/JakeBayer/FuzzySharp (license read at commit `53b71ac`)
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) 2018` — the license file names no holder

### Hardcodet.NotifyIcon.Wpf 2.0.1

Notification-area icon.

- Authors: Philipp Sumi, Robin Krom, Jan Karger
- Project: https://github.com/hardcodet/wpf-notifyicon (license read at commit `0a9d1a9`)
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) Philipp Sumi` (license file); the package adds
  `Copyright (c) 2009 - 2019 Philipp Sumi, 2019 - 2024 Philipp Sumi, Robin Krom, Jan Karger`

### Jint 4.10.0

JavaScript interpreter (transformation scripts).

- Author: Sebastien Ros
- Project: https://github.com/sebastienros/jint (license read at commit `f47cefe`)
- License: [BSD 2-Clause](#bsd-2-clause-license)
- Copyright: `Copyright (c) 2013, Sebastien Ros`

### Acornima 1.6.2

JavaScript parser, dependency of Jint.

- Author: Adam Simon
- Project: https://github.com/adams85/acornima (license read at commit `93b19e4`)
- License: [BSD 3-Clause](#bsd-3-clause-license-acornima)
- Copyright: `Copyright (c) Adam Simon. All rights reserved.`

### Microsoft.Data.Sqlite.Core 10.0.9

ADO.NET provider for SQLite.

- Author: Microsoft
- Project: https://github.com/dotnet/efcore (license read at tag `v10.0.9`)
- License: [MIT](#mit-license)
- Copyright: `© Microsoft Corporation. All rights reserved.` (package);
  `Copyright (c) .NET Foundation and Contributors` (license file)

### SQLitePCLRaw 2.1.11

Packages `SQLitePCLRaw.core`, `SQLitePCLRaw.lib.e_sqlcipher`, `SQLitePCLRaw.provider.e_sqlcipher`
and `SQLitePCLRaw.bundle_e_sqlcipher`: low-level access to the native SQLCipher library, which
the package `SQLitePCLRaw.lib.e_sqlcipher` carries (see [Native libraries](#native-libraries)).

- Author: Eric Sink (SourceGear, LLC)
- Project: https://github.com/ericsink/SQLitePCL.raw (license read at tag `v2.1.11`)
- License: [Apache License 2.0](#apache-license-20)
- Copyright: `Copyright 2014-2024 SourceGear, LLC`

---

## Native libraries

Versions and providers below are the ones the Windows x64 binaries declare
(`e_sqlcipher.dll` of `SQLitePCLRaw.lib.e_sqlcipher` 2.1.11, runtime packs of the
self-contained executable).

### SQLCipher 4.5.2 (Community Edition)

Encryption layer of SQLite, compiled in `e_sqlcipher.dll` — an unofficial build by
SQLitePCLRaw, the official ones being commercial.

- Author: Zetetic LLC
- Project: https://github.com/sqlcipher/sqlcipher (license read at tag `v4.5.2`)
- License: [BSD 3-Clause](#bsd-3-clause-license-sqlcipher)
- Copyright: `Copyright (c) 2008, ZETETIC LLC`

### SQLite 3.39.2

Database engine SQLCipher is built on, compiled in the same `e_sqlcipher.dll`.

- Author: D. Richard Hipp and the SQLite developers
- Project: https://www.sqlite.org
- License: public domain (https://www.sqlite.org/copyright.html)

### LibTomCrypt 1.18.2

Cryptographic library SQLCipher is built with (its `libtomcrypt` provider), compiled in the
same `e_sqlcipher.dll`.

- Author: Tom St Denis
- Project: https://github.com/libtom/libtomcrypt (license read at tag `v1.18.2`)
- License: public domain or WTFPL, at the user's choice ([text](#libtomcrypt-license))

### .NET runtime 10.0

Runtime embedded in the self-contained executable: the runtime packs
`Microsoft.NETCore.App.Runtime.win-x64` and `Microsoft.WindowsDesktop.App.Runtime.win-x64`.
The patch version is the one of the SDK that published the executable (`runtimepack` entries
of the bundled `Clypher.deps.json`).

- Author: Microsoft (.NET Foundation)
- Project: https://github.com/dotnet/runtime
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) .NET Foundation and Contributors`
- The runtime embeds third-party components of its own, listed in its notices:
  https://github.com/dotnet/runtime/blob/release/10.0/THIRD-PARTY-NOTICES.TXT

---

## Derived source code

### Fluent theme resources (dotnet/wpf, PresentationFramework.Fluent)

`Clypher/Themes/Fragments/Fluent.Brushes.Dark.xml`, `Fluent.Brushes.Light.xml`,
`Overlays.Dark.xml` and `Overlays.Light.xml` are extracted from `Resources/Theme/Dark.xaml`
and `Light.xaml` of `dotnet/wpf` by `outils/Extraire-Fluent.ps1`. The script reads the `main`
branch: the version is the branch at extraction time, there is no tag.

- Authors: Leszek Pomianowski and WPF UI Contributors (https://github.com/lepoco/wpfui),
  Microsoft Corporation, .NET Foundation and Contributors
- Project: https://github.com/dotnet/wpf/tree/main/src/Microsoft.DotNet.Wpf/src/Themes/PresentationFramework.Fluent/Resources/Theme
- License: [MIT](#mit-license)
- Copyright, as carried by each fragment:
  `Copyright (C) Leszek Pomianowski and WPF UI Contributors. All Rights Reserved.`
  `Based on Microsoft XAML for Win UI — Copyright (c) Microsoft Corporation. All Rights Reserved.`

---

## Color palettes

The color values of the themes come from the projects below; the header of each
`Clypher/Themes/Fragments/Colors.*.xml` names the variants and the hex values used. The
projects are unversioned: the values are the ones they published when each theme was added.

### Catppuccin — Latte, Frappé, Macchiato, Mocha (`Colors.Catppuccin*.xml`)

- Author: Catppuccin
- Project: https://github.com/catppuccin/catppuccin
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) 2021 Catppuccin`

### Dracula (`Colors.Dracula.xml`)

- Author: Dracula Theme
- Project: https://github.com/dracula/dracula-theme
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) 2023 Dracula Theme`

### Nord (`Colors.Nord.xml`)

- Author: Sven Greb
- Project: https://github.com/nordtheme/nord
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) 2016-present Sven Greb <development@svengreb.de> (https://www.svengreb.de)`

### Tokyo Night — Night, Storm, Day (`Colors.TokyoNight*.xml`)

- Author: Enkia
- Project: https://github.com/tokyo-night/tokyo-night-vscode-theme
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) 2018-present Enkia`

### Gruvbox — Dark, Light (`Colors.Gruvbox*.xml`)

- Author: Pavel Pertsev (morhetz)
- Project: https://github.com/morhetz/gruvbox
- License: [MIT](#mit-license), declared in the README ("MIT/X11") and in `package.json`;
  the repository carries no license file and states no copyright line

### Rosé Pine — Main, Moon, Dawn (`Colors.RosePine*.xml`)

- Author: Rosé Pine
- Project: https://github.com/rose-pine/rose-pine-theme
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) 2023 Rosé Pine`

### Solarized — Dark, Light (`Colors.Solarized*.xml`)

- Author: Ethan Schoonover
- Project: https://github.com/altercation/solarized
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) 2011 Ethan Schoonover`

### One Dark (`Colors.OneDark.xml`)

- Author: GitHub, Inc.
- Project: https://github.com/atom/one-dark-syntax (syntax colors) and
  https://github.com/atom/one-dark-ui (interface grays)
- License: [MIT](#mit-license)
- Copyright: `Copyright (c) 2016 GitHub Inc.` (one-dark-syntax), `Copyright (c) 2014 GitHub Inc.`
  (one-dark-ui)

### Monokai (`Colors.Monokai.xml`)

The Monokai Pro palette, as published by the Monokai Pro **Community Edition**. Monokai Pro
itself (https://monokai.pro) is a commercial product; the Community Edition releases the same
colors under the MIT license.

- Author: Monokai
- Project: https://github.com/monokai-pro/zed (license read on the `master` branch)
- License: [MIT](#mit-license)
- Copyright: `Copyright © 2025 Monokai`

---

## License texts

### MIT license

Applies to: FuzzySharp, Hardcodet.NotifyIcon.Wpf, Microsoft.Data.Sqlite.Core, .NET runtime,
Fluent theme resources, Catppuccin, Dracula, Nord, Tokyo Night, Gruvbox, Rosé Pine, Solarized,
One Dark, Monokai Pro Community Edition. `<copyright holder>` is the line given in each
component's entry.

```text
The MIT License (MIT)

Copyright (c) <copyright holder>

All rights reserved.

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

### BSD 2-Clause license

Applies to: Jint.

```text
BSD 2-Clause License

Copyright (c) 2013, Sebastien Ros
All rights reserved.

Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### BSD 3-Clause license (Acornima)

Applies to: Acornima.

```text
Copyright (c) Adam Simon. All rights reserved.
BSD 3-Clause License - https://opensource.org/licenses/BSD-3-Clause

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

* Redistributions of source code must retain the above copyright notice, this
  list of conditions and the following disclaimer.

* Redistributions in binary form must reproduce the above copyright notice,
  this list of conditions and the following disclaimer in the documentation
  and/or other materials provided with the distribution.

* Neither the name of Acornima nor the names of its
  contributors may be used to endorse or promote products derived from
  this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### BSD 3-Clause license (SQLCipher)

Applies to: SQLCipher.

```text
Copyright (c) 2008, ZETETIC LLC
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:
    * Redistributions of source code must retain the above copyright
      notice, this list of conditions and the following disclaimer.
    * Redistributions in binary form must reproduce the above copyright
      notice, this list of conditions and the following disclaimer in the
      documentation and/or other materials provided with the distribution.
    * Neither the name of the ZETETIC LLC nor the
      names of its contributors may be used to endorse or promote products
      derived from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY ZETETIC LLC ''AS IS'' AND ANY
EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL ZETETIC LLC BE LIABLE FOR ANY
DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### Apache License 2.0

Applies to: SQLitePCLRaw.

```text
                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.
```

### LibTomCrypt license

Applies to: LibTomCrypt.

```text
LibTomCrypt is licensed under DUAL licensing terms.

Choose and use the license of your needs.

[LICENSE #1]

LibTomCrypt is public domain.  As should all quality software be.

Tom St Denis

[/LICENSE #1]

[LICENSE #2]

            DO WHAT THE FUCK YOU WANT TO PUBLIC LICENSE
                    Version 2, December 2004

 Copyright (C) 2004 Sam Hocevar <sam@hocevar.net>

 Everyone is permitted to copy and distribute verbatim or modified
 copies of this license document, and changing it is allowed as long
 as the name is changed.

            DO WHAT THE FUCK YOU WANT TO PUBLIC LICENSE
   TERMS AND CONDITIONS FOR COPYING, DISTRIBUTION AND MODIFICATION

  0. You just DO WHAT THE FUCK YOU WANT TO. 

[/LICENSE #2]
```

SQLite is public domain: "All of the code and documentation in SQLite has been dedicated to
the public domain by the authors" (https://www.sqlite.org/copyright.html). There is no
license text to reproduce.
