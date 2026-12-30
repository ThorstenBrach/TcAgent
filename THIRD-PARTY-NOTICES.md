# Third-party notices

TcAgent itself is licensed under the [MIT License](LICENSE). The installable package (`TcAgent-<version>.vsix`) contains
the following third-party components. Their license texts follow below.

| Component | Used for | License |
|---|---|---|
| .NET runtime and libraries (incl. `Microsoft.Extensions.*`) | runtime of `TcAgent.exe` (self-contained) | MIT – .NET Foundation and Contributors |
| Beckhoff.TwinCAT.Ads (`TwinCAT.Ads`, `TwinCAT.Ads.Abstractions`, `TwinCAT.Ads.Server`, `TwinCAT.Ads.ConfigurationProviders`) | ADS communication with the runtime | MIT – Beckhoff Automation GmbH & Co. KG |
| System.Reactive | used by the ADS communication | MIT – .NET Foundation and Contributors |
| PdfPig (`UglyToad.PdfPig.*`) | reading PDF documents for `tc_docs` | Apache License 2.0 |
| PDF.js 4.10.38 (`pdf.min.mjs`, `pdf.worker.min.mjs`, unchanged, inside `TcAgent.exe`) | shows PDF documents in the page of the web Advisor | Apache License 2.0 – Mozilla Foundation and contributors |
| jsQR 1.4.0 (`jsQR.js`, unchanged, inside `TcAgent.exe`) | reads the QR codes of the I/Os on a phone whose browser cannot do it itself | Apache License 2.0 – Cosmo Wolfe and contributors |
| Whisper.net (`Whisper.net.dll`, inside `TcAgent.exe`) | speech to text for the voice input of the TcAgent Chat (`TcAgent.exe stt`); its native whisper.cpp libraries and the Whisper models are not included - see below | MIT – Sandro Hanea |
| Adobe Glyph List, Zapf Dingbats Glyph List (embedded in PdfPig) | mapping PDF glyph names to characters | BSD-3-Clause – Adobe Systems Incorporated |
| Adobe Core 14 AFM files (embedded in PdfPig) | metrics of the 14 standard PDF fonts | Adobe AFM license (below) |
| TcUnit (`thirdparty\TcUnit\<version>\TcUnit.library`, unchanged) | PLC unit test framework, installed into the TwinCAT library repository only when missing or older (`tc_library action=ensure_tcunit`, `tcunit ensure`) | MIT – Jakob Sagatowski and contributors |
| Fluent UI System Icons (path data of 19 icons compiled into `TcAgentBridge.dll`, `ChatIcons.cs` and `CardIcons.cs`) | icons of the action bar under each answer, of the conversation bar and of the cards in the TcAgent Chat | MIT – Microsoft Corporation |
| Voice files of the chat notices and quips (`sounds\<language>\<character>\*.wav`, `sounds\<language>\quip-*.wav`), generated with ElevenLabs text to speech | spoken notices in the TcAgent Chat (question, confirmation, done) in four voice characters, English and German | ElevenLabs commercial licence for content generated under a paid subscription (see the ElevenLabs section below); details per file in `sounds\SOUNDS-LICENSE.md` |
| Typing sound (`sounds\effects\work-typing.wav`), generated with ElevenLabs Sound Effects, model SFX v3, Starter subscription, generated 2026-12-07 | the optional typing sound while the agent works in the TcAgent Chat | ElevenLabs commercial licence for content generated under a paid subscription (see the ElevenLabs section below) |

**Not included in the package:**

* **EnvDTE / Visual Studio automation assemblies** – loaded at runtime from the user's own Visual Studio installation.
* **TwinCAT Automation Interface interop** – generated on the user's machine from the local TwinCAT installation.
* Packages used only to compile the Visual Studio extension (Visual Studio SDK, VSSDK build tools) are not redistributed.
* **whisper.cpp / ggml native libraries** (`whisper.dll`, `ggml*-whisper.dll` of the NuGet packages `Whisper.net.Runtime`,
  `Whisper.net.Runtime.NoAvx` and `Whisper.net.Runtime.Vulkan` 1.8.1, MIT – The ggml authors, Sandro Hanea) – not shipped. Switching voice input on
  installs them into `%LOCALAPPDATA%\TcAgent\voice` from nuget.org or an offline folder, checked against a fixed SHA-256.
* **Whisper models** – not shipped. The voice input settings download a ggml model of whisper.cpp's model repository
  (the Whisper weights of OpenAI, MIT License) on request, or use a file the user chooses.
