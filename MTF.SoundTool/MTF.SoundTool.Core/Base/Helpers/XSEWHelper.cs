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
using System.Linq;

namespace MTF.SoundTool.Base.Helpers
{
    public static class XSEWHelper
    {
        public const int XSEWBlockHeaderContentCount = 4;
        public const int XSEWBlockHeaderContentByteCount = 7;
        public const int XSEWBlockAlign = 70;

        public static readonly byte[] XSEWSubchunk1ExtraParams = { 0x80, 0x00, 0x07, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x02, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0xC0, 0x00, 0x40, 0x00, 0xF0, 0x00, 0x00, 0x00, 0xCC, 0x01, 0x30, 0xFF, 0x88, 0x01, 0x18, 0xFF };

        public static readonly int[] AdaptationTable = {
            230, 230, 230, 230, 307, 409, 512, 614,
            768, 614, 512, 409, 307, 230, 230, 230
        };

        public static readonly int[] AdaptCoeff1 = { 256, 512, 0, 192, 240, 460, 392 };
        public static readonly int[] AdaptCoeff2 = { 0, -256, 0, 64, 0, -208, -232 };

        private static int[] RemapSoundData(int[] SoundData, int TargetSampleQuantity)
        {
            int[] newsounddata = new int[TargetSampleQuantity];
            SoundData.CopyTo(newsounddata, 0);

            return newsounddata;
        }

        private static void ChoosePredictor(int[] SoundData, ref int sample_index, ref int predictor, ref int delta)
        {
            const int IDELTA_COUNT = 24;

            int bestpred = 0;
            int bestdelta = 0;

            for (int bpred = 0; bpred < 7; bpred++)
            {
                int deltasum = 0;

                for (int k = sample_index; k < sample_index + IDELTA_COUNT; k++)
                    deltasum += Math.Abs(SoundData[k] - (SoundData[k - 1] * AdaptCoeff1[bpred] + SoundData[k - 2] * AdaptCoeff2[bpred] >> 8));

                deltasum /= 4 * IDELTA_COUNT;

                if (bpred == 0 || deltasum < bestdelta)
                {
                    bestpred = bpred;
                    bestdelta = deltasum;
                }

                if (deltasum != 0)
                    continue;

                bestpred = bpred;
                bestdelta = 16;
                break;
            }

            if (bestdelta < 16)
                bestdelta = 16;

            predictor = bestpred;
            delta = bestdelta;
        }

        private static int[] GenerateBlockHeader(int[] SoundData, ref int predictor, ref int delta, ref int coeff1, ref int coeff2, ref int sample1, ref int sample2, ref int sample_index)
        {
            sample2 = SoundData[sample_index]; sample_index++;
            sample1 = SoundData[sample_index]; sample_index++;

            ChoosePredictor(SoundData, ref sample_index, ref predictor, ref delta);

            coeff1 = AdaptCoeff1[predictor];
            coeff2 = AdaptCoeff2[predictor];

            int[] BlockHeader = new int[4];
            BlockHeader[0] = predictor;
            BlockHeader[1] = delta;
            BlockHeader[2] = sample1;
            BlockHeader[3] = sample2;

            return BlockHeader;
        }

        private static int[] GenerateBlockNibbles(int[] SoundData, int Count, ref int coeff1, ref int coeff2, ref int sample1, ref int sample2, ref int delta, ref int sample_index)
        {
            int[] Nibbles = new int[Count];

            for (int i = 0; i < Count; i++)
            {
                Nibbles[i] = IMA_MS_SimplifyNibble(SoundData[sample_index], ref sample1, ref sample2, ref coeff1, ref coeff2, ref delta);
                sample_index++;
            }

            return Nibbles;
        }

