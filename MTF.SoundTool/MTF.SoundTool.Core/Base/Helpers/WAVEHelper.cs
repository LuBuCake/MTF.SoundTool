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

using MTF.SoundTool.Base.Types;
using System;
using System.IO;
using System.Text;

namespace MTF.SoundTool.Base.Helpers
{
    public static class WAVEHelper
    {
        public const ushort WAVEFormatPCM = 1;
        public const ushort WAVEFormatFloat = 3;
        public const ushort WAVEFormatExtensible = 0xFFFE;

        private static long SeekChunk(BinaryReader BR, string ChunkID)
        {
            BR.BaseStream.Position = 12;

            while (BR.BaseStream.Position + 8 <= BR.BaseStream.Length)
            {
                string CurrentChunkID = "";
                for (int i = 0; i < 4; i++)
                    CurrentChunkID += (char)BR.ReadByte();

                uint CurrentChunkSize = BR.ReadUInt32();

                if (CurrentChunkID == ChunkID)
                    return CurrentChunkSize;

                BR.BaseStream.Position += CurrentChunkSize + CurrentChunkSize % 2;
            }

            return -1;
        }

        private static ushort GetSampleFormat(BinaryReader BR, long Subchunk1Size, ushort AudioFormat)
        {
            if (AudioFormat != WAVEFormatExtensible)
                return AudioFormat;

            if (Subchunk1Size < 40)
                return 0;

            BR.BaseStream.Position += 8;

            return BR.ReadUInt16();
        }

        private static bool IsSupportedSampleFormat(ushort SampleFormat, ushort BitsPerSample)
        {
            if (SampleFormat == WAVEFormatPCM)
                return BitsPerSample == 8 || BitsPerSample == 16 || BitsPerSample == 24 || BitsPerSample == 32;

            if (SampleFormat == WAVEFormatFloat)
                return BitsPerSample == 32 || BitsPerSample == 64;

            return false;
        }

        private static short ClampSample(double Sample)
        {
            return (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(Sample)));
        }

        private static short[] ConvertToPCM16(byte[] Data, ushort SampleFormat, ushort BitsPerSample)
        {
            int BytesPerSample = BitsPerSample / 8;
            short[] Samples = new short[Data.Length / BytesPerSample];

            for (int i = 0; i < Samples.Length; i++)
            {
                int Offset = i * BytesPerSample;

                if (SampleFormat == WAVEFormatFloat)
                {
                    double Value = BitsPerSample == 32 ? BitConverter.ToSingle(Data, Offset) : BitConverter.ToDouble(Data, Offset);
                    Samples[i] = ClampSample(Value * short.MaxValue);
                    continue;
                }

                switch (BitsPerSample)
                {
                    case 8:
                        Samples[i] = (short)((Data[Offset] - 128) << 8);
                        break;
                    case 16:
                        Samples[i] = BitConverter.ToInt16(Data, Offset);
                        break;
                    case 24:
                        Samples[i] = ClampSample((Data[Offset] << 8 | Data[Offset + 1] << 16 | Data[Offset + 2] << 24) / 65536.0);
                        break;
                    case 32:
                        Samples[i] = ClampSample(BitConverter.ToInt32(Data, Offset) / 65536.0);
                        break;
                }
            }

            return Samples;
        }

        public static bool ValidadeWAVEFile(string FilePath) => ValidadeWAVEFile(FilePath, out _);

