MT Framework Sound Tool
=======================

Open, play, convert and replace the sounds and music of Capcom's [MT Framework](https://en.wikipedia.org/wiki/MT_Framework) 1.x & 2.x games, on PC and Nintendo 3DS.

[Download Latest Version](https://raw.githubusercontent.com/LuBuCake/MTF.SoundTool/main/MTF.SoundTool/MTF.SoundTool.Versioning/MTF.SoundTool/latest.zip) · [User Guide (PDF)](MTF.SoundTool/MTF.SoundTool/MTF%20Sound%20Tool%20-%20User%20Guide.pdf) · [Changelog](MTF.SoundTool/MTF.SoundTool/changelog.txt) · [Forum Topic](https://residentevilmodding.boards.net/thread/15557/mt-framework-sound-tool)

![Sound Converter](MTF.SoundTool/Screenshots/3.PNG)

## Supported games

| Game | Platform | What you can edit |
|---|---|---|
| Resident Evil 5 | PC | Sound packs (.spc, FWSE), music lists (.stq) |
| Resident Evil 6 | PC | Sound packs (.spc, XSEW), music lists (.stq) |
| Resident Evil 0, Revelations, Revelations 2 | PC | Music lists (.stq / .stqr) |
| Ultimate Marvel vs. Capcom 3 | PC | Music lists (.stq) |
| The Great Ace Attorney Chronicles | PC | Mono and stereo sounds (.xsew / .724DF879) |
| Lost Planet | PC | Sound packs (.spc), still being tested |
| Resident Evil: The Mercenaries 3D | 3DS | Sounds and music (.mca), music lists (.stq) |
| Monster Hunter 3 Ultimate | 3DS | Sounds and music (.mca), music lists (.stq) |
| Monster Hunter Generations | 3DS | Sounds and music (.mca), music lists (.stqr) |
| EX Troopers | 3DS | Sounds and music (.mca) |

## Features

* **SPC Editor**: play, extract and replace the sound effects inside .spc packs (Resident Evil 5/6). Replace one sound or many at once; looped sounds keep their loop.
* **STQ Editor**: edit the music lists that tell the game the length, channels, sample rate and loop points of each song. **Sync with audio files** fills everything in automatically from a folder of songs (.sngw, .ogg, .mca, .wav, .xsew, .fwse). For Resident Evil 5 you can also add new sounds and choose when the game plays them.
* **Sound Converter**: convert between WAVE, FWSE, XSEW and MADP (.mca), many files at once.
  * Change the sample rate and switch between mono and stereo while converting.
  * Accepts most WAVE files (8/16/24/32 bit and float), mixed formats in the same list, and drag and drop.
  * Saves MADP files using the game's original .mca files as templates, as required by the Monster Hunter games and EX Troopers.
* Play and pause any sound right inside the tool.
* Automatic updates.

## Pre-requisites

* Windows 7 or newer
* [.NET Framework 4.8](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48)

## Screenshots

| SPC Editor | STQ Editor |
|---|---|
| ![SPC Editor](MTF.SoundTool/Screenshots/1.PNG) | ![STQ Editor](MTF.SoundTool/Screenshots/2.PNG) |

## Icon

<div>Icons made by <a href="https://www.flaticon.com/authors/flat-icons" title="Flat Icons">Flat Icons</a> from <a href="https://www.flaticon.com/" title="Flaticon">www.flaticon.com</a></div>

## Credits

* [vgmstream](https://github.com/vgmstream/vgmstream): reference for the MT Framework audio formats and codecs.
* [gc-dspadpcm-encode](https://github.com/jackoalan/gc-dspadpcm-encode) by Jack Andersen (MIT License): base of the DSP-ADPCM encoder used for .mca files.

## License

MT Framework Sound Tool codebase is licensed under GPL V3.0.
Please refer to the LICENSE file for detailed information.