        private static int IMA_MS_ExpandNibble(byte nibble, int nibble_shift, ref int predictor, ref int sample1, ref int sample2, ref int coeff1, ref int coeff2, ref int delta)
        {
            int sample_nibble = nibble >> nibble_shift & 0xF;
            int signed_nibble = (sample_nibble & 8) == 8 ? sample_nibble - 16 : sample_nibble;

            predictor = ((sample1 * coeff1 + sample2 * coeff2) >> 8) + signed_nibble * delta;
            predictor = Utility.Clamp(predictor, -32768, 32767);

            sample2 = sample1;
            sample1 = predictor;

            delta = (AdaptationTable[sample_nibble] * delta) >> 8;

            if (delta < 16)
                delta = 16;

            return sample1;
        }

        private static int IMA_MS_SimplifyNibble(int sample, ref int sample1, ref int sample2, ref int coeff1, ref int coeff2, ref int delta)
        {
            int predictor = (sample1 * coeff1 + sample2 * coeff2) >> 8;
            int difference = sample - predictor;
            int bias = difference >= 0 ? delta / 2 : -delta / 2;
            int sample_nibble = Utility.Clamp((difference + bias) / delta, -8, 7);

            predictor += sample_nibble * delta;
            predictor = Utility.Clamp(predictor, -32768, 32767);

            if (sample_nibble < 0)
                sample_nibble += 16;

            sample2 = sample1;
            sample1 = predictor;

            delta = (AdaptationTable[sample_nibble] * delta) >> 8;

            if (delta < 16)
                delta = 16;

            return sample_nibble;
        }

        private static int[] DecodeXSEWBlock(int[] XSEWBlock, int Channels)
        {
            int HeaderCount = XSEWBlockHeaderContentCount * Channels;
            int[] result = new int[(XSEWBlock.Length - HeaderCount) * 2 + 2 * Channels];

            int[] predictor = new int[Channels];
            int[] delta = new int[Channels];
            int[] sample1 = new int[Channels];
            int[] sample2 = new int[Channels];
            int[] coeff1 = new int[Channels];
            int[] coeff2 = new int[Channels];

            for (int c = 0; c < Channels; c++)
            {
                predictor[c] = Utility.Clamp(XSEWBlock[c], 0, 6);
                delta[c] = XSEWBlock[Channels + c];
                sample1[c] = XSEWBlock[2 * Channels + c];
                sample2[c] = XSEWBlock[3 * Channels + c];
                coeff1[c] = AdaptCoeff1[predictor[c]];
                coeff2[c] = AdaptCoeff2[predictor[c]];

                result[c] = sample2[c];
                result[Channels + c] = sample1[c];
            }

            int result_index = 2 * Channels;

            for (int i = HeaderCount; i < XSEWBlock.Length; i++)
            {
                for (int shift = 4; shift >= 0; shift -= 4)
                {
                    int c = result_index % Channels;
                    result[result_index] = IMA_MS_ExpandNibble((byte)XSEWBlock[i], shift, ref predictor[c], ref sample1[c], ref sample2[c], ref coeff1[c], ref coeff2[c], ref delta[c]);
                    result_index++;
                }
            }

            return result;
        }

        private static short[] DecodeXSEW(XSEW XSEWFile)
        {
            int[] Result = new int[XSEWFile.Samples * XSEWFile.NumChannels];
            int ResultIndex = 0;

            for (int i = 0; i < XSEWFile.BlockCount; i++)
            {
                int[] DecodedBlock = DecodeXSEWBlock(XSEWFile.Subchunk2Data[i], XSEWFile.NumChannels);
                DecodedBlock.CopyTo(Result, ResultIndex);
                ResultIndex += DecodedBlock.Length;
            }

            return Result.Select(x => (short)x).ToArray();
        }

