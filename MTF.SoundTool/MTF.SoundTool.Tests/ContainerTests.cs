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
using System.Text;
using MTF.SoundTool.Base.Helpers;
using MTF.SoundTool.Base.Types;
using Xunit;

namespace MTF.SoundTool.Tests
{
    public class SPACTests
    {
        private const int FWSEHeaderSize = 1024;
        private const int XSEWHeaderSize = 146;

        private static SPAC CreateSPAC(SPACVersion Version, params int[] Lengths)
        {
            SPAC SPACFile = new SPAC();

            SPACFile.Format = "SPAC";
            SPACFile.Version = (int)Version;
            SPACFile.Sounds = Lengths.Length;
            SPACFile.UnknownDataA = 0x1234;
            SPACFile.UnknownDataB = 0x5678;
            SPACFile.MetaA = Enumerable.Range(1, 16).Select(x => (byte)x).ToArray();
            SPACFile.MetaB = Enumerable.Range(100, 8).Select(x => (byte)x).ToArray();

            if (Version == SPACVersion.RE6)
                SPACFile.XSEWFiles = Lengths.Select((Length, Index) => XSEWHelper.ConvertToXSEW(TestAudio.CreateWAVE(TestAudio.Sine(Length, 1, 48000), 1, 48000), Index)).ToList();
            else
                SPACFile.FWSEFiles = Lengths.Select((Length, Index) => FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(Length, 1, 48000), 1, 48000), Index)).ToList();

            SPACFile.MetaAStart = 0x20 + Lengths.Length * (Version == SPACVersion.RE6 ? XSEWHeaderSize : FWSEHeaderSize);
            SPACFile.MetaBStart = SPACFile.MetaAStart + SPACFile.MetaA.Length;
            SPACFile.SoundDataStart = SPACFile.MetaBStart + SPACFile.MetaB.Length;

