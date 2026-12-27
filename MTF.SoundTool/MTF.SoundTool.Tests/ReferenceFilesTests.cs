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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MTF.SoundTool.Base.Helpers;
using MTF.SoundTool.Base.Types;
using Xunit;
using Xunit.Abstractions;

namespace MTF.SoundTool.Tests
{
    public class ReferenceFilesTests
    {
        public const string ReferenceFilesVariable = "MTF_REFERENCE_FILES";
        public const string ReferenceSampleVariable = "MTF_REFERENCE_SAMPLE";

        private readonly ITestOutputHelper Output;

        public ReferenceFilesTests(ITestOutputHelper Output) => this.Output = Output;

        private IEnumerable<string> GetFiles(params string[] Extensions)
        {
            string Folders = Environment.GetEnvironmentVariable(ReferenceFilesVariable);

            if (string.IsNullOrEmpty(Folders))
            {
                Output.WriteLine($"{ReferenceFilesVariable} not set, nothing to check.");
                return Enumerable.Empty<string>();
            }

            return Folders.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim().Trim('"'))
                .Where(Directory.Exists)
                .SelectMany(x => Directory.EnumerateFiles(x, "*.*", SearchOption.AllDirectories))
                .Where(x => Extensions.Contains(Path.GetExtension(x).ToLowerInvariant()));
        }

        private IEnumerable<string> GetSample(IEnumerable<string> Files)
        {
            if (!int.TryParse(Environment.GetEnvironmentVariable(ReferenceSampleVariable), out int Step) || Step <= 1)
                return Files;

            Output.WriteLine($"{ReferenceSampleVariable}={Step}, checking one of every {Step} files.");

            return Files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Where((x, i) => i % Step == 0);
        }

        private void CheckAll(IEnumerable<string> Files, Action<string, TempDirectory> Check)
        {
            List<Tuple<string, string>> Failures = new List<Tuple<string, string>>();
            int Checked = 0;

            foreach (string FilePath in Files)
            {
                using (TempDirectory Temp = new TempDirectory())
                {
                    try
                    {
                        Check(FilePath, Temp);
                    }
                    catch (Exception Ex)
                    {
                        Failures.Add(Tuple.Create(FilePath, $"{Ex.GetType().Name}: {Ex.Message}"));
                    }
                }

                Checked++;
            }

            string Report = string.Join(Environment.NewLine, Failures
                .GroupBy(x => Regex.Replace(x.Item2, @"0x[0-9A-F]+|\d+", "#"))
                .OrderByDescending(x => x.Count())
                .Select(x => $"[{x.Count()}x] {x.Key}{Environment.NewLine}" + string.Join(Environment.NewLine, x.Take(3).Select(y => $"      {y.Item1}: {y.Item2}"))));

            Output.WriteLine($"{Checked} files checked, {Failures.Count} failures.");
            Output.WriteLine(Report);
            Assert.True(Failures.Count == 0, $"{Failures.Count} of {Checked} files failed.{Environment.NewLine}{Report}");
        }

        private static void AssertSameBytes(string Expected, string Actual)
        {
            byte[] ExpectedData = File.ReadAllBytes(Expected);
            byte[] ActualData = File.ReadAllBytes(Actual);

            if (ExpectedData.SequenceEqual(ActualData))
                return;

            int Length = Math.Min(ExpectedData.Length, ActualData.Length);
            int FirstDifference = Enumerable.Range(0, Length).FirstOrDefault(x => ExpectedData[x] != ActualData[x]);

            if (FirstDifference == 0 && Length > 0 && ExpectedData[0] == ActualData[0])
                FirstDifference = Length;

            throw new InvalidDataException($"Rewritten file differs: original {ExpectedData.Length} bytes, rewritten {ActualData.Length} bytes, first difference at 0x{FirstDifference:X}.");
        }

