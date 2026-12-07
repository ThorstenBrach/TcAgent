# TcAgent sounds – sources and licences

Layout: `sounds/chime.wav`, `sounds/<language>/<file>.wav` (e.g. `en`, `de`), `sounds/sounds.json` (event -> file, text;
characters -> label, texts). Voice characters: `sounds/<language>/<character>/question.wav | confirmation.wav | done.wav`
(`serious`, `funny`, `sarcastic`). A notice resolves `<lang>/<character>/` -> `en/<character>/` -> `<lang>/` -> `en/`.
Format: WAV, PCM 16 bit, mono, 24 kHz.

| Files | Source | Licence |
|---|---|---|
| `chime.wav` | synthesised with ffmpeg (two sine tones) | own work, same licence as TcAgent |
| `de/*.wav` | German voice files: generated with a commercial TTS service by the maintainer | service, voice and licence: TO FILL IN before release |
| `en/*.wav` | Kokoro-82M v1.0 (int8 ONNX, voice `am_fenrir`) via kokoro-onnx, rendered offline | Kokoro model and voices: Apache-2.0; kokoro-onnx: MIT |

No TTS engine ships with TcAgent. No real person's voice is cloned or imitated.

Render settings (en): Kokoro speed 0.9; ffmpeg `asetrate=24000*0.92,aresample=24000,atempo=1.04,equalizer=f=120:t=q:w=1:g=3,aecho=0.8:0.5:40:0.15,loudnorm=I=-18:TP=-2`.

Adding a language: put WAV files with the same names in `sounds/<language>/`, record the source and its licence here. The licence must allow redistribution in a commercial product.

Adding character files: put them in `sounds/<language>/<character>/` and add a row for them, e.g. `de/*/*.wav` (all
characters of a language) or `en/funny/*.wav` (one character). Patterns are globs: `*` stays inside one folder, `**`
spans folders - so `en/*.wav` does not cover `en/funny/*.wav`, and a character from another source cannot ship under
the licence of the top-level files.

Release guard: `build-vsix.ps1 -Release` (and `tools/publish-marketplace.ps1`) fails while an audio file has no row here or this file still holds a fill-in placeholder (`tools/check-audio-licences.ps1`); a development build only warns.