        public static bool ValidadeWAVEFile(string FilePath, out string Error)
        {
            string FileName = Path.GetFileName(FilePath);
            Error = null;

            using (FileStream FS = new FileStream(FilePath, FileMode.Open, FileAccess.Read))
            {
                using (BinaryReader BR = new BinaryReader(FS))
                {
                    if (FS.Length < 28)
                    {
                        Error = $"Error reading {FileName}: The file stream is too short to be a WAVE file.";
                        return false;
                    }

                    string ChunkID = "";
                    for (int i = 0; i < 4; i++)
                        ChunkID += (char)BR.ReadByte();

                    BR.ReadUInt32();

                    string Format = "";
                    for (int i = 0; i < 4; i++)
                        Format += (char)BR.ReadByte();

                    if (ChunkID != "RIFF" || Format != "WAVE")
                    {
                        Error = $"Error reading {FileName}: Incorrect file format, the header must start with the extension string.";
                        return false;
                    }

                    long Subchunk1Size = SeekChunk(BR, "fmt ");

                    if (Subchunk1Size < 16)
                    {
                        Error = $"Error reading {FileName}: Incorrect WAVE format, please refer to a valid PCM (8, 16, 24 or 32 bit) or IEEE float (32 or 64 bit) WAVE file.";
                        return false;
                    }

                    ushort AudioFormat = BR.ReadUInt16();
                    ushort NumChannels = BR.ReadUInt16();
                    uint SampleRate = BR.ReadUInt32();
                    uint ByteRate = BR.ReadUInt32();
                    ushort BlockAlign = BR.ReadUInt16();
                    ushort BitsPerSample = BR.ReadUInt16();

                    if (!IsSupportedSampleFormat(GetSampleFormat(BR, Subchunk1Size, AudioFormat), BitsPerSample) || NumChannels < 1 || SampleRate == 0)
                    {
                        Error = $"Error reading {FileName}: Incorrect WAVE format, please refer to a valid PCM (8, 16, 24 or 32 bit) or IEEE float (32 or 64 bit) WAVE file.";
                        return false;
                    }

                    if (SeekChunk(BR, "data") < 0)
                    {
                        Error = $"Error reading {FileName}: The WAVE file doesn't have a data chunk.";
                        return false;
                    }

                    /*
                    if (NumChannels != 1)
                    {
                        Error = $"Error reading {FileName}: Incorrect WAVE channel count, only mono WAVE files are supported.";
                        return false;
                    }
                    */

                    /*
                    if (SampleRate != 48000)
                    {
                        Error = $"Error reading {FileName}: Incorrect WAVE sample rate, only WAVE files with a sample rate of 48000(Hz) are supported.";
                        return false;
                    }
                    */

                    return true;
                }
            }
        }

        public static WAVE ReadWAVE(string FilePath)
        {
            string FileName = Path.GetFileName(FilePath);

            if (!ValidadeWAVEFile(FilePath, out string Error))
                throw new MTFFormatException(Error);

            try
            {
                using (FileStream FS = new FileStream(FilePath, FileMode.Open, FileAccess.Read))
                {
                    using (BinaryReader BR = new BinaryReader(FS))
                    {
                        WAVE WAVEFile = new WAVE();

                        WAVEFile.ChunkID = "RIFF";
                        WAVEFile.Format = "WAVE";

                        long Subchunk1Size = SeekChunk(BR, "fmt ");

                        WAVEFile.Subchunk1ID = "fmt ";
                        WAVEFile.Subchunk1Size = 16;
                        WAVEFile.AudioFormat = WAVEFormatPCM;
                        ushort AudioFormat = BR.ReadUInt16();
                        WAVEFile.NumChannels = BR.ReadUInt16();
                        WAVEFile.SampleRate = BR.ReadUInt32();
                        BR.ReadUInt32();
                        BR.ReadUInt16();
                        ushort SourceBitsPerSample = BR.ReadUInt16();
                        ushort SampleFormat = GetSampleFormat(BR, Subchunk1Size, AudioFormat);

                        WAVEFile.BitsPerSample = 16;
                        WAVEFile.BlockAlign = (ushort)(WAVEFile.NumChannels * WAVEFile.BitsPerSample / 8);
                        WAVEFile.ByteRate = WAVEFile.SampleRate * WAVEFile.BlockAlign;

                        int SourceBlockAlign = WAVEFile.NumChannels * SourceBitsPerSample / 8;
                        long DataSize = SeekChunk(BR, "data");
                        long AvailableSize = Math.Min(DataSize, FS.Length - FS.Position);

                        WAVEFile.Subchunk2ID = "data";
                        WAVEFile.Subchunk2Data = ConvertToPCM16(BR.ReadBytes((int)(AvailableSize - AvailableSize % SourceBlockAlign)), SampleFormat, SourceBitsPerSample);
                        WAVEFile.Subchunk2Size = (uint)WAVEFile.Subchunk2Data.Length * 2;
                        WAVEFile.ChunkSize = 4 + 8 + WAVEFile.Subchunk1Size + 8 + WAVEFile.Subchunk2Size;

                        return WAVEFile;
                    }
                }
            }
            catch (Exception Ex)
            {
                throw new MTFCorruptedFileException($"Error reading {FileName}: File seems to be corrupted, please refer to a valid WAVE file when using this tool.", Ex);
            }
        }

