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
    public class FWSETests
    {
        [Fact]
        public void ConvertRoundTrip_KeepsSampleRateAndSignal()
        {
            short[] Samples = TestAudio.Sine(4000, 1, 22050);
            FWSE FWSEFile = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(Samples, 1, 22050));
            WAVE Decoded = FWSEHelper.ConvertToWAVE(FWSEFile);

            Assert.Equal(22050, FWSEFile.SampleRate);
            Assert.Equal(22050u, Decoded.SampleRate);
            Assert.Equal(Samples.Length, FWSEFile.Samples);
            Assert.Equal(Samples.Length, Decoded.Subchunk2Data.Length);
            Assert.True(TestAudio.SignalToNoise(Samples, Decoded.Subchunk2Data) > 22, $"SNR {TestAudio.SignalToNoise(Samples, Decoded.Subchunk2Data):F1} dB");
        }

        [Fact]
        public void WriteRead_IsByteIdentical()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                FWSE FWSEFile = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(2000, 1, 48000), 1, 48000), 7);
                string First = Temp.File("first.fwse");
                string Second = Temp.File("second.fwse");

                FWSEHelper.WriteFWSE(First, FWSEFile);
                FWSE ReadFile = FWSEHelper.ReadFWSE(First, 7);
                FWSEHelper.WriteFWSE(Second, ReadFile);

                Assert.Equal(1024 + 1000, new FileInfo(First).Length);
                Assert.Equal(File.ReadAllBytes(First), File.ReadAllBytes(Second));
                Assert.Equal("7.fwse", ReadFile.ExpectedFileName);
            }
        }

        [Fact]
        public void ConvertToWAVE_TrimsPaddingNibbleOnOddSampleCount()
        {
            FWSE FWSEFile = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(1000, 1, 48000), 1, 48000));
            FWSEFile.Samples = 999;

            WAVE WAVEFile = FWSEHelper.ConvertToWAVE(FWSEFile);

            Assert.Equal(999, WAVEFile.Subchunk2Data.Length);
            Assert.Equal(999u * 2, WAVEFile.Subchunk2Size);
        }

        [Fact]
        public void DefaultInfoData_HasNoLoop()
        {
            byte[] InfoData = FWSEHelper.GetDefaultInfoData();

            Assert.Equal(992, InfoData.Length);
            Assert.Equal(-1, BitConverter.ToInt32(InfoData, 0));
            Assert.Equal(-1, BitConverter.ToInt32(InfoData, 4));
        }

        private static int InfoInt(FWSE FWSEFile, int Offset) => BitConverter.ToInt32(FWSEFile.InfoData, Offset);

        [Fact]
        public void ConvertToFWSE_WithoutLoop_StoresFirstSamplesState()
        {
            FWSE FWSEFile = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(4000, 1, 48000), 1, 48000));
            short[] Decoded = FWSEHelper.ConvertToWAVE(FWSEFile).Subchunk2Data;

            Assert.Equal(992, FWSEFile.InfoData.Length);
            Assert.False(FWSEHelper.HasLoop(FWSEFile));
            Assert.Equal(-1, InfoInt(FWSEFile, 0x04));
            Assert.Equal(unchecked((int)0xCCCCCCCC), InfoInt(FWSEFile, 0x38));

            for (int i = 1; i < 32; i++)
                Assert.Equal(Decoded[i - 1], InfoInt(FWSEFile, 0x38 + i * 4) >> 4);

            Assert.Equal(InfoInt(FWSEFile, 0x38 + 31 * 4), InfoInt(FWSEFile, 0x08));
            Assert.InRange(InfoInt(FWSEFile, 0x20), 0, 88);
            Assert.Equal(FWSEHelper.GetDefaultInfoData().Skip(0xB8).ToArray(), FWSEFile.InfoData.Skip(0xB8).ToArray());
        }

        [Fact]
        public void ConvertToFWSE_WithLoop_StoresCrossfadeIntoLoopStart()
        {
            const int LoopStart = 1000;
            const int LoopEnd = 3000;

            FWSE FWSEFile = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(4000, 1, 48000, 300), 1, 48000), 3, LoopStart, LoopEnd);
            short[] Decoded = FWSEHelper.ConvertToWAVE(FWSEFile).Subchunk2Data;

            Assert.True(FWSEHelper.HasLoop(FWSEFile));
            Assert.Equal(LoopStart, FWSEHelper.GetLoopStart(FWSEFile));
            Assert.Equal(LoopEnd, FWSEHelper.GetLoopEnd(FWSEFile));
            Assert.Equal(Decoded[LoopEnd], InfoInt(FWSEFile, 0x38) >> 4);
            Assert.Equal(Decoded[LoopStart + 31], InfoInt(FWSEFile, 0x08) >> 4);

            for (int i = 0; i < 32; i++)
            {
                int Crossfade = InfoInt(FWSEFile, 0x38 + i * 4) >> 4;
                Assert.InRange(Crossfade, Math.Min(Decoded[LoopEnd + i], Decoded[LoopStart + i]) - 1, Math.Max(Decoded[LoopEnd + i], Decoded[LoopStart + i]) + 1);
            }
        }

        [Fact]
        public void ConvertToFWSE_FromReplacedFile_KeepsIndexAndLoop()
        {
            FWSE Original = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(8000, 1, 48000), 1, 48000), 5, 2000, 7000);
            FWSE Replacement = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(9000, 1, 48000, 880), 1, 48000), Original);

            Assert.Equal(5, Replacement.Index);
            Assert.Equal(2000, FWSEHelper.GetLoopStart(Replacement));
            Assert.Equal(7000, FWSEHelper.GetLoopEnd(Replacement));
            Assert.Equal(FWSEHelper.CreateInfoData(Replacement.SoundData, 2000, 7000), Replacement.InfoData);
        }

        [Fact]
        public void ConvertToFWSE_FromReplacedFile_ClampsLoopToNewLength()
        {
            FWSE Original = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(8000, 1, 48000), 1, 48000), 0, 2000, 7000);

            FWSE Shorter = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(5000, 1, 48000), 1, 48000), Original);
            Assert.Equal(2000, FWSEHelper.GetLoopStart(Shorter));
            Assert.Equal(5000 - 33, FWSEHelper.GetLoopEnd(Shorter));

            FWSE TooShort = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(1500, 1, 48000), 1, 48000), Original);
            Assert.False(FWSEHelper.HasLoop(TooShort));
            Assert.Equal(-1, FWSEHelper.GetLoopEnd(TooShort));
        }

        [Fact]
        public void CreateInfoData_HandlesSoundsShorterThanTheCrossfade()
        {
            FWSE FWSEFile = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(10, 1, 48000), 1, 48000), 0, 0, 5);

            Assert.False(FWSEHelper.HasLoop(FWSEFile));
            Assert.Equal(992, FWSEFile.InfoData.Length);
        }

        [Fact]
        public void ValidadeFWSEFile_RejectsWrongHeaderSize()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                FWSE FWSEFile = FWSEHelper.ConvertToFWSE(TestAudio.CreateWAVE(TestAudio.Sine(200, 1, 48000), 1, 48000));
                string FilePath = Temp.File("bad.fwse");
                FWSEHelper.WriteFWSE(FilePath, FWSEFile);

                byte[] Data = File.ReadAllBytes(FilePath);
                BitConverter.GetBytes(512).CopyTo(Data, 0x0C);
                File.WriteAllBytes(FilePath, Data);

                Assert.False(FWSEHelper.ValidadeFWSEFile(FilePath, out string Error));
                Assert.Contains("bad.fwse", Error);
                Assert.Throws<MTFFormatException>(() => FWSEHelper.ReadFWSE(FilePath));
            }
        }
    }

    public class XSEWTests
    {
        [Fact]
        public void ConvertRoundTrip_KeepsSampleRateAndSignal()
        {
            short[] Samples = TestAudio.Sine(4000, 1, 22050);
            XSEW XSEWFile = XSEWHelper.ConvertToXSEW(TestAudio.CreateWAVE(Samples, 1, 22050));
            WAVE Decoded = XSEWHelper.ConvertToWAVE(XSEWFile);

            Assert.Equal(22050u, XSEWFile.SampleRate);
            Assert.Equal(22050u, Decoded.SampleRate);
            Assert.Equal(0, XSEWFile.Samples % 128);
            Assert.True(XSEWFile.Samples >= Samples.Length);
            Assert.True(TestAudio.SignalToNoise(Samples, Decoded.Subchunk2Data.Take(Samples.Length).ToArray()) > 40, $"SNR {TestAudio.SignalToNoise(Samples, Decoded.Subchunk2Data.Take(Samples.Length).ToArray()):F1} dB");
        }

        [Fact]
        public void WriteRead_IsByteIdentical()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                XSEW XSEWFile = XSEWHelper.ConvertToXSEW(TestAudio.CreateWAVE(TestAudio.Sine(3000, 1, 44100), 1, 44100), 3);
                string First = Temp.File("first.xsew");
                string Second = Temp.File("second.xsew");

                XSEWHelper.WriteXSEW(First, XSEWFile);
                XSEW ReadFile = XSEWHelper.ReadXSEW(First, 3);
                XSEWHelper.WriteXSEW(Second, ReadFile);

                Assert.Equal(File.ReadAllBytes(First), File.ReadAllBytes(Second));
                Assert.Equal("tIME", ReadFile.Subchunk4ID);
                Assert.Equal("ver.", ReadFile.Subchunk5ID);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void WriteRead_MatchesWindowsDecoderAndKeepsLoop(int Channels)
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(5000, Channels, 48000);
                string FilePath = Temp.File("stereo.xsew");

                XSEWHelper.WriteXSEW(FilePath, XSEWHelper.ConvertToXSEW(TestAudio.CreateWAVE(Samples, Channels, 48000), 0, 1000, 4500));
                XSEW ReadFile = XSEWHelper.ReadXSEW(FilePath);
                short[] Decoded = XSEWHelper.ConvertToWAVE(ReadFile).Subchunk2Data;

                Assert.Equal(Channels, ReadFile.NumChannels);
                Assert.Equal(70 * Channels, ReadFile.BlockAlign);
                Assert.Equal(1000000000u / 48000, ReadFile.Subchunk3Samples);
                Assert.Equal(1000, XSEWHelper.GetLoopStart(ReadFile));
                Assert.Equal(4500, XSEWHelper.GetLoopEnd(ReadFile));
                Assert.Equal(Decoded, WindowsADPCMDecoder.Decode(FilePath));

                for (int c = 0; c < Channels; c++)
                {
                    double SignalToNoise = TestAudio.SignalToNoise(TestAudio.Channel(Samples, Channels, c), TestAudio.Channel(Decoded.Take(Samples.Length).ToArray(), Channels, c));
                    Assert.True(SignalToNoise > 40, $"Channel {c} SNR {SignalToNoise:F1} dB");
                }
            }
        }

        [Fact]
        public void ConvertToXSEW_ClampsOrDropsInvalidLoops()
        {
            WAVE WAVEFile = TestAudio.CreateWAVE(TestAudio.Sine(1000, 2, 32000), 2, 32000);

            XSEW Clamped = XSEWHelper.ConvertToXSEW(WAVEFile, 0, 200, 99999);
            XSEW Reversed = XSEWHelper.ConvertToXSEW(WAVEFile, 0, 800, 100);
            XSEW Unset = XSEWHelper.ConvertToXSEW(WAVEFile);

            Assert.Equal(200, XSEWHelper.GetLoopStart(Clamped));
            Assert.Equal(999, XSEWHelper.GetLoopEnd(Clamped));
            Assert.False(XSEWHelper.HasLoop(Reversed));
            Assert.False(XSEWHelper.HasLoop(Unset));
            Assert.Equal(1u, Unset.Subchunk3Param7);
        }

        [Fact]
        public void WrittenXSEW_IsNotMistakenForWAVE()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                string XSEWPath = Temp.File("sound.xsew");
                string WAVEPath = Temp.File("sound.wav");
                WAVE WAVEFile = TestAudio.CreateWAVE(TestAudio.Sine(1000, 1, 48000), 1, 48000);

                XSEWHelper.WriteXSEW(XSEWPath, XSEWHelper.ConvertToXSEW(WAVEFile));
                WAVEHelper.WriteWAVE(WAVEPath, WAVEFile);

                Assert.True(XSEWHelper.ValidadeXSEWFile(XSEWPath));
                Assert.False(WAVEHelper.ValidadeWAVEFile(XSEWPath));
                Assert.True(WAVEHelper.ValidadeWAVEFile(WAVEPath));
                Assert.False(XSEWHelper.ValidadeXSEWFile(WAVEPath));
            }
        }
    }

    public class MCATests
    {
        [Theory]
        [InlineData(1, 32000)]
        [InlineData(2, 32000)]
        [InlineData(2, 44100)]
        [InlineData(1, 44100)]
        [InlineData(2, 48000)]
        [InlineData(2, 22050)]
        public void ConvertRoundTrip_KeepsChannelsSampleRateAndSignal(int Channels, int SampleRate)
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(5000, Channels, SampleRate);
                string FilePath = Temp.File("sound.mca");

                MCA3DSHelper.WriteMCA(FilePath, MCA3DSHelper.ConvertToMCA(TestAudio.CreateWAVE(Samples, Channels, SampleRate)));
                MCA3DS MCAFile = MCA3DSHelper.ReadMCA(FilePath);
                WAVE Decoded = MCA3DSHelper.ConvertToWAVE(MCAFile);

                Assert.Equal(Channels, MCAFile.NumChannels);
                Assert.Equal(SampleRate, MCAFile.SampleRate);
                Assert.Equal(5000, MCAFile.Samples);
                Assert.Equal(Channels, Decoded.NumChannels);
                Assert.Equal((uint)SampleRate, Decoded.SampleRate);
                Assert.True(Decoded.Subchunk2Data.Length >= Samples.Length);

                for (int c = 0; c < Channels; c++)
                {
                    short[] Original = TestAudio.Channel(Samples, Channels, c);
                    short[] Result = TestAudio.Channel(Decoded.Subchunk2Data.Take(Samples.Length).ToArray(), Channels, c);

                    double SignalToNoise = TestAudio.SignalToNoise(Original, Result);
                    int WorstIndex = Enumerable.Range(0, Original.Length).OrderByDescending(x => Math.Abs(Original[x] - Result[x])).First();
                    Assert.True(SignalToNoise > 50, $"Channel {c} SNR {SignalToNoise:F1} dB, worst error {Math.Abs(Original[WorstIndex] - Result[WorstIndex])} at sample {WorstIndex} (frame {WorstIndex / 14}, block {WorstIndex * 8 / 14 / 0x100})");
                }
            }
        }

        [Fact]
        public void ConvertToMCA_WithV5TemplateKeepsGameDataAndBuildsHeader()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                byte[] TemplateHeader = new byte[0xA0];
                "MADP".Select(x => (byte)x).ToArray().CopyTo(TemplateHeader, 0);
                TemplateHeader[0x04] = 5;
                new byte[] { 0x12, 0x34, 0xDF, 0x07, 0x03, 0x1E, 0x14, 0x0C, 0x19, 0x00 }.CopyTo(TemplateHeader, 0x2A);

                MCA3DS Template = new MCA3DS { Version = (int)MCAVersion.V_C, NumChannels = 2, HeaderSize = 0x38 + 0x60, HeaderData = TemplateHeader };
                short[] Samples = TestAudio.Sine(3000, 1, 32728);
                string FilePath = Temp.File("bgm.mca");

                MCA3DSHelper.WriteMCA(FilePath, MCA3DSHelper.ConvertToMCA(TestAudio.CreateWAVE(Samples, 1, 32728), Template, 700, 2900));
                byte[] Data = File.ReadAllBytes(FilePath);
                MCA3DS Result = MCA3DSHelper.ReadMCA(FilePath);

                Assert.Equal((int)MCAVersion.V_C, Result.Version);
                Assert.Equal(1, Result.NumChannels);
                Assert.Equal(0x38 + 0x30, Result.HeaderSize);
                Assert.Equal(0x80, Result.StreamOffset);
                Assert.Equal(0x80, BitConverter.ToInt32(Data, 0x34));
                Assert.Equal(new byte[] { 0x12, 0x34, 0xDF, 0x07, 0x03, 0x1E, 0x14, 0x0C, 0x19, 0x00 }, Data.Skip(0x2A).Take(10).ToArray());
                Assert.Equal(0, BitConverter.ToUInt16(Data, 0x28));
                Assert.Equal(3000f / 32728, BitConverter.ToSingle(Data, 0x24));
                Assert.Equal(3000, Result.Samples);
                Assert.Equal(700, Result.LoopStart);
                Assert.Equal(2900, Result.LoopEnd);
                Assert.Equal(0, Result.StreamSize % 0x100);
                Assert.Equal(Data.Length, Result.StreamOffset + Result.StreamSize);

                short[] Decoded = MCA3DSHelper.ConvertToWAVE(Result).Subchunk2Data;
                int Context = Result.CoefOffset + 0x20;

                Assert.Equal(Result.SoundData[0], BitConverter.ToInt16(Data, Context + 2));
                Assert.Equal(Result.SoundData[700 / 14 * 8], BitConverter.ToInt16(Data, Context + 8));
                Assert.Equal(Decoded[699], BitConverter.ToInt16(Data, Context + 10));
                Assert.Equal(Decoded[698], BitConverter.ToInt16(Data, Context + 12));
                Assert.True(TestAudio.SignalToNoise(Samples, Decoded.Take(3000).ToArray()) > 50);
            }
        }

        [Fact]
        public void ConvertToMCA_WithoutTemplateWritesV3WithDurationAndLoopContext()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(2500, 2, 32728);
                string FilePath = Temp.File("loop.mca");

                MCA3DSHelper.WriteMCA(FilePath, MCA3DSHelper.ConvertToMCA(TestAudio.CreateWAVE(Samples, 2, 32728), null, 300, 2400));
                byte[] Data = File.ReadAllBytes(FilePath);
                MCA3DS Result = MCA3DSHelper.ReadMCA(FilePath);
                short[] Decoded = MCA3DSHelper.ConvertToWAVE(Result).Subchunk2Data;

                Assert.Equal((int)MCAVersion.V_A, Result.Version);
                Assert.Equal(0x28, Result.CoefOffset);
                Assert.Equal(0x28 + 0x60, Result.StreamOffset);
                Assert.Equal(2500f / 32728, BitConverter.ToSingle(Data, 0x24));
                Assert.Equal(0, Result.StreamSize % 0x200);
                Assert.Equal(300, Result.LoopStart);
                Assert.Equal(2400, Result.LoopEnd);

                for (int c = 0; c < 2; c++)
                {
                    int Context = 0x28 + c * 0x30 + 0x20;
                    byte[] ChannelFirstBlock = Result.SoundData.Skip(c * 0x100).Take(0x100).ToArray();

                    Assert.Equal(ChannelFirstBlock[0], BitConverter.ToInt16(Data, Context + 2));
                    Assert.Equal(ChannelFirstBlock[300 / 14 * 8], BitConverter.ToInt16(Data, Context + 8));
                    Assert.Equal(Decoded[299 * 2 + c], BitConverter.ToInt16(Data, Context + 10));
                    Assert.Equal(Decoded[298 * 2 + c], BitConverter.ToInt16(Data, Context + 12));
                }
            }
        }

        [Fact]
        public void ConvertToMCA_StereoAlignedStreamHasNoExtraBlock()
        {
            MCA3DS MCAFile = MCA3DSHelper.ConvertToMCA(TestAudio.CreateWAVE(TestAudio.Sine(448, 2, 32000), 2, 32000));

            Assert.Equal(0x200, MCAFile.StreamSize);
        }

        [Fact]
        public void ConvertToMCA_ClampsLoopPoints()
        {
            WAVE WAVEFile = TestAudio.CreateWAVE(TestAudio.Sine(1000, 1, 32000), 1, 32000);

            MCA3DS Reversed = MCA3DSHelper.ConvertToMCA(WAVEFile, 600, 100);
            MCA3DS OutOfRange = MCA3DSHelper.ConvertToMCA(WAVEFile, 5000, 9000);

            Assert.Equal(600, Reversed.LoopStart);
            Assert.Equal(600, Reversed.LoopEnd);
            Assert.Equal(1000, OutOfRange.LoopStart);
            Assert.Equal(1000, OutOfRange.LoopEnd);
        }

        [Theory]
        [InlineData(0x04, (byte)6)]
        [InlineData(0x08, (byte)3)]
        [InlineData(0x08, (byte)0)]
        public void ValidadeMCAFile_RejectsUnsupportedHeader(int Offset, byte Value)
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                string FilePath = Temp.File("bad.mca");
                MCA3DSHelper.WriteMCA(FilePath, MCA3DSHelper.ConvertToMCA(TestAudio.CreateWAVE(TestAudio.Sine(500, 1, 32000), 1, 32000)));

                byte[] Data = File.ReadAllBytes(FilePath);
                Data[Offset] = Value;
                File.WriteAllBytes(FilePath, Data);

                Assert.False(MCA3DSHelper.ValidadeMCAFile(FilePath, out string Error));
                Assert.Contains("bad.mca", Error);
            }
        }
    }
}