        private static int[][] EncodeXSEW(WAVE WAVEFile)
        {
            int Channels = WAVEFile.NumChannels;
            int SamplesPerBlock = GetSamplesPerBlock(XSEWBlockAlign * Channels, Channels);
            int NibbleCount = SamplesPerBlock - 2;
            int Frames = WAVEFile.Subchunk2Data.Length / Channels;
            int BlockQuantity = (int)Math.Ceiling((double)Frames / SamplesPerBlock);

            int[][] SoundData = new int[Channels][];

            for (int c = 0; c < Channels; c++)
                SoundData[c] = RemapSoundData(Enumerable.Range(0, Frames).Select(x => (int)WAVEFile.Subchunk2Data[x * Channels + c]).ToArray(), BlockQuantity * SamplesPerBlock);

            int[][][] Encoded = new int[2][][];
            Encoded[0] = new int[BlockQuantity][]; // Block Header
            Encoded[1] = new int[BlockQuantity][]; // Block Data

            int[] predictor = new int[Channels];
            int[] delta = new int[Channels];
            int[] coeff1 = new int[Channels];
            int[] coeff2 = new int[Channels];
            int[] sample1 = new int[Channels];
            int[] sample2 = new int[Channels];
            int[] sample_index = new int[Channels];

            for (int i = 0; i < BlockQuantity; i++)
            {
                Encoded[0][i] = new int[XSEWBlockHeaderContentCount * Channels];
                Encoded[1][i] = new int[NibbleCount * Channels / 2];
                int[][] Nibbles = new int[Channels][];

                for (int c = 0; c < Channels; c++)
                {
                    int[] BlockHeader = GenerateBlockHeader(SoundData[c], ref predictor[c], ref delta[c], ref coeff1[c], ref coeff2[c], ref sample1[c], ref sample2[c], ref sample_index[c]);

                    for (int k = 0; k < XSEWBlockHeaderContentCount; k++)
                        Encoded[0][i][k * Channels + c] = BlockHeader[k];

                    Nibbles[c] = GenerateBlockNibbles(SoundData[c], NibbleCount, ref coeff1[c], ref coeff2[c], ref sample1[c], ref sample2[c], ref delta[c], ref sample_index[c]);
                }

                for (int n = 0; n < NibbleCount * Channels; n += 2)
                    Encoded[1][i][n / 2] = Nibbles[n % Channels][n / Channels] << 4 | Nibbles[(n + 1) % Channels][(n + 1) / Channels];
            }

            int[][] Result = new int[BlockQuantity][];

            for (int i = 0; i < BlockQuantity; i++)
            {
                Result[i] = new int[Encoded[0][i].Length + Encoded[1][i].Length];
                Encoded[0][i].CopyTo(Result[i], 0);
                Encoded[1][i].CopyTo(Result[i], Encoded[0][i].Length);
            }

            return Result;
        }

        public static int GetBlockContentCount(int BlockAlign, int Channels) => BlockAlign - (XSEWBlockHeaderContentByteCount - XSEWBlockHeaderContentCount) * Channels;

        public static int GetSamplesPerBlock(int BlockAlign, int Channels) => (BlockAlign - XSEWBlockHeaderContentByteCount * Channels) * 2 / Channels + 2;

        public static void SetBlockLayout(XSEW XSEWFile)
        {
            XSEWFile.BlockHeaderContentCount = GetBlockContentCount(XSEWFile.BlockAlign, XSEWFile.NumChannels);
            XSEWFile.BlockCount = (int)XSEWFile.Subchunk2Size / XSEWFile.BlockAlign;
            XSEWFile.Samples = GetSamplesPerBlock(XSEWFile.BlockAlign, XSEWFile.NumChannels) * XSEWFile.BlockCount;
        }

        public static void ReadBlocks(BinaryReader BR, XSEW XSEWFile)
        {
            int Channels = XSEWFile.NumChannels;
            XSEWFile.Subchunk2Data = new int[XSEWFile.BlockCount][];

            for (int j = 0; j < XSEWFile.BlockCount; j++)
            {
                XSEWFile.Subchunk2Data[j] = new int[XSEWFile.BlockHeaderContentCount];

                for (int k = 0; k < XSEWFile.BlockHeaderContentCount; k++)
                {
                    if (k < Channels)
                        XSEWFile.Subchunk2Data[j][k] = BR.ReadByte();
                    else if (k < XSEWBlockHeaderContentCount * Channels)
                        XSEWFile.Subchunk2Data[j][k] = BR.ReadInt16();
                    else
                        XSEWFile.Subchunk2Data[j][k] = BR.ReadByte();
                }
            }
        }