        public static void WriteWAVE(string FilePath, WAVE WAVEFile)
        {
            using (FileStream FS = new FileStream(FilePath, FileMode.Create))
                WriteWAVE(FS, WAVEFile);
        }

        public static MemoryStream WriteWAVE(WAVE WAVEFile)
        {
            MemoryStream MS = new MemoryStream();
            WriteWAVE(MS, WAVEFile);
            MS.Position = 0;

            return MS;
        }

        public static void WriteWAVE(Stream Output, WAVE WAVEFile)
        {
            using (BinaryWriter BW = new BinaryWriter(Output, Encoding.UTF8, true))
            {
                BW.Write(WAVEFile.ChunkID.ToCharArray());
                BW.Write(WAVEFile.ChunkSize);
                BW.Write(WAVEFile.Format.ToCharArray());

                BW.Write(WAVEFile.Subchunk1ID.ToCharArray());
                BW.Write(WAVEFile.Subchunk1Size);
                BW.Write(WAVEFile.AudioFormat);
                BW.Write(WAVEFile.NumChannels);
                BW.Write(WAVEFile.SampleRate);
                BW.Write(WAVEFile.ByteRate);
                BW.Write(WAVEFile.BlockAlign);
                BW.Write(WAVEFile.BitsPerSample);

                BW.Write(WAVEFile.Subchunk2ID.ToCharArray());
                BW.Write(WAVEFile.Subchunk2Size);

                foreach (short Sample in WAVEFile.Subchunk2Data)
                    BW.Write(Sample);
            }
        }

        private const int ResampleZeroCrossings = 32;
        private const int ResamplePhases = 512;
        private const double ResampleKaiserBeta = 9.0;
        private const double ResampleBandwidth = 0.95;

        private static double BesselI0(double Value)
        {
            double Sum = 1.0;
            double Term = 1.0;

            for (int k = 1; k < 64; k++)
            {
                double Factor = Value / (2.0 * k);
                Term *= Factor * Factor;
                Sum += Term;

                if (Term < Sum * 1e-15)
                    break;
            }

            return Sum;
        }

        private static double[] CreateResampleTable(double Cutoff, double Width)
        {
            double[] Table = new double[(int)Math.Ceiling(Width * ResamplePhases) + 2];
            double WindowScale = BesselI0(ResampleKaiserBeta);

            for (int i = 0; i < Table.Length; i++)
            {
                double Position = (double)i / ResamplePhases;

                if (Position >= Width)
                    continue;

                double Ratio = Position / Width;
                double Window = BesselI0(ResampleKaiserBeta * Math.Sqrt(1.0 - Ratio * Ratio)) / WindowScale;
                double Phase = Math.PI * Cutoff * Position;
                double Sinc = Position == 0 ? 1.0 : Math.Sin(Phase) / Phase;

                Table[i] = Cutoff * Sinc * Window;
            }

            return Table;
        }

        private static short[][] Deinterleave(short[] Data, int Channels)
        {
            int Frames = Data.Length / Channels;
            short[][] Result = new short[Channels][];

            for (int c = 0; c < Channels; c++)
            {
                Result[c] = new short[Frames];

                for (int i = 0; i < Frames; i++)
                    Result[c][i] = Data[i * Channels + c];
            }

            return Result;
        }

        private static short[] Interleave(short[][] Data)
        {
            int Channels = Data.Length;
            int Frames = Data[0].Length;
            short[] Result = new short[Frames * Channels];

            for (int c = 0; c < Channels; c++)
                for (int i = 0; i < Frames; i++)
                    Result[i * Channels + c] = Data[c][i];

            return Result;
        }

