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

using System;
using System.IO;
using MTF.SoundTool.Base.Types;

namespace MTF.SoundTool.Base.Helpers
{
    public static class OggHelper
    {
        public const string OGG = "OGG";

        private const int PageHeaderSize = 27;

        public static SoundInfo ReadOggInfo(string FilePath)
        {
            string FileName = Path.GetFileName(FilePath);
            byte[] Data = File.ReadAllBytes(FilePath);

            SoundInfo Info = new SoundInfo();
            Info.Format = OGG;
            Info.FileSize = Data.Length;

            long LastGranule = -1;
            int Position = 0;

            while (Position + PageHeaderSize <= Data.Length)
            {
                if (Data[Position] != 'O' || Data[Position + 1] != 'g' || Data[Position + 2] != 'g' || Data[Position + 3] != 'S')
                    throw new MTFFormatException($"Error reading {FileName}: Invalid Ogg page at 0x{Position:X}.");

                long Granule = BitConverter.ToInt64(Data, Position + 6);
                int SegmentCount = Data[Position + 26];
                int BodyStart = Position + PageHeaderSize + SegmentCount;
                int BodySize = 0;

                if (BodyStart > Data.Length)
                    throw new MTFFormatException($"Error reading {FileName}: Truncated Ogg page at 0x{Position:X}.");

                for (int i = 0; i < SegmentCount; i++)
                    BodySize += Data[Position + PageHeaderSize + i];

                if (Info.Channels == 0 && BodyStart + 16 <= Data.Length && Data[BodyStart] == 1 && Data[BodyStart + 1] == 'v' && Data[BodyStart + 2] == 'o' && Data[BodyStart + 3] == 'r' && Data[BodyStart + 4] == 'b' && Data[BodyStart + 5] == 'i' && Data[BodyStart + 6] == 's')
                {
                    Info.Channels = Data[BodyStart + 11];
                    Info.SampleRate = BitConverter.ToInt32(Data, BodyStart + 12);
                }

                if (Granule >= 0)
                    LastGranule = Granule;

                Position = BodyStart + BodySize;
            }

            if (Info.Channels == 0)
                throw new MTFFormatException($"Error reading {FileName}: Vorbis identification header not found, only Ogg Vorbis files are supported.");

            if (LastGranule < 0 || LastGranule > int.MaxValue)
                throw new MTFFormatException($"Error reading {FileName}: Could not determine the sample count.");

            Info.Samples = (int)LastGranule;

            return Info;
        }
    }
}