        public static void WriteBlocks(BinaryWriter BW, XSEW XSEWFile)
        {
            int Channels = XSEWFile.NumChannels;

            for (int j = 0; j < XSEWFile.BlockCount; j++)
            {
                for (int k = 0; k < XSEWFile.BlockHeaderContentCount; k++)
                {
                    if (k < Channels)
                        BW.Write((byte)XSEWFile.Subchunk2Data[j][k]);
                    else if (k < XSEWBlockHeaderContentCount * Channels)
                        BW.Write((short)XSEWFile.Subchunk2Data[j][k]);
                    else
                        BW.Write((byte)XSEWFile.Subchunk2Data[j][k]);
                }
            }
        }

        public static bool HasLoop(XSEW XSEWFile) => XSEWFile.Subchunk3Param7 > 0 && XSEWFile.Subchunk3Param12 > 0;

        public static int GetLoopStart(XSEW XSEWFile) => HasLoop(XSEWFile) ? (int)XSEWFile.Subchunk3Param11 : -1;

        public static int GetLoopEnd(XSEW XSEWFile) => HasLoop(XSEWFile) ? (int)XSEWFile.Subchunk3Param12 : -1;

        public static bool ValidadeXSEWFile(string FilePath) => ValidadeXSEWFile(FilePath, out _);

        public static bool ValidadeXSEWFile(string FilePath, out string Error)
        {
            string FileName = Path.GetFileName(FilePath);
            Error = null;

            using (FileStream FS = new FileStream(FilePath, FileMode.Open, FileAccess.Read))
            {
                using (BinaryReader BR = new BinaryReader(FS))
                {
                    if (FS.Length < 22)
                    {
                        Error = $"Error reading {FileName}: The file stream is too short to be a XSEW file.";
                        return false;
                    }

                    string ChunkID = "";
                    for (int i = 0; i < 4; i++)
                        ChunkID += (char)BR.ReadByte();

                    if (ChunkID != "RIFF")
                    {
                        Error = $"Error reading {FileName}: Incorrect file format, the header must start with the extension string.";
                        return false;
                    }

                    uint ChunkSize = BR.ReadUInt32();
                    if (ChunkSize + 8 > FS.Length)
                    {
                        Error = $"Error reading {FileName}: It's total length doesn't match what is registered inside of it.";
                        return false;
                    }

                    string Format = "";
                    for (int i = 0; i < 4; i++)
                        Format += (char)BR.ReadByte();

                    string Subchunck1ID = "";
                    for (int i = 0; i < 4; i++)
                        Subchunck1ID += (char)BR.ReadByte();

                    uint Subchunk1Size = BR.ReadUInt32();
                    ushort AudioFormat = BR.ReadUInt16();

                    if (Format != "WAVE" || Subchunck1ID != "fmt " || Subchunk1Size != 50 || AudioFormat != 2)
                    {
                        Error = $"Error reading {FileName}: Incorrect XSEW format, please refer to valid Microsoft ADPCM XSEW file.";
                        return false;
                    }

                    return true;
                }
            }
        }

