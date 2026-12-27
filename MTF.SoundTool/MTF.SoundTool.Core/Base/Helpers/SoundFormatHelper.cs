/*
    This file is part of MTF Sound Tool.
    MTF Sound Tool is free software: you can redistribute it
    and/or modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation, either version 3 of
    the License, or (at your option) any later version.
    MTF Sound Tool is distributed in the hope that it will
    be useful, but WITHOUT ANY WARRANTY; without even the implied
    warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.
    See the GNU General Public License for more details.
    You should have received a copy of the GNU General Public License
    along with MTF Sound Tool. If not, see <https://www.gnu.org/licenses/>6.
*/

using System.IO;
using MTF.SoundTool.Base.Types;

namespace MTF.SoundTool.Base.Helpers
{
    public static class SoundFormatHelper
    {
        public const string FWSE = "FWSE";
        public const string XSEW = "XSEW";
        public const string MADP = "MADP";
        public const string WAVE = "WAVE";

        public static string DetectFormat(string FilePath, out string Error)
        {
            string FileName = Path.GetFileName(FilePath);
            string Magic = "";
            Error = null;

            using (FileStream FS = new FileStream(FilePath, FileMode.Open, FileAccess.Read))
            {
                using (BinaryReader BR = new BinaryReader(FS))
                {
                    for (int i = 0; i < 4 && FS.Position < FS.Length; i++)
                        Magic += (char)BR.ReadByte();
                }
            }

            switch (Magic)
            {
                case FWSE:
                    return FWSEHelper.ValidadeFWSEFile(FilePath, out Error) ? FWSE : null;
                case MADP:
                    return MCA3DSHelper.ValidadeMCAFile(FilePath, out Error) ? MADP : null;
                case "RIFF":
                    if (XSEWHelper.ValidadeXSEWFile(FilePath))
                        return XSEW;

                    return WAVEHelper.ValidadeWAVEFile(FilePath, out Error) ? WAVE : null;
                default:
                    Error = $"Error reading {FileName}: Unknown file format, please refer to a valid FWSE, XSEW, MADP or WAVE file.";
                    return null;
            }
        }

        public static object ReadSoundFile(string FilePath, string Format, int Index = 0)
        {
            switch (Format)
            {
                case FWSE:
                    return FWSEHelper.ReadFWSE(FilePath, Index);
                case XSEW:
                    return XSEWHelper.ReadXSEW(FilePath, Index);
                case MADP:
                    return MCA3DSHelper.ReadMCA(FilePath);
                case WAVE:
                    return WAVEHelper.ReadWAVE(FilePath);
                default:
                    throw new MTFFormatException($"Error reading {Path.GetFileName(FilePath)}: Unknown file format.");
            }
        }

        public static SoundInfo GetSoundInfo(string FilePath)
        {
            string Magic = "";

            using (FileStream FS = new FileStream(FilePath, FileMode.Open, FileAccess.Read))
            {
                using (BinaryReader BR = new BinaryReader(FS))
                {
                    for (int i = 0; i < 4 && FS.Position < FS.Length; i++)
                        Magic += (char)BR.ReadByte();
                }
            }

            if (Magic == "OggS")
                return OggHelper.ReadOggInfo(FilePath);

            string Format = DetectFormat(FilePath, out string Error);

            if (Format == null)
                throw new MTFFormatException(Error);

            SoundInfo Info = new SoundInfo();
            Info.Format = Format;
            Info.FileSize = (int)new FileInfo(FilePath).Length;

            switch (ReadSoundFile(FilePath, Format))
            {
                case FWSE FWSEFile:
                    Info.Samples = FWSEFile.Samples;
                    Info.Channels = FWSEFile.NumChannels;
                    Info.SampleRate = FWSEFile.SampleRate;
                    break;
                case XSEW XSEWFile:
                    Info.Samples = XSEWFile.Samples;
                    Info.Channels = XSEWFile.NumChannels;
                    Info.SampleRate = (int)XSEWFile.SampleRate;
                    break;
                case MCA3DS MCAFile:
                    Info.Samples = MCAFile.Samples;
                    Info.Channels = MCAFile.NumChannels;
                    Info.SampleRate = MCAFile.SampleRate;
                    Info.HasLoopInfo = true;
                    Info.LoopStart = MCAFile.LoopStart;
                    Info.LoopEnd = MCAFile.LoopEnd;
                    break;
                case WAVE WAVEFile:
                    Info.Samples = (int)(WAVEFile.Subchunk2Size / WAVEFile.BlockAlign);
                    Info.Channels = WAVEFile.NumChannels;
                    Info.SampleRate = (int)WAVEFile.SampleRate;
                    break;
            }

            return Info;
        }
    }
}