        [Fact]
        public void SPACFiles_RewriteIsByteIdentical()
        {
            CheckAll(GetFiles(".spc"), (FilePath, Temp) =>
            {
                string OutputPath = Temp.File("output.spc");
                SPACHelper.WriteSPAC(OutputPath, SPACHelper.ReadSPAC(FilePath));
                AssertSameBytes(FilePath, OutputPath);
            });
        }

        [Fact]
        public void SPACFiles_AllSoundsDecode()
        {
            CheckAll(GetFiles(".spc"), (FilePath, Temp) =>
            {
                SPAC SPACFile = SPACHelper.ReadSPAC(FilePath);

                if (SPACFile.FWSEFiles != null)
                {
                    foreach (FWSE FWSEFile in SPACFile.FWSEFiles)
                    {
                        WAVE WAVEFile = FWSEHelper.ConvertToWAVE(FWSEFile);

                        if (WAVEFile.Subchunk2Data.Length != FWSEFile.Samples)
                            throw new InvalidDataException($"Sound {FWSEFile.Index}: decoded {WAVEFile.Subchunk2Data.Length} samples, header says {FWSEFile.Samples}.");
                    }
                }

                if (SPACFile.XSEWFiles != null)
                {
                    foreach (XSEW XSEWFile in SPACFile.XSEWFiles)
                    {
                        if (XSEWFile.NumChannels != 1)
                            throw new InvalidDataException($"Sound {XSEWFile.Index}: {XSEWFile.NumChannels} channels.");

                        XSEWHelper.ConvertToWAVE(XSEWFile);
                    }
                }
            });
        }

        [Fact]
        public void STRQFiles_RewriteIsByteIdentical()
        {
            CheckAll(GetFiles(".stq", ".stqr"), (FilePath, Temp) =>
            {
                using (BinaryReader BR = new BinaryReader(File.OpenRead(FilePath)))
                {
                    BR.BaseStream.Position = 8;

                    if (BR.ReadInt32() == 0)
                    {
                        Output.WriteLine($"Skipped empty STQ: {FilePath}");
                        return;
                    }
                }

                string OutputPath = Temp.File("output.stq");
                STRQHelper.WriteSTRQ(OutputPath, STRQHelper.ReadSTRQ(FilePath));
                AssertSameBytes(FilePath, OutputPath);
            });
        }