        public static XSEW ReadXSEW(string FilePath, int Index = 0)
        {
            string FileName = Path.GetFileName(FilePath);

            if (!ValidadeXSEWFile(FilePath, out string Error))
                throw new MTFFormatException(Error);

            try
            {
                using (FileStream FS = new FileStream(FilePath, FileMode.Open, FileAccess.Read))
                {
                    using (BinaryReader BR = new BinaryReader(FS))
                    {
                        XSEW XSEWFile = new XSEW(Index);

                        for (int i = 0; i < 4; i++)
                            XSEWFile.ChunkID += (char)BR.ReadByte();

                        XSEWFile.ChunkSize = BR.ReadUInt32();

                        for (int i = 0; i < 4; i++)
                            XSEWFile.Format += (char)BR.ReadByte();

                        for (int i = 0; i < 4; i++)
                            XSEWFile.Subchunk1ID += (char)BR.ReadByte();

                        XSEWFile.Subchunk1Size = BR.ReadUInt32();
                        XSEWFile.AudioFormat = BR.ReadUInt16();
                        XSEWFile.NumChannels = BR.ReadUInt16();
                        XSEWFile.SampleRate = BR.ReadUInt32();
                        XSEWFile.ByteRate = BR.ReadUInt32();
                        XSEWFile.BlockAlign = BR.ReadUInt16();
                        XSEWFile.BitsPerSample = BR.ReadUInt16();

                        XSEWFile.ExtraParamSize = BR.ReadUInt16();
                        XSEWFile.ExtraParams = BR.ReadBytes(XSEWFile.ExtraParamSize);

                        for (int j = 0; j < 4; j++)
                            XSEWFile.Subchunk2ID += (char)BR.ReadByte();

                        XSEWFile.Subchunk2Size = BR.ReadUInt32();

                        SetBlockLayout(XSEWFile);
                        ReadBlocks(BR, XSEWFile);

                        for (int j = 0; j < 4; j++)
                            XSEWFile.Subchunk3ID += (char)BR.ReadByte();

                        XSEWFile.Subchunk3Size = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param1 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param2 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Samples = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param3 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param4 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param5 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param6 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param7 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param8 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param9 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param10 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param11 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param12 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param13 = BR.ReadUInt32();
                        XSEWFile.Subchunk3Param14 = BR.ReadUInt32();

                        if (XSEWFile.ChunkSize + 8 + 16 <= FS.Length) // tIME sub-chunk found
                        {
                            for (int j = 0; j < 4; j++)
                                XSEWFile.Subchunk4ID += (char)BR.ReadByte();

                            XSEWFile.Subchunk4Size = BR.ReadUInt32();
                            XSEWFile.Subchunk4Year = BR.ReadUInt16();
                            XSEWFile.Subchunk4Month = BR.ReadByte();
                            XSEWFile.Subchunk4Day = BR.ReadByte();
                            XSEWFile.Subchunk4Hour = BR.ReadByte();
                            XSEWFile.Subchunk4Minute = BR.ReadByte();
                            XSEWFile.Subchunk4Second = BR.ReadUInt16();
                        }

                        if (XSEWFile.ChunkSize + 8 + 16 + 12 <= FS.Length) // ver. sub-chunk found
                        {
                            for (int j = 0; j < 4; j++)
                                XSEWFile.Subchunk5ID += (char)BR.ReadByte();

                            XSEWFile.Subchunk5Size = BR.ReadUInt32();
                            XSEWFile.Subchunk5Version = BR.ReadUInt32();
                        }

                        XSEWFile.DurationSpan = TimeSpan.FromSeconds((double)XSEWFile.Samples / XSEWFile.SampleRate);
                        XSEWFile.ExpectedFileName = $"{XSEWFile.Index}.xsew";
                        XSEWFile.DisplayFormat = "XSEW";

                        return XSEWFile;
                    }
                }
            }
            catch (Exception Ex)
            {
                throw new MTFCorruptedFileException($"Error reading {FileName}: File seems to be corrupted, please refer to a valid XSEW file when using this tool.", Ex);
            }
        }