* **llama.cpp / ggml** (`llama-server.exe` and its libraries of the release build `b13518`, `win-vulkan-x64`, MIT – The
  ggml authors) – not shipped. Switching inline completion on installs them into `%LOCALAPPDATA%\TcAgent\completion` from
  github.com or an offline folder, checked against a fixed SHA-256.
* **Code models for inline completion** – not shipped. The inline completion settings download a Qwen2.5-Coder base model
  in GGUF (Apache-2.0 – Alibaba Cloud / Qwen team; GGUF builds of ggml-org) from huggingface.co on request, checked against
  a fixed SHA-256, or use a file the user chooses.
* **Exo 2 and Inter** (SIL Open Font License 1.1 – The Exo 2 Project Authors, The Inter Project Authors) – small subsets of the
  fonts are embedded in the diagrams of the documentation (`docs/img/*.svg`); license texts in `tools/diagrams/fonts`.
* **ElevenLabs** – the text-to-speech and sound-effects services were used only to generate the voice files and the
  typing sound; no TTS or sound-effects engine, model or service access ships with TcAgent.

---

## .NET runtime and libraries

Applies to the .NET runtime, `Microsoft.Extensions.*`, `System.*` packages and System.Reactive. The .NET runtime contains
further third-party components; their notices are in `THIRD-PARTY-NOTICES-DOTNET.TXT` next to `TcAgent.exe` (copied
unchanged from the .NET runtime package).

The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

---

## Beckhoff.TwinCAT.Ads

The MIT License (MIT)
Copyright (c) 2024 Beckhoff Automation GmbH & Co. KG

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

---

## jsQR

Source: <https://github.com/cozmo/jsQR>, licensed under the Apache License, Version 2.0 (full text below, in the section PdfPig).

---

## PDF.js

Source: <https://github.com/mozilla/pdf.js> – Copyright 2024 Mozilla Foundation, licensed under the Apache License, Version 2.0 (full text
below, in the section PdfPig). It contains OpenJPEG:

```
/*
 * The copyright in this software is being made available under the 2-clauses 
 * BSD License, included below. This software may be subject to other third 
 * party and contributor rights, including patent rights, and no such rights
 * are granted under this license.
 *
 * Copyright (c) 2002-2014, Universite catholique de Louvain (UCL), Belgium
 * Copyright (c) 2002-2014, Professor Benoit Macq
 * Copyright (c) 2003-2014, Antonin Descampe
 * Copyright (c) 2003-2009, Francois-Olivier Devaux
 * Copyright (c) 2005, Herve Drolon, FreeImage Team
 * Copyright (c) 2002-2003, Yannick Verschueren
 * Copyright (c) 2001-2003, David Janssens
 * Copyright (c) 2011-2012, Centre National d'Etudes Spatiales (CNES), France 
 * Copyright (c) 2012, CS Systemes d'Information, France
 *
 * All rights reserved.
 *
 * Redistribution and use in source and binary forms, with or without
 * modification, are permitted provided that the following conditions
 * are met:
 * 1. Redistributions of source code must retain the above copyright
 *    notice, this list of conditions and the following disclaimer.
 * 2. Redistributions in binary form must reproduce the above copyright
 *    notice, this list of conditions and the following disclaimer in the
 *    documentation and/or other materials provided with the distribution.
 *
 * THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS `AS IS'
 * AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
 * IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
 * ARE DISCLAIMED.  IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE
 * LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR
 * CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF
 * SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS
 * INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
 * CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE)
 * ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
 * POSSIBILITY OF SUCH DAMAGE.
 */
```

## PdfPig

Source: <https://github.com/UglyToad/PdfPig> – licensed under the Apache License, Version 2.0 (full text below).

PdfPig notices (from its `NOTICES.txt`): this product includes software developed at The Apache Software Foundation
(<http://www.apache.org/>); it is based on source code originally developed in the PDFBox and FontBox projects
(Copyright (c) 2002-2007, www.pdfbox.org); it contains the Adobe Glyph List (Copyright (c) 1997-2010 Adobe Systems
Incorporated) and the Zapf Dingbats Glyph List (Copyright (c) 2002, 2010 Adobe Systems Incorporated).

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

---

## Adobe Glyph List and Zapf Dingbats Glyph List

Embedded in PdfPig.

```text
Copyright 1997, 1998, 2002, 2007, 2010 Adobe Systems Incorporated.
All rights reserved.

