# TcAgent sounds – sources and licences

Layout: `sounds/chime.wav`, `sounds/sounds.json` (event -> file, text; characters -> label, texts) and the voice
characters `sounds/<language>/<character>/question.wav | confirmation.wav | done.wav` (`normal`, `serious`, `funny`,
`sarcastic`; languages `en`, `de`). A notice resolves `<lang>/<character>/` -> `en/<character>/` -> `<lang>/normal/` ->
`en/normal/`. Quips (`sounds/<language>/*.wav`) are not shipped yet.
Format: WAV, PCM 16 bit, mono, 24 kHz.

| Files | Source | Licence |
|---|---|---|
| `chime.wav` | synthesised with ffmpeg (two sine tones) | own work, same licence as TcAgent |
| `de/*/*.wav` | ElevenLabs text to speech, voice "Arthur Holm - German AI Voice Agent" (ElevenLabs Voice Library); model Eleven v4 (all characters); generated 2026-12-07 by the maintainer | paid ElevenLabs subscription, plan Starter (active since 2026-12-07); ElevenLabs grants a commercial licence for content generated during a paid subscription (not for beta services) |
| `en/*/*.wav` | ElevenLabs text to speech, voice "Wyman - Conversational, Relaxed, Podcast" (ElevenLabs Voice Library); model Eleven v4 (all characters); generated 2026-12-07 by the maintainer | paid ElevenLabs subscription, plan Starter (active since 2026-12-07); ElevenLabs grants a commercial licence for content generated during a paid subscription (not for beta services) |

No TTS engine ships with TcAgent. The voices are stock voices of the ElevenLabs Voice Library; TcAgent clones or imitates
no real person's voice.

Conversion: the ElevenLabs output was converted with ffmpeg to WAV, PCM 16 bit, mono, 24 kHz.

Adding a language or a character: put WAV files with the same names in `sounds/<language>/<character>/`, list the
character in `sounds.json` and record the source and its licence here. The licence must allow redistribution in a
commercial product. Patterns are globs: `*` stays inside one folder, `**` spans folders - so `de/*/*.wav` covers all
characters of a language, `en/funny/*.wav` one character, and `en/*.wav` only files directly in `en/`.

Release guard: `build-vsix.ps1 -Release` (and `tools/publish-marketplace.ps1`) fails while an audio file has no row here or this file still holds a fill-in placeholder (`tools/check-audio-licences.ps1`); a development build only warns.