        [Fact]
        public void STRQFiles_RE5AddAndRemoveIsByteIdentical()
        {
            CheckAll(GetFiles(".stq").Where(x => STRQHelper.ValidadeSTRQFile(x)), (FilePath, Temp) =>
            {
                STRQ STRQFile = STRQHelper.ReadSTRQ(FilePath);

                if (STRQFile.Version != (int)STRQVersion.RE5)
                    return;

                Assert.NotNull(STRQFile.Requests);

                string OutputPath = Temp.File("output.stq");
                STRQEntry Entry = STRQHelper.AddEntry(STRQFile, @"sound\bgm\", "mtf_new_sound", new SoundInfo { Format = OggHelper.OGG, FileSize = 5000, Samples = 48000, Channels = 1 });
                STRQRequest Request = STRQHelper.AddRequest(STRQFile);
                STRQHelper.AssignSound(STRQFile, Request, Entry.Index);
                STRQHelper.WriteSTRQ(OutputPath, STRQFile);

                STRQFile = STRQHelper.ReadSTRQ(OutputPath);
                Assert.Equal("mtf_new_sound", STRQFile.STRQEntries[STRQFile.Requests.Last().SoundIndex].Name);

                STRQHelper.RemoveRequests(STRQFile, new[] { STRQFile.Requests.Last() });
                Assert.Equal(0, STRQHelper.RemoveEntries(STRQFile, new[] { STRQFile.STRQEntries.Last() }));
                STRQHelper.WriteSTRQ(OutputPath, STRQFile);
                AssertSameBytes(FilePath, OutputPath);
            });
        }

        [Fact]
        public void STRQFiles_SyncWithAudioReproducesOriginal()
        {
            string Folders = Environment.GetEnvironmentVariable(ReferenceFilesVariable) ?? "";
            string[] Roots = Folders.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().Trim('"')).Where(Directory.Exists).ToArray();
            string[] AudioExtensions = { ".sngw", ".ogg", ".mca", ".wav", ".xsew", ".fwse" };
            int Entries = 0;
            int Changed = 0;
            int Missing = 0;
            List<string> ChangedFiles = new List<string>();

            foreach (string Root in Roots)
            {
                ILookup<string, string> SoundFiles = Directory.EnumerateFiles(Root, "*.*", SearchOption.AllDirectories)
                    .Where(x => AudioExtensions.Contains(Path.GetExtension(x).ToLowerInvariant()))
                    .ToLookup(x => Path.GetFileNameWithoutExtension(x), StringComparer.OrdinalIgnoreCase);

                CheckAll(Directory.EnumerateFiles(Root, "*.stq", SearchOption.AllDirectories).Where(x => STRQHelper.ValidadeSTRQFile(x)), (FilePath, Temp) =>
                {
                    STRQ STRQFile = STRQHelper.ReadSTRQ(FilePath);
                    int FileChanged = 0;

                    foreach (STRQEntry Entry in STRQFile.STRQEntries)
                    {
                        Entries++;
                        string SoundFile = STRQHelper.FindSoundFile(Entry, SoundFiles);

                        if (SoundFile == null)
                        {
                            Missing++;
                            continue;
                        }

                        if (STRQHelper.ApplySoundInfo(STRQFile, Entry, SoundFormatHelper.GetSoundInfo(SoundFile)))
                            FileChanged++;
                    }

                    string OutputPath = Temp.File("synced.stq");
                    STRQHelper.WriteSTRQ(OutputPath, STRQFile);

                    if (FileChanged == 0)
                        AssertSameBytes(FilePath, OutputPath);
                    else
                        ChangedFiles.Add($"{Path.GetFileName(FilePath)}: {FileChanged} entries");

                    Changed += FileChanged;
                });
            }

            Output.WriteLine($"Sync: {Entries} entries, {Changed} changed, {Missing} without audio file.");
            ChangedFiles.ForEach(x => Output.WriteLine($"  changed {x}"));
            Assert.True(Entries == 0 || Changed <= Entries / 100, $"{Changed} of {Entries} entries changed by the sync.");
        }

        [Fact]
        public void FWSEFiles_RewriteIsByteIdenticalAndDecode()
        {
            CheckAll(GetFiles(".fwse"), (FilePath, Temp) =>
            {
                string OutputPath = Temp.File("output.fwse");
                FWSE FWSEFile = FWSEHelper.ReadFWSE(FilePath);
                FWSEHelper.WriteFWSE(OutputPath, FWSEFile);
                AssertSameBytes(FilePath, OutputPath);
                FWSEHelper.ConvertToWAVE(FWSEFile);
            });
        }

        private static void CheckInfoData(FWSE FWSEFile, string Name)
        {
            byte[] Expected = FWSEFile.InfoData;
            byte[] Actual = FWSEHelper.CreateInfoData(FWSEFile.SoundData, FWSEHelper.GetLoopStart(FWSEFile), FWSEHelper.GetLoopEnd(FWSEFile));

            if (Expected.SequenceEqual(Actual))
                return;

            int FirstDifference = Enumerable.Range(0, Math.Min(Expected.Length, Actual.Length)).FirstOrDefault(x => Expected[x] != Actual[x]);
            throw new InvalidDataException($"{Name}: regenerated InfoData differs at 0x{FirstDifference + 0x20:X} (loop {FWSEHelper.GetLoopStart(FWSEFile)}..{FWSEHelper.GetLoopEnd(FWSEFile)}).");
        }