        public static void WriteXSEW(string FilePath, XSEW XSEWFile)
        {
            using (FileStream FS = new FileStream(FilePath, FileMode.Create))
            {
                using (BinaryWriter BW = new BinaryWriter(FS))
                {
                    BW.Write(XSEWFile.ChunkID.ToCharArray());
                    BW.Write(XSEWFile.ChunkSize);
                    BW.Write(XSEWFile.Format.ToCharArray());

                    BW.Write(XSEWFile.Subchunk1ID.ToCharArray());
                    BW.Write(XSEWFile.Subchunk1Size);
                    BW.Write(XSEWFile.AudioFormat);
                    BW.Write(XSEWFile.NumChannels);
                    BW.Write(XSEWFile.SampleRate);
                    BW.Write(XSEWFile.ByteRate);
                    BW.Write(XSEWFile.BlockAlign);
                    BW.Write(XSEWFile.BitsPerSample);

                    BW.Write(XSEWFile.ExtraParamSize);
                    BW.Write(XSEWFile.ExtraParams);

                    BW.Write(XSEWFile.Subchunk2ID.ToCharArray());
                    BW.Write(XSEWFile.Subchunk2Size);

                    WriteBlocks(BW, XSEWFile);

                    BW.Write(XSEWFile.Subchunk3ID.ToCharArray());
                    BW.Write(XSEWFile.Subchunk3Size);
                    BW.Write(XSEWFile.Subchunk3Param1);
                    BW.Write(XSEWFile.Subchunk3Param2);
                    BW.Write(XSEWFile.Subchunk3Samples);
                    BW.Write(XSEWFile.Subchunk3Param3);
                    BW.Write(XSEWFile.Subchunk3Param4);
                    BW.Write(XSEWFile.Subchunk3Param5);
                    BW.Write(XSEWFile.Subchunk3Param6);
                    BW.Write(XSEWFile.Subchunk3Param7);
                    BW.Write(XSEWFile.Subchunk3Param8);
                    BW.Write(XSEWFile.Subchunk3Param9);
                    BW.Write(XSEWFile.Subchunk3Param10);
                    BW.Write(XSEWFile.Subchunk3Param11);
                    BW.Write(XSEWFile.Subchunk3Param12);
                    BW.Write(XSEWFile.Subchunk3Param13);
                    BW.Write(XSEWFile.Subchunk3Param14);

                    BW.Write(XSEWFile.Subchunk4ID.ToCharArray());
                    BW.Write(XSEWFile.Subchunk4Size);
                    BW.Write(XSEWFile.Subchunk4Year);
                    BW.Write(XSEWFile.Subchunk4Month);
                    BW.Write(XSEWFile.Subchunk4Day);
                    BW.Write(XSEWFile.Subchunk4Hour);
                    BW.Write(XSEWFile.Subchunk4Minute);
                    BW.Write(XSEWFile.Subchunk4Second);

                    BW.Write(XSEWFile.Subchunk5ID.ToCharArray());
                    BW.Write(XSEWFile.Subchunk5Size);
                    BW.Write(XSEWFile.Subchunk5Version);
                }
            }
        }

        public static WAVE ConvertToWAVE(XSEW XSEWFile)
        {
            WAVE WAVEFile = new WAVE();

            WAVEFile.ChunkID = "RIFF";
            WAVEFile.Format = "WAVE";

            WAVEFile.Subchunk1ID = "fmt ";
            WAVEFile.Subchunk1Size = 16;
            WAVEFile.AudioFormat = 1;
            WAVEFile.NumChannels = XSEWFile.NumChannels;
            WAVEFile.SampleRate = XSEWFile.SampleRate > 0 ? XSEWFile.SampleRate : 48000;
            WAVEFile.BitsPerSample = 16;

            WAVEFile.ByteRate = WAVEFile.SampleRate * WAVEFile.NumChannels * WAVEFile.BitsPerSample / 8;
            WAVEFile.BlockAlign = (ushort)(WAVEFile.NumChannels * WAVEFile.BitsPerSample / 8);

            WAVEFile.Subchunk2ID = "data";
            WAVEFile.Subchunk2Size = (uint)(XSEWFile.Samples * XSEWFile.NumChannels * 2);
            WAVEFile.Subchunk2Data = DecodeXSEW(XSEWFile);

            WAVEFile.ChunkSize = 4 + 8 + WAVEFile.Subchunk1Size + 8 + WAVEFile.Subchunk2Size;

            return WAVEFile;
        }

