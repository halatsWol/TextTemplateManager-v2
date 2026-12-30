# TextTemplateManager tutorial video

- `TextTemplateManager tutorial.prproj`: the Premiere Pro 2023 project. Main sequence `TTM Tutorial` (bin Main), one sequence per chapter inside it (bin Chapters). 1920x1080, 30 fps.
- `out/`: subtitles (`.srt`) and chapter marks for the video description (`chapters.txt`). The finished video is exported here too, but Git ignores it.
- `script.md`: the narration text.

## Folders

- `audio/`: the narration, one file per sentence (`chapter_paragraph_sentence.wav`), cut from render r11 with its breaths; files ending in `b` or `c` are later replacements of single sentences (r12: `02_01_2b`; r13: `01_01_3b`, `06_08_2b`, `08_07_1b`, `09_04_1c`, and `04_02_1b`, `09_03_1b`, `11_02_1b` with only a shorter pause). `timings.json` has the text and the time of every word, and names the file where a sentence was replaced. `06_04_1` and `06_04_2` (clipboard) are no longer used in the video; the other files of chapter 6 keep their numbers, so from there on they are one paragraph ahead of `script.md`. New in r14: `08_02_1b`, `08_02_2b` (wrench icon), `08_02_3`, `08_02_4` (which tabs can be pasted; a paragraph of its own in `script.md`).
- `shots/`: the screenshots as captured; `windows/`: the same, cropped to the window and with a shadow, which is what the project uses.
- `graphics/slate`, `graphics/amber`: background, titles, boxes, key caps and so on, once per colour scheme.
- `tools/`: everything that generates the files and the project.
- `voice/`: the scripts that made and checked the narration; `say.json` has the spellings meant only for the voice. `voice_sample.wav` is the voice every sentence is cloned from (made with Kokoro, a mix of two of its voices); new sentences need it to sound the same. `last_render/` (not in Git) has the last full recording and its script, which `rebuild.py` takes unchanged sentences from.

## Git setup

Premiere saves the absolute path of every file in the project. `tools/relative_paths.py` turns them into relative ones when the project is committed; the project on the PC stays as it is, and Premiere opens the committed version from any folder. Needed once per clone (Python 3 on the PATH):

    git config filter.relativepaths.clean 'python tools/relative_paths.py'
    git config filter.relativepaths.required true

## Changing something in Premiere

Every box, key cap, title and pointer is its own clip on a named track, with position, scale and opacity keyframes, so all of it can be moved, trimmed or replaced by hand. Replace a screenshot by saving a new one over the file in `windows/` (Premiere locks files in use: close the project first).

## Export and check

The project is the master: change it in Premiere, or by script inside the open project. `tools/build.mjs` made the first version; running it again would overwrite every later change, so only use it for a new project under another name.

- Scripts need Premiere open with Window > Extensions > PProPanel.
- `python edits.py old.json timeline.json edits.json` and `node apply_edits.mjs edits.json` put changes of the plan into the open project, clip by clip (keep a copy of the old `timeline.json` first).
- `node run_in_premiere.mjs dump_project.jsx 60 > dump.txt` and `python check_project.py dump.txt` compare every clip of the open project with the plan, start and length.
- `node export_ame.mjs "..\out\new.mp4"` exports with Media Encoder 2023 and `media_encoder.epr` (H.264, 2-pass VBR, 0.6 Mbps, a keyframe every 300 frames, sound 128 kbps, maximum render quality; about 10 minutes, 59 MB; at 0.3 Mbps text gets blurred after fades). `media_encoder_hardware_1.8.epr` is the earlier preset (hardware encoding, 4 minutes, 176 MB). `export.mjs` exports directly from Premiere (about 2 minutes, 315 MB).
- `python check.py <video> <folder>` and `python check_audio.py <video>` compare an export with the original plan (`tools/chapters.py`).

## Colours

`tools/switch_colors.jsx` relinks all graphics to the scheme named in its first line (`node run_in_premiere.mjs switch_colors.jsx`). New scheme: add it in `tools/theme.json` and run `python chapters.py`, which draws the missing images and leaves the project alone.