        private static void CheckLoopKept(FWSE FWSEFile, string Name)
        {
            if (!FWSEHelper.HasLoop(FWSEFile))
                return;

            FWSE Replacement = FWSEHelper.ConvertToFWSE(FWSEHelper.ConvertToWAVE(FWSEFile), FWSEFile);
            int LoopStart = FWSEHelper.GetLoopStart(FWSEFile);
            int LoopEnd = FWSEHelper.GetLoopEnd(FWSEFile);
            FWSEHelper.ClampLoop(Replacement.Samples, ref LoopStart, ref LoopEnd);

            if (FWSEHelper.GetLoopStart(Replacement) != LoopStart || FWSEHelper.GetLoopEnd(Replacement) != LoopEnd)
                throw new InvalidDataException($"{Name}: loop {FWSEHelper.GetLoopStart(FWSEFile)}..{FWSEHelper.GetLoopEnd(FWSEFile)} became {FWSEHelper.GetLoopStart(Replacement)}..{FWSEHelper.GetLoopEnd(Replacement)} after replacing from WAVE.");
        }

        [Fact]
        public void FWSEFiles_InfoDataIsRegeneratedFromSoundData()
        {
            int Looped = 0;

            CheckAll(GetFiles(".spc", ".fwse"), (FilePath, Temp) =>
            {
                IEnumerable<FWSE> FWSEFiles = Path.GetExtension(FilePath).ToLowerInvariant() == ".fwse"
                    ? new[] { FWSEHelper.ReadFWSE(FilePath) }
                    : SPACHelper.ReadSPAC(FilePath).FWSEFiles ?? Enumerable.Empty<FWSE>();

                foreach (FWSE FWSEFile in FWSEFiles)
                {
                    string Name = $"Sound {FWSEFile.Index}";
                    CheckInfoData(FWSEFile, Name);
                    CheckLoopKept(FWSEFile, Name);

                    if (FWSEHelper.HasLoop(FWSEFile))
                        Looped++;
                }
            });

            Output.WriteLine($"{Looped} looped FWSE sounds checked.");
        }

        [Fact]
        public void XSEWFiles_DecodeMatchesWindowsCodecAndRewrite()
        {
            CheckAll(GetFiles(".xsew", ".724df879"), (FilePath, Temp) =>
            {
                XSEW XSEWFile = XSEWHelper.ReadXSEW(FilePath);
                short[] Decoded = XSEWHelper.ConvertToWAVE(XSEWFile).Subchunk2Data;

                if (Decoded.Length != XSEWFile.Samples * XSEWFile.NumChannels)
                    throw new InvalidDataException($"Decoded {Decoded.Length} samples, expected {XSEWFile.Samples * XSEWFile.NumChannels}.");

                if (!Decoded.SequenceEqual(WindowsADPCMDecoder.Decode(FilePath)))
                    throw new InvalidDataException("Decoded audio differs from the Windows MS ADPCM codec.");

                string OutputPath = Temp.File("output.xsew");
                XSEWHelper.WriteXSEW(OutputPath, XSEWFile);
                AssertSameBytes(FilePath, OutputPath);
            });
        }

        [Fact]
        public void MCAFiles_Decode()
        {
            CheckAll(GetFiles(".mca"), (FilePath, Temp) =>
            {
                MCA3DS MCAFile = MCA3DSHelper.ReadMCA(FilePath);
                WAVE WAVEFile = MCA3DSHelper.ConvertToWAVE(MCAFile);

                if (WAVEFile.Subchunk2Data.Length < MCAFile.Samples * MCAFile.NumChannels)
                    throw new InvalidDataException($"Decoded {WAVEFile.Subchunk2Data.Length} samples, expected at least {MCAFile.Samples * MCAFile.NumChannels}.");
            });
        }

