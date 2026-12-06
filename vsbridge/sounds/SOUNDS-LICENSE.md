# TcAgent sounds – sources and licences

Layout: `sounds/chime.wav`, `sounds/<language>/<file>.wav` (e.g. `en`, `de`), `sounds/sounds.json` (event -> file, text).
A missing language or file falls back to `en`. Format: WAV, PCM 16 bit, mono, 24 kHz.

| Files | Source | Licence |
|---|---|---|
| `chime.wav` | synthesised with ffmpeg (two sine tones) | own work, same licence as TcAgent |
| `de/*.wav` | German voice files: generated with a commercial TTS service by the maintainer | service, voice and licence: TO FILL IN before release |
| `en/*.wav` | Kokoro-82M v1.0 (int8 ONNX, voice `am_fenrir`) via kokoro-onnx, rendered offline | Kokoro model and voices: Apache-2.0; kokoro-onnx: MIT |

No TTS engine ships with TcAgent. No real person's voice is cloned or imitated.

Render settings (en): Kokoro speed 0.9; ffmpeg `asetrate=24000*0.92,aresample=24000,atempo=1.04,equalizer=f=120:t=q:w=1:g=3,aecho=0.8:0.5:40:0.15,loudnorm=I=-18:TP=-2`.

Adding a language: put WAV files with the same names in `sounds/<language>/`, record the source and its licence here. The licence must allow redistribution in a commercial product.

Release guard: `build-vsix.ps1 -Release` (and `tools/publish-marketplace.ps1`) fails while an audio file has no row here or this file still holds a fill-in placeholder (`tools/check-audio-licences.ps1`); a development build only warns.
