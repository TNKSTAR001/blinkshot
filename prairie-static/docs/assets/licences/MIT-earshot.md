# earshot sounds

Sounds created by **Leon Lin** in [earshot](https://github.com/Leonxlnx/earshot)
(MIT, <https://leonxlnx.github.io/earshot-site/>). This credit covers every
sound in this folder.

The `.mp3` files in this folder are the sounds of earshot 1.0.0 as the
project's site publishes them (<https://leonxlnx.github.io/earshot-site/>,
`data/sounds.json` and `sounds/<id>.mp3`), rendered by earshot from their ids.
Every sound is brought to one loudness (-21 LUFS integrated, EBU R128, never
above a -1 dBFS true peak) and encoded as MP3 (LAME VBR 4), with no metadata.

Some sounds are made from recordings in the public domain (CC0 1.0, or an
explicit dedication): earshot keeps each recording as numbers and renders a
new take, so no recording ships here. Who recorded them is in
`CREDITS-RECORDINGS.md`, and on each sound as data (`credits`).

`scripts/extract/extract-earshot.ts` brings the folder up to the version the
site publishes now, keeping every sound already here:
`pnpm --filter @storytype/sounds-earshot extract:earshot --cache <folder>`.

## The earshot licence

MIT License

Copyright (c) 2026 Leon Lin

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