        private static List<string> GetLoopContextMismatches(MCA3DS MCAFile, string Name, out int Checked)
        {
            List<string> Mismatches = new List<string>();
            Checked = 0;

            if (MCAFile.LoopEnd <= 0 || MCAFile.LoopStart <= 2)
                return Mismatches;

            int Blocks = MCAFile.SoundData.Length / (MCAFile.Interleave * MCAFile.NumChannels);
            byte[][] ChannelData = Enumerable.Range(0, MCAFile.NumChannels).Select(x => new byte[Blocks * MCAFile.Interleave]).ToArray();

            for (int b = 0; b < Blocks; b++)
                for (int c = 0; c < MCAFile.NumChannels; c++)
                    Buffer.BlockCopy(MCAFile.SoundData, (b * MCAFile.NumChannels + c) * MCAFile.Interleave, ChannelData[c], b * MCAFile.Interleave, MCAFile.Interleave);

            for (int c = 0; c < MCAFile.NumChannels; c++)
            {
                int Context = MCAFile.CoefOffset + c * 0x30 + 0x20;
                short HeaderPs = BitConverter.ToInt16(MCAFile.HeaderData, Context + 2);
                short HeaderLoopPs = BitConverter.ToInt16(MCAFile.HeaderData, Context + 8);
                short HeaderLoopHist1 = BitConverter.ToInt16(MCAFile.HeaderData, Context + 10);
                short HeaderLoopHist2 = BitConverter.ToInt16(MCAFile.HeaderData, Context + 12);

                byte[] Data = ChannelData[c];
                short[] Decoded = MCA3DSHelper.DecodeNGCDSP(Data, MCAFile.Channels[c]);
                short Ps = Data[0];
                short LoopPs = Data[MCAFile.LoopStart / 14 * 8];
                short LoopHist1 = Decoded[MCAFile.LoopStart - 1];
                short LoopHist2 = Decoded[MCAFile.LoopStart - 2];

                Checked++;

                if (HeaderPs != Ps || HeaderLoopPs != LoopPs || HeaderLoopHist1 != LoopHist1 || HeaderLoopHist2 != LoopHist2)
                    Mismatches.Add($"{Name} v{MCAFile.Version} ch{c} loop {MCAFile.LoopStart}: header ps={HeaderPs:X} lps={HeaderLoopPs:X} lh={HeaderLoopHist1},{HeaderLoopHist2} computed ps={Ps:X} lps={LoopPs:X} lh={LoopHist1},{LoopHist2}");
            }

            return Mismatches;
        }

        [Fact]
        public void MCAFiles_RewriteIsByteIdentical()
        {
            CheckAll(GetFiles(".mca"), (FilePath, Temp) =>
            {
                string OutputPath = Temp.File("output.mca");
                MCA3DSHelper.WriteMCA(OutputPath, MCA3DSHelper.ReadMCA(FilePath));
                AssertSameBytes(FilePath, OutputPath);
            });
        }

        [Fact]
        public void MCAFiles_LoopContextMatchesStreamData()
        {
            int Checked = 0;
            List<string> Mismatches = new List<string>();

            foreach (string FilePath in GetFiles(".mca"))
            {
                Mismatches.AddRange(GetLoopContextMismatches(MCA3DSHelper.ReadMCA(FilePath), Path.GetFileName(FilePath), out int FileChecked));
                Checked += FileChecked;
            }

            Output.WriteLine($"Loop context: {Checked - Mismatches.Count} of {Checked} looped channels match.");
            Mismatches.Take(10).ToList().ForEach(x => Output.WriteLine($"  {x}"));
            Assert.Empty(Mismatches);
        }