Redistribution and use in source and binary forms, with or
without modification, are permitted provided that the
following conditions are met:

Redistributions of source code must retain the above
copyright notice, this list of conditions and the following
disclaimer.

Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following
disclaimer in the documentation and/or other materials
provided with the distribution.

Neither the name of Adobe Systems Incorporated nor the names
of its contributors may be used to endorse or promote
products derived from this software without specific prior
written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND
CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES,
INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR
CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT
NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION)
HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR
OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

---

## Adobe Core 14 AFM files

Embedded in PdfPig: font metrics of Courier, Helvetica, Times (each regular, bold, italic/oblique, bold italic/oblique),
Symbol and ZapfDingbats, with their copyright notices (Copyright (c) 1985-1997 Adobe Systems Incorporated. All Rights
Reserved. Helvetica and Times are trademarks of Linotype-Hell AG and/or its subsidiaries. ITC Zapf Dingbats is a
registered trademark of International Typeface Corporation).

```text
This file and the 14 PostScript(R) AFM files it accompanies may be used, copied, and distributed for any purpose and
without charge, with or without modification, provided that all copyright notices are retained; that the AFM files
are not distributed without this file; that all modifications to this file or any of the AFM files are prominently
noted in the modified file(s); and that this paragraph is not modified. Adobe Systems has no responsibility or
obligation to support the use of the AFM files.
```

---

## TcUnit

Source: https://github.com/tcunit/TcUnit - the license is also shipped next to the library (`thirdparty\TcUnit\LICENSE`).

MIT License

Copyright (c) 2018 Jakob Sagatowski and contributors
(https://github.com/tcunit/TcUnit/graphs/contributors)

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

---

## Fluent UI System Icons

Source: https://github.com/microsoft/fluentui-system-icons - the path data of `thumb_like`, `thumb_dislike` (regular and
filled), `arrow_clockwise`, `copy`, `delete`, `panel_left`, `compose` and `search` (20 px) is used; the last three are written
with absolute coordinates, their shapes are unchanged. The cards use `shield_error`, `lock_closed`, `question_circle`, `edit`,
`warning`, `checkmark_circle`, `dismiss_circle`, `hourglass` and `timer` (20 px, filled).

MIT License

Copyright (c) 2020 Microsoft Corporation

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

---

## Whisper.net

Source: https://github.com/sandrohanea/whisper.net (NuGet `Whisper.net` 1.8.1) - the .NET binding of whisper.cpp, used
unchanged. Its runtime packages with the prebuilt native libraries (`Whisper.net.Runtime`, `Whisper.net.Runtime.NoAvx`, `Whisper.net.Runtime.Vulkan`) are
installed on demand only, not shipped.

MIT License

Copyright (c) 2024 sandrohanea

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

---

## whisper.cpp and ggml

Source: https://github.com/ggml-org/whisper.cpp - built into the native libraries of the Whisper.net runtimes
(`whisper.dll`, `ggml*-whisper.dll`), which TcAgent installs on demand (not shipped). The model files offered for download come from its model repository; the Whisper
weights are published by OpenAI under the MIT License.

MIT License

Copyright (c) 2023-2026 The ggml authors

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

---

## ElevenLabs (voice files of the chat notices)

Source: ElevenLabs text to speech (https://elevenlabs.io). The voice files in `sounds\<language>\<character>\` and the
quips `sounds\<language>\quip-*.wav` were
generated by the maintainer of TcAgent under a paid ElevenLabs subscription; ElevenLabs grants a commercial licence for
content generated during a paid subscription (not for beta services). Voices from the ElevenLabs Voice Library: German
(`de`) "Arthur Holm - German AI Voice Agent", English (`en`) "Wyman - Conversational, Relaxed, Podcast"; model Eleven v4. The files were
converted to WAV (PCM 16 bit, mono, 24 kHz) and ship unchanged otherwise. The chime (`sounds\chime.wav`) is own work under
the license of TcAgent. Voice, model, plan and the licence of every file of the sound pack: `sounds\SOUNDS-LICENSE.md` (in
the source: `vsbridge\sounds\SOUNDS-LICENSE.md`). TcAgent clones or imitates no real person's voice.

The typing sound `sounds\effects\work-typing.wav` comes from ElevenLabs Sound Effects, model SFX v3 (generally
available, not beta), generated 2026-12-07 by the maintainer under the same Starter subscription; converted to WAV
(PCM 16 bit, mono, 24 kHz), trimmed and made quieter than the voices.