        public static XSEW ConvertToXSEW(WAVE WAVEFile, int Index = 0, int LoopStart = -1, int LoopEnd = -1)
        {
            XSEW XSEWFile = new XSEW(Index);

            int[][] EncodedWAVEData = EncodeXSEW(WAVEFile);

            XSEWFile.ChunkID = "RIFF";
            XSEWFile.Format = "WAVE";

            XSEWFile.Subchunk1ID = "fmt ";
            XSEWFile.Subchunk1Size = 50;
            XSEWFile.AudioFormat = 2;
            XSEWFile.NumChannels = WAVEFile.NumChannels;
            XSEWFile.SampleRate = WAVEFile.SampleRate;
            XSEWFile.BlockAlign = (ushort)(XSEWBlockAlign * XSEWFile.NumChannels);
            XSEWFile.BitsPerSample = 4;
            XSEWFile.ExtraParamSize = 32;
            XSEWFile.ExtraParams = XSEWSubchunk1ExtraParams;

            XSEWFile.ByteRate = XSEWFile.SampleRate * XSEWFile.BlockAlign / 8 >> XSEWFile.BitsPerSample;

            XSEWFile.Subchunk2ID = "data";
            XSEWFile.Subchunk2Size = (uint)((uint)XSEWFile.BlockAlign * EncodedWAVEData.Length);
            XSEWFile.Subchunk2Data = EncodedWAVEData;

            XSEWFile.Subchunk3ID = "smpl";
            XSEWFile.Subchunk3Size = 60;
            XSEWFile.Subchunk3Param1 = 0;
            XSEWFile.Subchunk3Param2 = 0;
            XSEWFile.Subchunk3Samples = XSEWFile.SampleRate > 0 ? 1000000000 / XSEWFile.SampleRate : 0;
            XSEWFile.Subchunk3Param3 = 60;
            XSEWFile.Subchunk3Param4 = 0;
            XSEWFile.Subchunk3Param5 = 0;
            XSEWFile.Subchunk3Param6 = 0;
            XSEWFile.Subchunk3Param7 = 1;
            XSEWFile.Subchunk3Param8 = 0;
            XSEWFile.Subchunk3Param9 = 0;
            XSEWFile.Subchunk3Param10 = 0;
            XSEWFile.Subchunk3Param11 = 0;
            XSEWFile.Subchunk3Param12 = 0;
            XSEWFile.Subchunk3Param13 = 0;
            XSEWFile.Subchunk3Param14 = 1;

            DateTime Now = DateTime.Now;

            XSEWFile.Subchunk4ID = "tIME";
            XSEWFile.Subchunk4Size = 8;
            XSEWFile.Subchunk4Year = (ushort)Now.Year;
            XSEWFile.Subchunk4Month = (byte)Now.Month;
            XSEWFile.Subchunk4Day = (byte)Now.Day;
            XSEWFile.Subchunk4Hour = (byte)Now.Hour;
            XSEWFile.Subchunk4Minute = (byte)Now.Minute;
            XSEWFile.Subchunk4Second = (ushort)Now.Second;

            XSEWFile.Subchunk5ID = "ver.";
            XSEWFile.Subchunk5Size = 4;
            XSEWFile.Subchunk5Version = 1;

            XSEWFile.ChunkSize = 4 + 8 + XSEWFile.Subchunk1Size + 8 + XSEWFile.Subchunk2Size + 8 + XSEWFile.Subchunk3Size;

            SetBlockLayout(XSEWFile);

            int Frames = WAVEFile.Subchunk2Data.Length / WAVEFile.NumChannels;
            LoopEnd = Math.Min(LoopEnd, Frames - 1);

            if (LoopStart >= 0 && LoopEnd > LoopStart)
            {
                XSEWFile.Subchunk3Param11 = (uint)LoopStart;
                XSEWFile.Subchunk3Param12 = (uint)LoopEnd;
            }

            XSEWFile.DurationSpan = TimeSpan.FromSeconds((double)XSEWFile.Samples / XSEWFile.SampleRate);
            XSEWFile.ExpectedFileName = $"{XSEWFile.Index}.xsew";
            XSEWFile.DisplayFormat = "XSEW";

            return XSEWFile;
        }
    }
}
