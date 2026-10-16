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
using System.Text;
using MTF.SoundTool.Base.Helpers;
using MTF.SoundTool.Base.Types;

namespace MTF.SoundTool.Tests
{
    public sealed class TempDirectory : IDisposable
    {
        public string Path { get; }

        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MTF.SoundTool.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string File(string FileName) => System.IO.Path.Combine(Path, FileName);

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, true);
            }
            catch (Exception) { }
        }
    }

    public static class TestAudio
    {
        public static short[] Sine(int Frames, int Channels, int SampleRate, double Frequency = 440, double Amplitude = 12000)
        {
            short[] Samples = new short[Frames * Channels];

            for (int i = 0; i < Frames; i++)
                for (int c = 0; c < Channels; c++)
                    Samples[i * Channels + c] = (short)Math.Round(Amplitude * Math.Sin(2 * Math.PI * Frequency * (c + 1) * i / SampleRate));

            return Samples;
        }

        public static WAVE CreateWAVE(short[] Samples, int Channels, int SampleRate)
        {
            WAVE WAVEFile = new WAVE();

            WAVEFile.ChunkID = "RIFF";
            WAVEFile.Format = "WAVE";
            WAVEFile.Subchunk1ID = "fmt ";
            WAVEFile.Subchunk1Size = 16;
            WAVEFile.AudioFormat = 1;
            WAVEFile.NumChannels = (ushort)Channels;
            WAVEFile.SampleRate = (uint)SampleRate;
            WAVEFile.BitsPerSample = 16;
            WAVEFile.BlockAlign = (ushort)(Channels * 2);
            WAVEFile.ByteRate = WAVEFile.SampleRate * WAVEFile.BlockAlign;
            WAVEFile.Subchunk2ID = "data";
            WAVEFile.Subchunk2Size = (uint)(Samples.Length * 2);
            WAVEFile.Subchunk2Data = Samples;
            WAVEFile.ChunkSize = 4 + 8 + WAVEFile.Subchunk1Size + 8 + WAVEFile.Subchunk2Size;

            return WAVEFile;
        }

        public static byte[] BuildRawWAVE(short[] Samples, int Channels, int SampleRate, int BitsPerSample = 16, int FmtSize = 16, ushort AudioFormat = 1, ushort SubFormat = 1, bool JunkBeforeFmt = false, bool ListBeforeData = false, bool WriteData = true, uint DataSizeOverride = 0)
        {
            using (MemoryStream MS = new MemoryStream())
            {
                using (BinaryWriter BW = new BinaryWriter(MS))
                {
                    int BlockAlign = Channels * BitsPerSample / 8;

                    BW.Write(Encoding.ASCII.GetBytes("RIFF"));
                    BW.Write(0);
                    BW.Write(Encoding.ASCII.GetBytes("WAVE"));

                    if (JunkBeforeFmt)
                    {
                        BW.Write(Encoding.ASCII.GetBytes("JUNK"));
                        BW.Write(3);
                        BW.Write(new byte[] { 1, 2, 3, 0 });
                    }

                    BW.Write(Encoding.ASCII.GetBytes("fmt "));
                    BW.Write(FmtSize);
                    BW.Write(AudioFormat);
                    BW.Write((ushort)Channels);
                    BW.Write(SampleRate);
                    BW.Write(SampleRate * BlockAlign);
                    BW.Write((ushort)BlockAlign);
                    BW.Write((ushort)BitsPerSample);

                    if (FmtSize >= 40)
                    {
                        BW.Write((ushort)22);
                        BW.Write((ushort)BitsPerSample);
                        BW.Write(0);
                        BW.Write(SubFormat);
                        BW.Write(new byte[14]);
                        BW.Write(new byte[FmtSize - 40]);
                    }
                    else if (FmtSize > 16)
                        BW.Write(new byte[FmtSize - 16]);

                    if (ListBeforeData)
                    {
                        BW.Write(Encoding.ASCII.GetBytes("LIST"));
                        BW.Write(12);
                        BW.Write(Encoding.ASCII.GetBytes("INFOISFT"));
                        BW.Write(0);
                    }

                    if (WriteData)
                    {
                        BW.Write(Encoding.ASCII.GetBytes("data"));
                        BW.Write(DataSizeOverride > 0 ? DataSizeOverride : (uint)(Samples.Length * BitsPerSample / 8));

                        bool IsFloat = AudioFormat == 3 || AudioFormat == WAVEHelper.WAVEFormatExtensible && SubFormat == 3;

                        foreach (short Sample in Samples)
                        {
                            if (IsFloat && BitsPerSample == 32)
                                BW.Write(Sample / 32767f);
                            else if (IsFloat && BitsPerSample == 64)
                                BW.Write(Sample / 32767.0);
                            else if (BitsPerSample == 8)
                                BW.Write((byte)(128 + Sample / 256));
                            else if (BitsPerSample == 24)
                                BW.Write(new byte[] { 0x80, (byte)Sample, (byte)(Sample >> 8) });
                            else if (BitsPerSample == 32)
                                BW.Write(Sample << 16);
                            else
                                BW.Write(Sample);
                        }
                    }

                    BW.Flush();

                    byte[] Result = MS.ToArray();
                    BitConverter.GetBytes(Result.Length - 8).CopyTo(Result, 4);

                    return Result;
                }
            }
        }

        public static double SignalToNoise(short[] Original, short[] Decoded)
        {
            double Signal = 0;
            double Noise = 0;

            for (int i = 0; i < Original.Length; i++)
            {
                double Difference = Original[i] - Decoded[i];
                Signal += (double)Original[i] * Original[i];
                Noise += Difference * Difference;
            }

            return Noise == 0 ? double.PositiveInfinity : 10 * Math.Log10(Signal / Noise);
        }

        public static short[] Channel(short[] Samples, int Channels, int ChannelIndex)
        {
            short[] Result = new short[Samples.Length / Channels];

            for (int i = 0; i < Result.Length; i++)
                Result[i] = Samples[i * Channels + ChannelIndex];

            return Result;
        }
    }
}
