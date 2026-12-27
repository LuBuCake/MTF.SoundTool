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
using System.Linq;
using MTF.SoundTool.Base.Helpers;
using MTF.SoundTool.Base.Types;
using Xunit;

namespace MTF.SoundTool.Tests
{
    public class SoundInfoTests
    {
        private static byte[] OggPage(long Granule, byte[] Body)
        {
            using (MemoryStream MS = new MemoryStream())
            {
                using (BinaryWriter BW = new BinaryWriter(MS))
                {
                    BW.Write(new[] { (byte)'O', (byte)'g', (byte)'g', (byte)'S' });
                    BW.Write((byte)0);
                    BW.Write((byte)0);
                    BW.Write(Granule);
                    BW.Write(1);
                    BW.Write(0);
                    BW.Write(0);
                    BW.Write((byte)1);
                    BW.Write((byte)Body.Length);
                    BW.Write(Body);
                    BW.Flush();

                    return MS.ToArray();
                }
            }
        }

        private static byte[] VorbisIdentification(byte Channels, int SampleRate)
        {
            byte[] Body = new byte[30];
            Body[0] = 1;
            "vorbis".Select(x => (byte)x).ToArray().CopyTo(Body, 1);
            Body[11] = Channels;
            BitConverter.GetBytes(SampleRate).CopyTo(Body, 12);

            return Body;
        }

        [Fact]
        public void ReadOggInfo_UsesLastGranuleAndIdentificationHeader()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                string FilePath = Temp.File("stream.sngw");
                File.WriteAllBytes(FilePath, OggPage(0, VorbisIdentification(2, 44100)).Concat(OggPage(-1, new byte[10])).Concat(OggPage(123456, new byte[20])).Concat(OggPage(-1, new byte[5])).ToArray());

                SoundInfo Info = SoundFormatHelper.GetSoundInfo(FilePath);

                Assert.Equal(OggHelper.OGG, Info.Format);
                Assert.Equal(123456, Info.Samples);
                Assert.Equal(2, Info.Channels);
                Assert.Equal(44100, Info.SampleRate);
                Assert.False(Info.HasLoopInfo);
            }
        }

        [Fact]
        public void ReadOggInfo_RejectsNonVorbisStreams()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                string FilePath = Temp.File("opus.ogg");
                File.WriteAllBytes(FilePath, OggPage(0, new byte[30]).Concat(OggPage(48000, new byte[10])).ToArray());

                Assert.Throws<MTFFormatException>(() => OggHelper.ReadOggInfo(FilePath));
            }
        }

        [Fact]
        public void FindSoundFile_PrefersTheEntryPath()
        {
            ILookup<string, string> SoundFiles = new[]
            {
                @"C:\game\nativePC\sound\voice\a\jo_10.sngw",
                @"C:\game\nativePC\sound\voice\b\jo_10.sngw",
                @"C:\game\nativePC\sound\bgm\only_one.sngw"
            }.ToLookup(x => Path.GetFileNameWithoutExtension(x), StringComparer.OrdinalIgnoreCase);

            Assert.Equal(@"C:\game\nativePC\sound\voice\b\jo_10.sngw", STRQHelper.FindSoundFile(new STRQEntry { Path = @"sound\voice\b\", Name = "jo_10" }, SoundFiles));
            Assert.Equal(@"C:\game\nativePC\sound\bgm\only_one.sngw", STRQHelper.FindSoundFile(new STRQEntry { Path = @"elsewhere\", Name = "ONLY_ONE" }, SoundFiles));
            Assert.Null(STRQHelper.FindSoundFile(new STRQEntry { Path = @"sound\voice\c\", Name = "jo_10" }, SoundFiles));
            Assert.Null(STRQHelper.FindSoundFile(new STRQEntry { Path = @"sound\", Name = "missing" }, SoundFiles));
        }

        [Fact]
        public void ApplySoundInfo_UpdatesOnlyStoredFields()
        {
            STRQ RE5 = new STRQ { Version = (int)STRQVersion.RE5 };
            STRQ Merc3D = new STRQ { Version = (int)STRQVersion.MERC3D };
            SoundInfo Ogg = new SoundInfo { Format = OggHelper.OGG, FileSize = 700, Samples = 1000, Channels = 2, SampleRate = 44100 };
            SoundInfo MCA = new SoundInfo { Format = SoundFormatHelper.MADP, FileSize = 900, Samples = 2000, Channels = 1, SampleRate = 32000, HasLoopInfo = true, LoopStart = 10, LoopEnd = 1990 };

            STRQEntry RE5Entry = new STRQEntry { Duration = 1, Channels = 1, SampleRate = 48000, LoopStart = -1, LoopEnd = -1 };
            Assert.True(STRQHelper.ApplySoundInfo(RE5, RE5Entry, Ogg));
            Assert.Equal(1000, RE5Entry.Duration);
            Assert.Equal(700, RE5Entry.FileSize);
            Assert.Equal(2, RE5Entry.Channels);
            Assert.Equal(48000, RE5Entry.SampleRate);
            Assert.Equal(-1, RE5Entry.LoopStart);
            Assert.False(STRQHelper.ApplySoundInfo(RE5, RE5Entry, Ogg));

            STRQEntry MercEntry = new STRQEntry { Duration = 2000, Channels = 1, SampleRate = 32000, LoopStart = 0, LoopEnd = 0 };
            Assert.True(STRQHelper.ApplySoundInfo(Merc3D, MercEntry, MCA));
            Assert.Equal(10, MercEntry.LoopStart);
            Assert.Equal(1990, MercEntry.LoopEnd);
            Assert.Equal(900, MercEntry.FileSize);

            STRQEntry WaveEntry = new STRQEntry { FileSize = 123 };
            STRQHelper.ApplySoundInfo(RE5, WaveEntry, new SoundInfo { Format = SoundFormatHelper.WAVE, FileSize = 5000, Samples = 1000, Channels = 1 });
            Assert.Equal(123, WaveEntry.FileSize);
        }
    }
}