        private static short[][] ConvertChannels(short[][] Data, int Channels)
        {
            if (Data.Length == Channels)
                return Data;

            int Frames = Data[0].Length;
            short[][] Result = new short[Channels][];

            if (Channels == 1)
            {
                Result[0] = new short[Frames];

                for (int i = 0; i < Frames; i++)
                {
                    int Sum = 0;

                    for (int c = 0; c < Data.Length; c++)
                        Sum += Data[c][i];

                    Result[0][i] = ClampSample((double)Sum / Data.Length);
                }

                return Result;
            }

            for (int c = 0; c < Channels; c++)
                Result[c] = (short[])Data[c % Data.Length].Clone();

            return Result;
        }

        private static short[][] Resample(short[][] Data, uint SourceRate, uint TargetRate)
        {
            if (SourceRate == TargetRate)
                return Data;

            int Frames = Data[0].Length;
            int TargetFrames = (int)Math.Round((double)Frames * TargetRate / SourceRate);
            double Step = (double)SourceRate / TargetRate;
            double Cutoff = Math.Min(1.0, (double)TargetRate / SourceRate) * ResampleBandwidth;
            double Width = ResampleZeroCrossings / Cutoff;
            double[] Table = CreateResampleTable(Cutoff, Width);
            double[] Weights = new double[(int)Math.Ceiling(Width) * 2 + 2];

            short[][] Result = new short[Data.Length][];

            for (int c = 0; c < Data.Length; c++)
                Result[c] = new short[TargetFrames];

            for (int i = 0; i < TargetFrames; i++)
            {
                double Position = i * Step;
                int First = (int)Math.Floor(Position - Width) + 1;
                int Last = (int)Math.Floor(Position + Width);
                int Count = Last - First + 1;

                for (int k = 0; k < Count; k++)
                {
                    double Index = Math.Abs(Position - (First + k)) * ResamplePhases;
                    int Base = (int)Index;
                    double Fraction = Index - Base;

                    Weights[k] = Base + 1 < Table.Length ? Table[Base] + (Table[Base + 1] - Table[Base]) * Fraction : 0;
                }

                for (int c = 0; c < Data.Length; c++)
                {
                    short[] Source = Data[c];
                    double Sum = 0;

                    for (int k = Math.Max(0, -First); k < Count && First + k < Frames; k++)
                        Sum += Source[First + k] * Weights[k];

                    Result[c][i] = ClampSample(Sum);
                }
            }

            return Result;
        }

        public static int ConvertSamplePosition(int Position, uint SourceRate, uint TargetRate)
        {
            if (Position < 0 || SourceRate == 0 || SourceRate == TargetRate)
                return Position;

            return (int)Math.Round((double)Position * TargetRate / SourceRate);
        }

        public static WAVE ConvertFormat(WAVE WAVEFile, uint SampleRate = 0, int Channels = 0)
        {
            uint TargetRate = SampleRate > 0 ? SampleRate : WAVEFile.SampleRate;
            int TargetChannels = Channels > 0 ? Channels : WAVEFile.NumChannels;

            if (TargetRate == WAVEFile.SampleRate && TargetChannels == WAVEFile.NumChannels)
                return WAVEFile;

            short[][] Data = Deinterleave(WAVEFile.Subchunk2Data, WAVEFile.NumChannels);

            if (TargetChannels < Data.Length)
                Data = ConvertChannels(Data, TargetChannels);

            Data = Resample(Data, WAVEFile.SampleRate, TargetRate);
            Data = ConvertChannels(Data, TargetChannels);

            WAVE Result = new WAVE();

            Result.ChunkID = "RIFF";
            Result.Format = "WAVE";

            Result.Subchunk1ID = "fmt ";
            Result.Subchunk1Size = 16;
            Result.AudioFormat = WAVEFormatPCM;
            Result.NumChannels = (ushort)TargetChannels;
            Result.SampleRate = TargetRate;
            Result.BitsPerSample = 16;
            Result.BlockAlign = (ushort)(TargetChannels * 2);
            Result.ByteRate = TargetRate * Result.BlockAlign;

            Result.Subchunk2ID = "data";
            Result.Subchunk2Data = Interleave(Data);
            Result.Subchunk2Size = (uint)Result.Subchunk2Data.Length * 2;
            Result.ChunkSize = 4 + 8 + Result.Subchunk1Size + 8 + Result.Subchunk2Size;

            return Result;
        }
    }
}
