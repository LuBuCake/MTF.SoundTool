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
    public class WAVETests
    {
        private static WAVE ReadRaw(TempDirectory Temp, byte[] Data)
        {
            string FilePath = Temp.File("input.wav");
            File.WriteAllBytes(FilePath, Data);

            return WAVEHelper.ReadWAVE(FilePath);
        }

        [Fact]
        public void ReadWAVE_SkipsJunkAndListChunks()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(4000, 1, 22050);
                WAVE WAVEFile = ReadRaw(Temp, TestAudio.BuildRawWAVE(Samples, 1, 22050, JunkBeforeFmt: true, ListBeforeData: true));

                Assert.Equal(22050u, WAVEFile.SampleRate);
                Assert.Equal(1, WAVEFile.NumChannels);
                Assert.Equal(Samples, WAVEFile.Subchunk2Data);
            }
        }

        [Fact]
        public void ReadWAVE_AcceptsLongFmtChunk()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(1000, 1, 44100);
                WAVE WAVEFile = ReadRaw(Temp, TestAudio.BuildRawWAVE(Samples, 1, 44100, FmtSize: 18));

                Assert.Equal(Samples, WAVEFile.Subchunk2Data);
                Assert.Equal(16u, WAVEFile.Subchunk1Size);
            }
        }

        [Fact]
        public void ReadWAVE_AcceptsExtensiblePCM()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(1000, 2, 48000);
                WAVE WAVEFile = ReadRaw(Temp, TestAudio.BuildRawWAVE(Samples, 2, 48000, FmtSize: 40, AudioFormat: WAVEHelper.WAVEFormatExtensible));

                Assert.Equal(2, WAVEFile.NumChannels);
                Assert.Equal(WAVEHelper.WAVEFormatPCM, WAVEFile.AudioFormat);
                Assert.Equal(Samples, WAVEFile.Subchunk2Data);
            }
        }

        [Fact]
        public void ReadWAVE_TruncatesOversizedDataChunk()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(500, 1, 48000);
                WAVE WAVEFile = ReadRaw(Temp, TestAudio.BuildRawWAVE(Samples, 1, 48000, DataSizeOverride: 0xFFFFFFF0));

                Assert.Equal(Samples, WAVEFile.Subchunk2Data);
                Assert.Equal(1000u, WAVEFile.Subchunk2Size);
            }
        }

        private static void AssertRejected(byte[] Data)
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                string FilePath = Temp.File("invalid.wav");
                File.WriteAllBytes(FilePath, Data);

                Assert.False(WAVEHelper.ValidadeWAVEFile(FilePath, out string Error));
                Assert.Contains("invalid.wav", Error);
                Assert.Throws<MTFFormatException>(() => WAVEHelper.ReadWAVE(FilePath));
            }
        }

        [Fact]
        public void ReadWAVE_Converts8BitTo16Bit()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(100, 1, 22050);
                WAVE WAVEFile = ReadRaw(Temp, TestAudio.BuildRawWAVE(Samples, 1, 22050, BitsPerSample: 8));

                Assert.Equal(16, WAVEFile.BitsPerSample);
                Assert.Equal(Samples.Length, WAVEFile.Subchunk2Data.Length);
                Assert.All(Enumerable.Range(0, Samples.Length), i => Assert.InRange(WAVEFile.Subchunk2Data[i] - Samples[i], -256, 256));
            }
        }

        [Theory]
        [InlineData(24, (ushort)1, 16, (ushort)1)]
        [InlineData(32, (ushort)1, 16, (ushort)1)]
        [InlineData(32, (ushort)3, 16, (ushort)1)]
        [InlineData(64, (ushort)3, 16, (ushort)1)]
        [InlineData(32, WAVEHelper.WAVEFormatExtensible, 40, (ushort)3)]
        [InlineData(24, WAVEHelper.WAVEFormatExtensible, 40, (ushort)1)]
        public void ReadWAVE_ConvertsToPCM16(int BitsPerSample, ushort AudioFormat, int FmtSize, ushort SubFormat)
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(200, 2, 44100);
                WAVE WAVEFile = ReadRaw(Temp, TestAudio.BuildRawWAVE(Samples, 2, 44100, BitsPerSample, FmtSize, AudioFormat, SubFormat));

                Assert.Equal(16, WAVEFile.BitsPerSample);
                Assert.Equal(4, WAVEFile.BlockAlign);
                Assert.Equal((uint)Samples.Length * 2, WAVEFile.Subchunk2Size);
                Assert.All(Enumerable.Range(0, Samples.Length), i => Assert.InRange(WAVEFile.Subchunk2Data[i] - Samples[i], -1, 1));
            }
        }

        [Fact]
        public void ValidadeWAVEFile_RejectsADPCM()
        {
            AssertRejected(TestAudio.BuildRawWAVE(TestAudio.Sine(100, 1, 48000), 1, 48000, AudioFormat: 2));
        }

        [Fact]
        public void ValidadeWAVEFile_Rejects12Bit()
        {
            AssertRejected(TestAudio.BuildRawWAVE(TestAudio.Sine(100, 1, 48000), 1, 48000, BitsPerSample: 12));
        }

        [Fact]
        public void ConvertFormat_ResamplesWithoutDistortion()
        {
            WAVE Source = TestAudio.CreateWAVE(TestAudio.Sine(44100, 1, 44100, 1000), 1, 44100);
            WAVE Result = WAVEHelper.ConvertFormat(Source, 48000);
            short[] Expected = TestAudio.Sine(48000, 1, 48000, 1000);

            Assert.Equal(48000u, Result.SampleRate);
            Assert.Equal(48000, Result.Subchunk2Data.Length);
            Assert.Equal(96000u, Result.Subchunk2Size);
            Assert.True(TestAudio.SignalToNoise(Expected.Skip(100).Take(47800).ToArray(), Result.Subchunk2Data.Skip(100).Take(47800).ToArray()) > 60);
        }

        [Fact]
        public void ConvertFormat_FiltersFrequenciesAboveTargetNyquist()
        {
            WAVE Source = TestAudio.CreateWAVE(TestAudio.Sine(48000, 1, 48000, 15000), 1, 48000);
            WAVE Result = WAVEHelper.ConvertFormat(Source, 22050);

            Assert.Equal(22050, Result.Subchunk2Data.Length);
            Assert.True(Result.Subchunk2Data.Skip(100).Take(21850).Max(x => Math.Abs((int)x)) < 50);
        }

        [Fact]
        public void ConvertFormat_ConvertsChannels()
        {
            WAVE Stereo = TestAudio.CreateWAVE(new short[] { 100, 300, -200, 0, 32767, 32767 }, 2, 48000);
            WAVE Mono = WAVEHelper.ConvertFormat(Stereo, 0, 1);

            Assert.Equal(1, Mono.NumChannels);
            Assert.Equal(2, Mono.BlockAlign);
            Assert.Equal(new short[] { 200, -100, 32767 }, Mono.Subchunk2Data);

            WAVE Back = WAVEHelper.ConvertFormat(Mono, 0, 2);

            Assert.Equal(2, Back.NumChannels);
            Assert.Equal(new short[] { 200, 200, -100, -100, 32767, 32767 }, Back.Subchunk2Data);
            Assert.Same(Back, WAVEHelper.ConvertFormat(Back, 48000, 2));
        }

        [Fact]
        public void ConvertSamplePosition_ScalesLoopPoints()
        {
            Assert.Equal(48000, WAVEHelper.ConvertSamplePosition(44100, 44100, 48000));
            Assert.Equal(-1, WAVEHelper.ConvertSamplePosition(-1, 44100, 48000));
            Assert.Equal(1234, WAVEHelper.ConvertSamplePosition(1234, 48000, 48000));
        }

        [Fact]
        public void ValidadeWAVEFile_RejectsMissingDataChunk()
        {
            AssertRejected(TestAudio.BuildRawWAVE(TestAudio.Sine(100, 1, 48000), 1, 48000, ListBeforeData: true, WriteData: false));
        }

        [Fact]
        public void WriteWAVE_MemoryStreamMatchesFile()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                WAVE WAVEFile = TestAudio.CreateWAVE(TestAudio.Sine(800, 1, 44100), 1, 44100);
                string FilePath = Temp.File("file.wav");

                WAVEHelper.WriteWAVE(FilePath, WAVEFile);

                using (MemoryStream MS = WAVEHelper.WriteWAVE(WAVEFile))
                {
                    Assert.Equal(0, MS.Position);
                    Assert.Equal(File.ReadAllBytes(FilePath), MS.ToArray());
                }
            }
        }

        [Fact]
        public void WriteWAVE_RoundTripKeepsSamples()
        {
            using (TempDirectory Temp = new TempDirectory())
            {
                short[] Samples = TestAudio.Sine(3000, 2, 32000);
                string FilePath = Temp.File("roundtrip.wav");

                WAVEHelper.WriteWAVE(FilePath, TestAudio.CreateWAVE(Samples, 2, 32000));
                WAVE WAVEFile = WAVEHelper.ReadWAVE(FilePath);

                Assert.Equal(44 + Samples.Length * 2, new FileInfo(FilePath).Length);
                Assert.Equal(32000u, WAVEFile.SampleRate);
                Assert.Equal(Samples, WAVEFile.Subchunk2Data);
            }
        }
    }
}