            return SPACFile;
        }

        [Theory]
        [InlineData(SPACVersion.LostPlanet)]
        [InlineData(SPACVersion.RE5)]
        [InlineData(SPACVersion.RE6)]
        public void WriteRead_IsByteIdentical(SPACVersion Version)
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                string First = Temp.File("first.spc");
                string Second = Temp.File("second.spc");

                SPACHelper.WriteSPAC(First, CreateSPAC(Version, 1000, 2500, 300));
                SPAC ReadFile = SPACHelper.ReadSPAC(First);
                SPACHelper.WriteSPAC(Second, ReadFile);

                Assert.Equal(3, ReadFile.Sounds);
                Assert.Equal(0x1234, ReadFile.UnknownDataA);
                Assert.Equal(Enumerable.Range(1, 16).Select(x => (byte)x).ToArray(), ReadFile.MetaA);
                Assert.Equal(File.ReadAllBytes(First), File.ReadAllBytes(Second));
            }
        }

        [Fact]
        public void ReplaceSound_FWSE_KeepsOtherSounds()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                SPAC Original = CreateSPAC(SPACVersion.RE5, 1000, 2000, 3000);
                FWSE Replacement = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(9000, 1, 48000, 880), 1, 48000), 1);
                string FilePath = Temp.File("replaced.spc");

                SPACHelper.ReplaceSPACSound(Original, Replacement, 1);
                SPACHelper.WriteSPAC(FilePath, Original);
                SPAC ReadFile = SPACHelper.ReadSPAC(FilePath);

                Assert.Equal(Original.FWSEFiles[0].SoundData, ReadFile.FWSEFiles[0].SoundData);
                Assert.Equal(Replacement.SoundData, ReadFile.FWSEFiles[1].SoundData);
                Assert.Equal(Original.FWSEFiles[2].SoundData, ReadFile.FWSEFiles[2].SoundData);
                Assert.Equal(9000, ReadFile.FWSEFiles[1].Samples);
            }
        }

        [Fact]
        public void ReplaceSound_XSEW_KeepsOtherSounds()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                SPAC Original = CreateSPAC(SPACVersion.RE6, 1000, 2000, 3000);
                XSEW Replacement = XSEWHelper.ConvertToXSEW(TestAudio.CreateWAVE(TestAudio.Sine(9000, 1, 48000, 880), 1, 48000), 1);
                string FilePath = Temp.File("replaced.spc");

                SPACHelper.ReplaceSPACSound(Original, Replacement, 1);
                SPACHelper.WriteSPAC(FilePath, Original);
                SPAC ReadFile = SPACHelper.ReadSPAC(FilePath);

                Assert.Equal(Original.XSEWFiles[0].Subchunk2Data, ReadFile.XSEWFiles[0].Subchunk2Data);
                Assert.Equal(Replacement.Subchunk2Data, ReadFile.XSEWFiles[1].Subchunk2Data);
                Assert.Equal(Original.XSEWFiles[2].Subchunk2Data, ReadFile.XSEWFiles[2].Subchunk2Data);
            }
        }

        [Fact]
        public void ValidadeSPACFile_RejectsUnknownVersion()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                string FilePath = Temp.File("bad.spc");
                SPACHelper.WriteSPAC(FilePath, CreateSPAC(SPACVersion.RE5, 500));

                byte[] Data = File.ReadAllBytes(FilePath);
                BitConverter.GetBytes(7).CopyTo(Data, 4);
                File.WriteAllBytes(FilePath, Data);

                Assert.False(SPACHelper.ValidadeSPACFile(FilePath, out string Error));
                Assert.Contains("bad.spc", Error);
                Assert.Throws<MTFFormatException>(() => SPACHelper.ReadSPAC(FilePath));
            }
        }
    }

    public class STRQTests
    {
        private class EntrySpec
        {
            public string FullPath;
            public int FileSize;
            public int Duration;
            public int Channels;
            public int SampleRate;
            public int LoopStart;
            public int LoopEnd;
            public int UnknownData1;
            public int UnknownData2;
            public int UnknownData3;
        }

        private static byte[] BuildSTRQ(string Format, int Version, int Start, bool HasSampleRate, bool IsUMVC3, byte[] UnknownData, params EntrySpec[] Entries)
        {
            int EntrySize = 4 + (IsUMVC3 ? 4 : 0) + 12 + (HasSampleRate ? 4 : 0) + 8 + (HasSampleRate ? 8 : 0);
            int FileNamePos = Start + Entries.Length * EntrySize + UnknownData.Length;

            using (MemoryStream MS = new MemoryStream())
            {
                using (BinaryWriter BW = new BinaryWriter(MS))
                {
                    BW.Write(Encoding.ASCII.GetBytes(Format));
                    BW.Write(Version);
                    BW.Write(Entries.Length);
                    BW.Write(Enumerable.Range(0, Start - 12).Select(x => (byte)(x % 251)).ToArray());

                    foreach (EntrySpec Entry in Entries)
                    {
                        BW.Write(FileNamePos);

                        if (IsUMVC3)
                            BW.Write(Entry.UnknownData3);

                        BW.Write(Entry.FileSize);
                        BW.Write(Entry.Duration);
                        BW.Write(Entry.Channels);

                        if (HasSampleRate)
                            BW.Write(Entry.SampleRate);

                        BW.Write(Entry.LoopStart);
                        BW.Write(Entry.LoopEnd);

                        if (HasSampleRate)
                        {
                            BW.Write(Entry.UnknownData1);
                            BW.Write(Entry.UnknownData2);
                        }

                        FileNamePos += Entry.FullPath.Length + 1;
                    }

                    BW.Write(UnknownData);

                    foreach (EntrySpec Entry in Entries)
                    {
                        BW.Write(Encoding.ASCII.GetBytes(Entry.FullPath));
                        BW.Write((byte)0);
                    }

                    BW.Flush();

                    return MS.ToArray();
                }
            }
        }

        private static EntrySpec[] SampleEntries()
        {
            return new[]
            {
                new EntrySpec { FullPath = @"sound\bgm\bgm_a01", FileSize = 123456, Duration = 480000, Channels = 2, SampleRate = 44100, LoopStart = 1000, LoopEnd = 470000, UnknownData1 = 11, UnknownData2 = 22, UnknownData3 = 33 },
                new EntrySpec { FullPath = @"sound\voice\vo_b02", FileSize = 654321, Duration = 96000, Channels = 1, SampleRate = 32000, LoopStart = -1, LoopEnd = 0, UnknownData1 = 44, UnknownData2 = 55, UnknownData3 = 66 }
            };
        }

        private static STRQ ReadBytes(TempDirectory Temp, byte[] Data, string FileName = "input.stq")
        {
            string FilePath = Temp.File(FileName);
            File.WriteAllBytes(FilePath, Data);

            return STRQHelper.ReadSTRQ(FilePath);
        }

        private static byte[] WriteBytes(TempDirectory Temp, STRQ STRQFile)
        {
            string FilePath = Temp.File("output.stq");
            STRQHelper.WriteSTRQ(FilePath, STRQFile);

            return File.ReadAllBytes(FilePath);
        }

        [Theory]
        [InlineData("STRQ", (int)STRQVersion.RE5, 0x3C, false, false)]
        [InlineData("STRQ", (int)STRQVersion.RE6, 0x3C, false, false)]
        [InlineData("STQR", (int)STRQVersion.REV1, 0x38, true, false)]
        [InlineData("STQR", (int)STRQVersion.REV2, 0x38, true, false)]
        [InlineData("STRQ", (int)STRQVersion.RE0, 0x38, true, false)]
        [InlineData("STRQ", (int)STRQVersion.RE0, 0x50, true, true)]
        [InlineData("STRQ", (int)STRQVersion.MERC3D, 0x18, true, false)]
        public void ReadWrite_IsByteIdentical(string Format, int Version, int Start, bool HasSampleRate, bool IsUMVC3)
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                byte[] Original = BuildSTRQ(Format, Version, Start, HasSampleRate, IsUMVC3, new byte[] { 9, 8, 7, 6, 5, 4, 3, 2 }, SampleEntries());
                STRQ STRQFile = ReadBytes(Temp, Original);

                Assert.Equal(IsUMVC3 ? (int)STRQVersion.UMVC3 : Version, STRQFile.Version);
                Assert.Equal(2, STRQFile.Entries);
                Assert.Equal(@"sound\bgm\", STRQFile.STRQEntries[0].Path);
                Assert.Equal("bgm_a01", STRQFile.STRQEntries[0].Name);
                Assert.Equal(480000, STRQFile.STRQEntries[0].Duration);
                Assert.Equal(HasSampleRate ? 44100 : 48000, STRQFile.STRQEntries[0].SampleRate);
                Assert.Equal(HasSampleRate ? 32000 : 48000, STRQFile.STRQEntries[1].SampleRate);
                Assert.Equal(Original, WriteBytes(Temp, STRQFile));
            }
        }

        [Fact]
        public void UpdateEntries_RecalculatesNameOffsets()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                STRQ STRQFile = ReadBytes(Temp, BuildSTRQ("STRQ", (int)STRQVersion.RE5, 0x3C, false, false, new byte[0], SampleEntries()));
                int FirstPosition = STRQFile.STRQEntries[0].FileNamePos;

                STRQFile.STRQEntries[0].Path = @"/sound/bgm/custom";
                STRQFile.STRQEntries[0].Name = "my new song";
                STRQFile.STRQEntries[1].Duration = 12345;
                STRQHelper.UpdateEntries(STRQFile);

                STRQ Result = ReadBytes(Temp, WriteBytes(Temp, STRQFile), "edited.stq");

                Assert.Equal(@"sound\bgm\custom\", Result.STRQEntries[0].Path);
                Assert.Equal("mynewsong", Result.STRQEntries[0].Name);
                Assert.Equal(FirstPosition, Result.STRQEntries[0].FileNamePos);
                Assert.Equal(FirstPosition + @"sound\bgm\custom\mynewsong".Length + 1, Result.STRQEntries[1].FileNamePos);
                Assert.Equal(@"sound\voice\", Result.STRQEntries[1].Path);
                Assert.Equal("vo_b02", Result.STRQEntries[1].Name);
                Assert.Equal(12345, Result.STRQEntries[1].Duration);
            }
        }

        [Fact]
        public void ReadWrite_KeepsDefaultSampleRate()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                EntrySpec[] Entries = SampleEntries();
                Entries[1].SampleRate = 0;

                byte[] Original = BuildSTRQ("STQR", (int)STRQVersion.REV2, 0x38, true, false, new byte[0], Entries);
                STRQ STRQFile = ReadBytes(Temp, Original);

                Assert.Equal(48000, STRQFile.STRQEntries[1].SampleRate);
                Assert.Equal(Original, WriteBytes(Temp, STRQFile));

                STRQFile.STRQEntries[1].SampleRate = 32000;

                Assert.Equal(32000, ReadBytes(Temp, WriteBytes(Temp, STRQFile), "edited.stq").STRQEntries[1].SampleRate);
            }
        }

        [Fact]
        public void UpdateEntries_KeepsOffsetsWithNonASCIINames()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                STRQ STRQFile = ReadBytes(Temp, BuildSTRQ("STRQ", (int)STRQVersion.RE5, 0x3C, false, false, new byte[0], SampleEntries()));

                STRQFile.STRQEntries[0].Name = "música-01";
                STRQHelper.UpdateEntries(STRQFile);

                STRQ Result = ReadBytes(Temp, WriteBytes(Temp, STRQFile), "edited.stq");

                Assert.Equal("msica-01", Result.STRQEntries[0].Name);
                Assert.Equal(@"sound\voice\", Result.STRQEntries[1].Path);
                Assert.Equal("vo_b02", Result.STRQEntries[1].Name);
            }
        }

        private static byte[] BuildRE5Requests(byte[] SpeakerData, params int[] SoundIndexes)
        {
            EntrySpec[] Entries = SampleEntries();
            int RequestStart = 0x3C + Entries.Length * 24;
            int RequestEnd = RequestStart + SoundIndexes.Length * STRQRequest.Size;
            int SpeakerStart = (RequestEnd + 15) / 16 * 16;
            byte[] Tables = new byte[SpeakerStart - RequestStart + SpeakerData.Length];

            for (int i = 0; i < SoundIndexes.Length; i++)
            {
                STRQRequest Request = new STRQRequest();
                Request.RequestNumber = (ushort)i;
                Request.SoundIndex = SoundIndexes[i];
                Request.Command = SoundIndexes[i] >= 0 ? (int)STRQCommand.Play : (int)STRQCommand.None;
                Request.Volume = (short)(SoundIndexes[i] >= 0 ? 50 + i : 0);
                Request.Group1 = 13;
                Request.Group2 = 1;
                Request.Link = -1;
                Request.Data.CopyTo(Tables, i * STRQRequest.Size);
            }

            SpeakerData.CopyTo(Tables, SpeakerStart - RequestStart);

            byte[] Result = BuildSTRQ("STRQ", (int)STRQVersion.RE5, 0x3C, false, false, Tables, Entries);
            int[] Header = { SoundIndexes.Length, SpeakerData.Length / 12, 0, 0, 0, 0x3C, RequestStart, -1, SpeakerStart, SpeakerStart + SpeakerData.Length, SpeakerStart + SpeakerData.Length, SpeakerStart + SpeakerData.Length };
            Buffer.BlockCopy(Header, 0, Result, 0x0C, Header.Length * 4);

            return Result;
        }

        private static readonly SoundInfo NewSound = new SoundInfo { Format = OggHelper.OGG, FileSize = 5000, Samples = 48000, Channels = 1, SampleRate = 48000 };

        [Theory]
        [InlineData(0)]
        [InlineData(24)]
        public void RE5Requests_AddAndRemoveRestoresOriginal(int SpeakerSize)
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                byte[] SpeakerData = Enumerable.Range(1, SpeakerSize).Select(x => (byte)x).ToArray();
                byte[] Original = BuildRE5Requests(SpeakerData, 0, 1, -1);
                STRQ STRQFile = ReadBytes(Temp, Original);

                Assert.Equal(3, STRQFile.Requests.Count);
                Assert.Equal(SpeakerData, STRQFile.SpeakerData);
                Assert.Equal(Original, WriteBytes(Temp, STRQFile));

                STRQEntry Entry = STRQHelper.AddEntry(STRQFile, @"sound\bgm\voice\", "vo_new", NewSound);
                STRQRequest Request = STRQHelper.AddRequest(STRQFile);
                STRQHelper.AssignSound(STRQFile, Request, Entry.Index);

                STRQ Result = ReadBytes(Temp, WriteBytes(Temp, STRQFile), "edited.stq");

                Assert.Equal(3, Result.Entries);
                Assert.Equal("vo_new", Result.STRQEntries[2].Name);
                Assert.Equal(@"sound\bgm\voice\", Result.STRQEntries[2].Path);
                Assert.Equal(5000, Result.STRQEntries[2].FileSize);
                Assert.Equal(-1, Result.STRQEntries[2].LoopStart);
                Assert.Equal(4, Result.Requests.Count);
                Assert.Equal(3, Result.Requests[3].RequestNumber);
                Assert.Equal(2, Result.Requests[3].SoundIndex);
                Assert.Equal((int)STRQCommand.Play, Result.Requests[3].Command);
                Assert.Equal(51, Result.Requests[3].Volume);
                Assert.Equal(SpeakerData, Result.SpeakerData);

                Assert.Equal(0, STRQHelper.RemoveRequests(Result, new[] { Result.Requests[3] }));
                Assert.Equal(0, STRQHelper.RemoveEntries(Result, new[] { Result.STRQEntries[2] }));
                Assert.Equal(Original, WriteBytes(Temp, Result));
            }
        }

        [Fact]
        public void RE5Requests_RemovingSoundSilencesAndReindexes()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                STRQ STRQFile = ReadBytes(Temp, BuildRE5Requests(new byte[0], 0, 1, 0));

                Assert.Equal(2, STRQHelper.RemoveEntries(STRQFile, new[] { STRQFile.STRQEntries[0] }));

                STRQ Result = ReadBytes(Temp, WriteBytes(Temp, STRQFile), "edited.stq");

                Assert.Equal("vo_b02", Result.STRQEntries.Single().Name);
                Assert.Equal(new[] { -1, 0, -1 }, Result.Requests.Select(x => x.SoundIndex));
                Assert.Equal(new[] { 0, 1, 0 }, Result.Requests.Select(x => x.Command));
            }
        }

        [Fact]
        public void RE5Requests_RemovingFromTheMiddleKeepsPositions()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                STRQ STRQFile = ReadBytes(Temp, BuildRE5Requests(new byte[0], 0, 1, 0, 1));

                Assert.Equal(1, STRQHelper.RemoveRequests(STRQFile, new[] { STRQFile.Requests[1], STRQFile.Requests[3] }));
                Assert.Equal(new[] { 0, 1, 2 }, STRQFile.Requests.Select(x => (int)x.RequestNumber));
                Assert.True(STRQFile.Requests[1].IsSilent);
                Assert.Equal(-1, STRQFile.Requests[1].SoundIndex);
            }
        }

        [Fact]
        public void AddEntry_RejectsDuplicates()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                STRQ STRQFile = ReadBytes(Temp, BuildRE5Requests(new byte[0], 0, 1));

                Assert.Null(STRQHelper.AddEntry(STRQFile, @"sound\bgm\", "BGM_A01", NewSound));
                Assert.Equal(2, STRQFile.STRQEntries.Count);
            }
        }

        [Fact]
        public void Requests_AreOnlyReadFromRE5()
        {
            using (TempDirectory Temp = new TempDirectory())
                Assert.Null(ReadBytes(Temp, BuildSTRQ("STRQ", (int)STRQVersion.RE6, 0x3C, false, false, new byte[164], SampleEntries())).Requests);
        }

        [Theory]
        [InlineData(@"C:\game\nativePC_MT\sound\bgm\vo\a.sngw", @"sound\bgm\vo\")]
        [InlineData(@"C:\sound\mod\Sound\bgm\a.sngw", @"Sound\bgm\")]
        [InlineData(@"C:\music\a.sngw", null)]
        public void GetGamePath_StartsAtTheLastSoundFolder(string FilePath, string Expected)
        {
            Assert.Equal(Expected, STRQHelper.GetGamePath(FilePath));
        }

        [Fact]
        public void ValidadeSTRQFile_RejectsMegaMan11()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                string FilePath = Temp.File("mm11.stq");
                File.WriteAllBytes(FilePath, BuildSTRQ("STRQ", (int)STRQVersion.MM11, 0x38, true, false, new byte[0], SampleEntries()));

                Assert.False(STRQHelper.ValidadeSTRQFile(FilePath, out string Error));
                Assert.Contains("Unsupported file version", Error);
                Assert.Throws<MTFFormatException>(() => STRQHelper.ReadSTRQ(FilePath));
            }
        }
    }

    public class UtilityTests
    {
        [Theory]
        [InlineData("1.0.0.10", "1.0.0.11", true)]
        [InlineData("1.0.0.10", "1.1.0.0", true)]
        [InlineData("1.0.0.10", "1.0.0.9", false)]
        [InlineData("1.0.0.10", "1.0.0.10", false)]
        [InlineData("1.0.0.10", " 1.0.0.11\r\n", true)]
        [InlineData("1.0.0.10", "garbage", false)]
        public void IsNewerVersion_ComparesSemantically(string Current, string Latest, bool Expected)
        {
            Assert.Equal(Expected, Utility.IsNewerVersion(Version.Parse(Current), Latest));
        }

        [Fact]
        public void StringHelper_NormalizesPathsAndNames()
        {
            Assert.Equal(@"sound\bgm\", StringHelper.ValidatePath("/sound/bgm"));
            Assert.Equal(@"sound\bgm\", StringHelper.ValidatePath(@"\sound\ bgm\"));
            Assert.Equal("s503_s22-5", StringHelper.ValidateName("s503_s22-5"));
            Assert.Equal("bgm-a01", StringHelper.ValidateName("bgm-a 01"));
            Assert.Equal("msica", StringHelper.ValidateName("música"));
            Assert.Equal("bgma", StringHelper.ValidateName("bgm:a?"));
            Assert.Equal(@"sound\bgm\", StringHelper.ValidatePath(@"sound\bégm"));
        }

        [Fact]
        public void StringHelper_HandlesEmptyValues()
        {
            Assert.Equal("", StringHelper.ValidatePath(""));
            Assert.Equal("", StringHelper.ValidatePath(null));
            Assert.Equal("", StringHelper.ValidatePath(@"\"));
            Assert.Equal("", StringHelper.ValidateName(null));
        }
    }
}