        [Fact]
        public void MCAFiles_ReencodeWithTemplateKeepsHeaderAndQuality()
        {
            List<double> Results = new List<double>();
            int IdenticalPrefix = 0;
            int ContextChannels = 0;

            CheckAll(GetSample(GetFiles(".mca")), (FilePath, Temp) =>
            {
                MCA3DS Original = MCA3DSHelper.ReadMCA(FilePath);
                WAVE OriginalWAVE = MCA3DSHelper.ConvertToWAVE(Original);
                OriginalWAVE.Subchunk2Data = OriginalWAVE.Subchunk2Data.Take(Original.Samples * Original.NumChannels).ToArray();
                OriginalWAVE.Subchunk2Size = (uint)OriginalWAVE.Subchunk2Data.Length * 2;

                string OutputPath = Temp.File("output.mca");
                MCA3DSHelper.WriteMCA(OutputPath, MCA3DSHelper.ConvertToMCA(OriginalWAVE, Original, Original.LoopStart, Original.LoopEnd));
                MCA3DS Reencoded = MCA3DSHelper.ReadMCA(OutputPath);
                short[] ReencodedSamples = MCA3DSHelper.ConvertToWAVE(Reencoded).Subchunk2Data.Take(OriginalWAVE.Subchunk2Data.Length).ToArray();

                if (Reencoded.Version != Original.Version || Reencoded.NumChannels != Original.NumChannels || Reencoded.SampleRate != Original.SampleRate || Reencoded.Samples != Original.Samples || Reencoded.LoopStart != Original.LoopStart || Reencoded.LoopEnd != Math.Min(Original.LoopEnd, Original.Samples))
                    throw new InvalidDataException($"Header changed: v{Original.Version} {Original.NumChannels}ch {Original.SampleRate}Hz {Original.Samples} loop {Original.LoopStart}-{Original.LoopEnd} -> v{Reencoded.Version} {Reencoded.NumChannels}ch {Reencoded.SampleRate}Hz {Reencoded.Samples} loop {Reencoded.LoopStart}-{Reencoded.LoopEnd}.");

                if (Original.Cues == 0 && Original.LoopEnd <= Original.Samples)
                {
                    int CoefStart = Original.Version == (int)MCAVersion.V_A ? 0x28 : Original.HeaderSize - 0x30 * Original.NumChannels;

                    if (!Original.HeaderData.Take(CoefStart).SequenceEqual(Reencoded.HeaderData.Take(CoefStart)))
                        throw new InvalidDataException($"Header prefix differs at 0x{Enumerable.Range(0, CoefStart).First(x => Original.HeaderData[x] != Reencoded.HeaderData[x]):X}.");

                    if (Reencoded.HeaderSize != Original.HeaderSize || Reencoded.StreamOffset != Original.StreamOffset || new FileInfo(OutputPath).Length != new FileInfo(FilePath).Length)
                        throw new InvalidDataException($"Layout differs: header 0x{Original.HeaderSize:X}->0x{Reencoded.HeaderSize:X}, stream 0x{Original.StreamOffset:X}->0x{Reencoded.StreamOffset:X}, length {new FileInfo(FilePath).Length}->{new FileInfo(OutputPath).Length}.");

                    IdenticalPrefix++;
                }

                List<string> ContextMismatches = GetLoopContextMismatches(Reencoded, Path.GetFileName(FilePath), out int FileChecked);
                ContextChannels += FileChecked;

                if (ContextMismatches.Count > 0)
                    throw new InvalidDataException(ContextMismatches[0]);

                double SignalToNoise = TestAudio.SignalToNoise(OriginalWAVE.Subchunk2Data, ReencodedSamples);
                Results.Add(SignalToNoise);

                if (SignalToNoise < 20)
                    throw new InvalidDataException($"Re-encoded SNR {SignalToNoise:F1} dB.");
            });

            Output.WriteLine($"Template re-encode: {IdenticalPrefix} headers identical to the original, {ContextChannels} looped channels with valid DSP context.");

            if (Results.Count > 0)
                Output.WriteLine($"Re-encode SNR: min {Results.Min():F1} dB, median {Results.OrderBy(x => x).ElementAt(Results.Count / 2):F1} dB.");
        }

        [Fact]
        public void WAVEFiles_Read()
        {
            CheckAll(GetFiles(".wav"), (FilePath, Temp) => WAVEHelper.ReadWAVE(FilePath));
        }
    }
}
