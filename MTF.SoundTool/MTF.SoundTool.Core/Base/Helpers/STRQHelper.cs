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

using System.Collections.Generic;
using System.IO;
using System.Linq;
using MTF.SoundTool.Base.Types;
using System;

namespace MTF.SoundTool.Base.Helpers
{
    public static class STRQHelper
    {
        private const int RE5EntriesStart = 0x3C;
        private const int RE5EntrySize = 24;

        private const int RequestCountOffset = 0x00;
        private const int RequestStartOffset = 0x18;
        private const int RandomPathOffset = 0x1C;
        private const int SpeakerStartOffset = 0x20;
        private const int SpeakerTables = 4;

        private static bool HasExtendedEntries(int Version)
        {
            return Version == (int)STRQVersion.REV1 || Version == (int)STRQVersion.REV2 || Version == (int)STRQVersion.RE0 || Version == (int)STRQVersion.UMVC3 || Version == (int)STRQVersion.MERC3D || Version == (int)STRQVersion.MHGEN;
        }

        private static bool UsesFormat(int Version, string Format)
        {
            if (Version == (int)STRQVersion.RE5)
                return Format == OggHelper.OGG;

            return Format == SoundFormatHelper.MADP && (Version == (int)STRQVersion.MERC3D || Version == (int)STRQVersion.MHGEN);
        }

        public static bool ValidadeSTRQFile(string FilePath) => ValidadeSTRQFile(FilePath, out _);

        public static bool ValidadeSTRQFile(string FilePath, out string Error)
        {
            string FileName = Path.GetFileName(FilePath);
            Error = null;

            using (FileStream FS = new FileStream(FilePath, FileMode.Open, FileAccess.Read))
            {
                using (BinaryReader BR = new BinaryReader(FS))
                {
                    if (FS.Length < 12)
                    {
                        Error = $"Error reading {FileName}: The file stream is too short to be a STQ file.";
                        return false;
                    }

                    string Format = "";
                    for (int i = 0; i < 4; i++)
                        Format += (char)BR.ReadByte();

                    if (Format != "STRQ" && Format != "STQR")
                    {
                        Error = $"Error reading {FileName}: Incorrect file format, the header must start with the extension string.";
                        return false;
                    }

                    int Version = BR.ReadInt32();
                    if (Version != (int)STRQVersion.RE5 && Version != (int)STRQVersion.RE6 && Version != (int)STRQVersion.REV1 && Version != (int)STRQVersion.REV2 && Version != (int)STRQVersion.RE0 && Version != (int)STRQVersion.MERC3D)
                    {
                        Error = $"Error reading {FileName}: Unsupported file version, only RESIDENT EVIL 0/5/6/REV1/REV2/The Mercenaries 3D & UMVC3 versions are currently supported.";
                        return false;
                    }

                    int Entries = BR.ReadInt32();
                    if (Entries < 1)
                    {
                        Error = $"Error reading {FileName}: This STRQ file doesn't have any entries, consider picking one that has at least one.";
                        return false;
                    }

                    return true;
                }
            }
        }

        public static STRQ ReadSTRQ(string FilePath)
        {
            string FileName = Path.GetFileName(FilePath);

            if (!ValidadeSTRQFile(FilePath, out string Error))
                throw new MTFFormatException(Error);

            try
            {
                using (FileStream FS = new FileStream(FilePath, FileMode.Open, FileAccess.Read))
                {
                    using (BinaryReader BR = new BinaryReader(FS))
                    {
                        // Header Reading

                        int Start = 0;

                        STRQ STRQFile = new STRQ();

                        STRQFile.Format = "";

                        for (int i = 0; i < 4; i++)
                            STRQFile.Format += (char)BR.ReadByte();

                        STRQFile.Version = BR.ReadInt32();
                        STRQFile.Entries = BR.ReadInt32();

                        long SavePosition = BR.BaseStream.Position;

                        if (STRQFile.Version == (int)STRQVersion.RE0)
                        {
                            BR.BaseStream.Position = 0x10;
                            int EntriesStart = BR.ReadInt32();
                            int EntriesEnd = BR.ReadInt32();

                            if (EntriesStart == 0x18 && EntriesEnd == 0x18 + STRQFile.Entries * 36)
                                STRQFile.Version = (int)STRQVersion.MHGEN;
                        }

                        // UMVC3 has the same version as RE0 but must be read differently
                        if (STRQFile.Version == (int) STRQVersion.RE0)
                        {
                            BR.BaseStream.Position = 80L;
                            int FilePosTry = BR.ReadInt32();
                            BR.BaseStream.Position = FilePosTry <= FS.Length - 5 ? FilePosTry : 0L;

                            if (BR.BaseStream.Position != 0L)
                            {
                                string sound = "";
                                for (int i = 0; i < 5; i++)
                                    sound += (char)BR.ReadByte();

                                if (sound == "sound")
                                    STRQFile.Version = (int)STRQVersion.UMVC3;
                            }
                        }

                        BR.BaseStream.Position = SavePosition;

                        switch (STRQFile.Version)
                        {
                            case (int)STRQVersion.RE5:
                            case (int)STRQVersion.RE6:
                                Start = 0x3C;
                                break;
                            case (int)STRQVersion.REV1:
                            case (int)STRQVersion.REV2:
                            case (int)STRQVersion.RE0:
                                Start = 0x38;
                                break;
                            case (int)STRQVersion.UMVC3:
                                Start = 0x50;
                                break;
                            case (int)STRQVersion.MERC3D:
                            case (int)STRQVersion.MHGEN:
                                Start = 0x18;
                                break;
                        }

                        int HeaderDataSize = (int)(Start - BR.BaseStream.Position);
                        STRQFile.HeaderData = new byte[HeaderDataSize];
                        STRQFile.HeaderData = BR.ReadBytes(HeaderDataSize);

                        // Entries Reading

                        STRQFile.STRQEntries = new List<STRQEntry>();

                        for (int i = 0; i < STRQFile.Entries; i++)
                        {
                            STRQEntry Entry = new STRQEntry();
                            Entry.Index = i;
                            Entry.FileNamePos = BR.ReadInt32();

                            if (STRQFile.Version == (int)STRQVersion.UMVC3)
                                Entry.UnknownData3 = BR.ReadInt32();

                            Entry.FileSize = BR.ReadInt32();
                            Entry.Duration = BR.ReadInt32();
                            Entry.Channels = BR.ReadInt32();

                            if (HasExtendedEntries(STRQFile.Version))
                            {
                                Entry.SampleRate = BR.ReadInt32();
                                Entry.DefaultSampleRate = Entry.SampleRate <= 0;
                                Entry.SampleRate = Entry.DefaultSampleRate ? 48000 : Entry.SampleRate;
                            }
                            else
                                Entry.SampleRate = 48000;

                            Entry.LoopStart = BR.ReadInt32();
                            Entry.LoopEnd = BR.ReadInt32();

                            if (HasExtendedEntries(STRQFile.Version))
                            {
                                Entry.UnknownData1 = BR.ReadInt32();
                                Entry.UnknownData2 = BR.ReadInt32();
                            }

                            STRQFile.STRQEntries.Add(Entry);
                        }

                        // Unknown Data

                        int UnknownDataSize = (int)(STRQFile.STRQEntries[0].FileNamePos - BR.BaseStream.Position);
                        STRQFile.UnknownData = new byte[UnknownDataSize];
                        STRQFile.UnknownData = BR.ReadBytes(UnknownDataSize);
                        ReadRequests(STRQFile);

                        // Getting each entry's file path and name

                        for (int i = 0; i < STRQFile.Entries; i++)
                        {
                            string FileFullPath = "";

                            BR.BaseStream.Position = STRQFile.STRQEntries[i].FileNamePos;

                            for (int j = 0; j < (((i + 1) < STRQFile.Entries ? STRQFile.STRQEntries[i + 1].FileNamePos : FS.Length) - STRQFile.STRQEntries[i].FileNamePos) - 1; j++)
                            {
                                FileFullPath += (char)BR.ReadByte();
                            }

                            STRQFile.STRQEntries[i].Path = FileFullPath.Substring(0, FileFullPath.LastIndexOf(@"\") + 1);
                            STRQFile.STRQEntries[i].Name = FileFullPath.Substring(FileFullPath.LastIndexOf(@"\") + 1);
                        }

                        return STRQFile;
                    }
                }
            }
            catch (Exception Ex)
            {
                throw new MTFCorruptedFileException($"Error reading {FileName}: File seems to be corrupted, please refer to a valid STQ file when using this tool.", Ex);
            }
        }

        private static int AlignTables(int Position)
        {
            return (Position + 15) & ~15;
        }

        private static void ReadRequests(STRQ STRQFile)
        {
            if (STRQFile.Version != (int)STRQVersion.RE5)
                return;

            int RequestCount = BitConverter.ToInt32(STRQFile.HeaderData, RequestCountOffset);
            int RequestStart = RE5EntriesStart + STRQFile.Entries * RE5EntrySize;

            if (RequestCount < 0 || RequestCount > STRQFile.UnknownData.Length / STRQRequest.Size)
                return;

            int SpeakerStart = AlignTables(RequestStart + RequestCount * STRQRequest.Size);
            int SpeakerEnd = RequestStart + STRQFile.UnknownData.Length;

            if (BitConverter.ToInt32(STRQFile.HeaderData, RequestStartOffset) != RequestStart || BitConverter.ToInt32(STRQFile.HeaderData, RandomPathOffset) != -1 || SpeakerStart > SpeakerEnd)
                return;

            for (int i = 0; i < SpeakerTables; i++)
            {
                int TableStart = BitConverter.ToInt32(STRQFile.HeaderData, SpeakerStartOffset + i * 4);

                if (TableStart < SpeakerStart || TableStart > SpeakerEnd)
                    return;
            }

            List<STRQRequest> Requests = new List<STRQRequest>();

            for (int i = 0; i < RequestCount; i++)
            {
                STRQRequest Request = new STRQRequest();
                Array.Copy(STRQFile.UnknownData, i * STRQRequest.Size, Request.Data, 0, STRQRequest.Size);

                if (Request.SoundIndex < -1 || Request.SoundIndex >= STRQFile.Entries)
                    return;

                Requests.Add(Request);
            }

            STRQFile.SpeakerData = STRQFile.UnknownData.Skip(SpeakerStart - RequestStart).ToArray();
            STRQFile.Requests = Requests;
        }

        private static void UpdateLayout(STRQ STRQFile)
        {
            int OldRequestCount = BitConverter.ToInt32(STRQFile.HeaderData, RequestCountOffset);
            int OldRequestStart = BitConverter.ToInt32(STRQFile.HeaderData, RequestStartOffset);
            int OldSpeakerStart = AlignTables(OldRequestStart + OldRequestCount * STRQRequest.Size);

            STRQFile.Entries = STRQFile.STRQEntries.Count;

            int RequestStart = RE5EntriesStart + STRQFile.Entries * RE5EntrySize;
            int SpeakerStart = AlignTables(RequestStart + STRQFile.Requests.Count * STRQRequest.Size);

            BitConverter.GetBytes(STRQFile.Requests.Count).CopyTo(STRQFile.HeaderData, RequestCountOffset);
            BitConverter.GetBytes(RequestStart).CopyTo(STRQFile.HeaderData, RequestStartOffset);

            for (int i = 0; i < SpeakerTables; i++)
            {
                int Offset = SpeakerStartOffset + i * 4;
                int TableStart = BitConverter.ToInt32(STRQFile.HeaderData, Offset) - OldSpeakerStart + SpeakerStart;
                BitConverter.GetBytes(TableStart).CopyTo(STRQFile.HeaderData, Offset);
            }

            STRQFile.UnknownData = new byte[SpeakerStart - RequestStart + STRQFile.SpeakerData.Length];

            for (int i = 0; i < STRQFile.Requests.Count; i++)
                STRQFile.Requests[i].Data.CopyTo(STRQFile.UnknownData, i * STRQRequest.Size);

            STRQFile.SpeakerData.CopyTo(STRQFile.UnknownData, SpeakerStart - RequestStart);

            int FileNamePos = RequestStart + STRQFile.UnknownData.Length;

            for (int i = 0; i < STRQFile.Entries; i++)
            {
                STRQEntry Entry = STRQFile.STRQEntries[i];
                Entry.Index = i;
                Entry.FileNamePos = FileNamePos;
                FileNamePos += StringHelper.PathEncoding.GetByteCount(Entry.Path + Entry.Name) + 1;
            }
        }

        public static void WriteSTRQ(string FilePath, STRQ STRQFile)
        {
            if (STRQFile.Requests != null)
                UpdateLayout(STRQFile);

            using (FileStream FS = new FileStream(FilePath, FileMode.Create))
            {
                using (BinaryWriter BW = new BinaryWriter(FS))
                {
                    BW.Write(StringHelper.PathEncoding.GetBytes(STRQFile.Format));

                    if (STRQFile.Version == (int) STRQVersion.UMVC3 || STRQFile.Version == (int)STRQVersion.MHGEN)
                        BW.Write((int) STRQVersion.RE0);
                    else
                        BW.Write(STRQFile.Version);

                    BW.Write(STRQFile.Entries);
                    BW.Write(STRQFile.HeaderData);

                    for (int i = 0; i < STRQFile.Entries; i++)
                    {
                        BW.Write(STRQFile.STRQEntries[i].FileNamePos);

                        if (STRQFile.Version == (int)STRQVersion.UMVC3)
                            BW.Write(STRQFile.STRQEntries[i].UnknownData3);

                        BW.Write(STRQFile.STRQEntries[i].FileSize);
                        BW.Write(STRQFile.STRQEntries[i].Duration);
                        BW.Write(STRQFile.STRQEntries[i].Channels);

                        if (HasExtendedEntries(STRQFile.Version))
                            BW.Write(STRQFile.STRQEntries[i].DefaultSampleRate && STRQFile.STRQEntries[i].SampleRate == 48000 ? 0 : STRQFile.STRQEntries[i].SampleRate);

                        BW.Write(STRQFile.STRQEntries[i].LoopStart);
                        BW.Write(STRQFile.STRQEntries[i].LoopEnd);

                        if (HasExtendedEntries(STRQFile.Version))
                        {
                            BW.Write(STRQFile.STRQEntries[i].UnknownData1);
                            BW.Write(STRQFile.STRQEntries[i].UnknownData2);
                        }
                    }

                    BW.Write(STRQFile.UnknownData);

                    for (int i = 0; i < STRQFile.Entries; i++)
                    {
                        BW.Write(StringHelper.PathEncoding.GetBytes(STRQFile.STRQEntries[i].Path + STRQFile.STRQEntries[i].Name));
                        BW.Write((byte)0);
                    }
                }
            }
        }

        public static bool ApplySoundInfo(STRQ STRQFile, STRQEntry Entry, SoundInfo Info)
        {
            bool Changed = Entry.Duration != Info.Samples || Entry.Channels != Info.Channels;

            if (UsesFormat(STRQFile.Version, Info.Format))
            {
                Changed |= Entry.FileSize != Info.FileSize;
                Entry.FileSize = Info.FileSize;
            }

            Entry.Duration = Info.Samples;
            Entry.Channels = Info.Channels;

            if (HasExtendedEntries(STRQFile.Version) && Info.SampleRate > 0)
            {
                Changed |= Entry.SampleRate != Info.SampleRate;
                Entry.SampleRate = Info.SampleRate;
            }

            if (Info.HasLoopInfo)
            {
                Changed |= Entry.LoopStart != Info.LoopStart || Entry.LoopEnd != Info.LoopEnd;
                Entry.LoopStart = Info.LoopStart;
                Entry.LoopEnd = Info.LoopEnd;
            }

            return Changed;
        }

        public static string FindSoundFile(STRQEntry Entry, ILookup<string, string> SoundFiles)
        {
            List<string> Candidates = SoundFiles[Entry.Name].ToList();

            if (Candidates.Count <= 1)
                return Candidates.FirstOrDefault();

            string ExpectedPath = (Entry.Path + Entry.Name).Replace('/', '\\');

            return Candidates.FirstOrDefault(x => Path.Combine(Path.GetDirectoryName(x), Path.GetFileNameWithoutExtension(x)).EndsWith(ExpectedPath, StringComparison.OrdinalIgnoreCase));
        }

        public static string GetGamePath(string FilePath)
        {
            string Folder = Path.GetDirectoryName(FilePath) + @"\";
            int Start = Folder.LastIndexOf(@"\sound\", StringComparison.OrdinalIgnoreCase);

            return Start < 0 ? null : Folder.Substring(Start + 1);
        }

        public static STRQEntry AddEntry(STRQ STRQFile, string GamePath, string Name, SoundInfo Info)
        {
            STRQEntry Entry = new STRQEntry();
            Entry.Path = StringHelper.ValidatePath(GamePath);
            Entry.Name = StringHelper.ValidateName(Name);
            Entry.SampleRate = 48000;
            Entry.LoopStart = -1;
            Entry.LoopEnd = -1;

            if (Entry.Name.Length == 0 || STRQFile.STRQEntries.Any(x => string.Equals(x.Path + x.Name, Entry.Path + Entry.Name, StringComparison.OrdinalIgnoreCase)))
                return null;

            ApplySoundInfo(STRQFile, Entry, Info);
            STRQFile.STRQEntries.Add(Entry);
            UpdateLayout(STRQFile);

            return Entry;
        }

        public static int RemoveEntries(STRQ STRQFile, IEnumerable<STRQEntry> Entries)
        {
            HashSet<STRQEntry> Removed = new HashSet<STRQEntry>(Entries);
            List<STRQEntry> Kept = STRQFile.STRQEntries.Where(x => !Removed.Contains(x)).ToList();
            int Silenced = 0;

            foreach (STRQRequest Request in STRQFile.Requests.Where(x => x.SoundIndex >= 0))
            {
                int NewIndex = Kept.IndexOf(STRQFile.STRQEntries[Request.SoundIndex]);

                if (NewIndex >= 0)
                    Request.SoundIndex = NewIndex;
                else
                {
                    SilenceRequest(Request);
                    Silenced++;
                }
            }

            STRQFile.STRQEntries.RemoveAll(x => Removed.Contains(x));
            UpdateLayout(STRQFile);

            return Silenced;
        }

        public static STRQRequest AddRequest(STRQ STRQFile)
        {
            int RequestNumber = STRQFile.Requests.Count == 0 ? 0 : STRQFile.Requests.Max(x => x.RequestNumber) + 1;

            if (RequestNumber > ushort.MaxValue || STRQFile.Requests.Count == 0)
                return null;

            STRQRequest Request = new STRQRequest();
            Request.Data = (byte[])STRQFile.Requests[STRQFile.Requests.Count - 1].Data.Clone();
            Request.RequestNumber = (ushort)RequestNumber;
            Request.Link = -1;
            SilenceRequest(Request);

            STRQFile.Requests.Add(Request);
            UpdateLayout(STRQFile);

            return Request;
        }

        public static int RemoveRequests(STRQ STRQFile, IEnumerable<STRQRequest> Requests)
        {
            HashSet<STRQRequest> Removed = new HashSet<STRQRequest>(Requests);

            while (STRQFile.Requests.Count > 1 && Removed.Remove(STRQFile.Requests[STRQFile.Requests.Count - 1]))
                STRQFile.Requests.RemoveAt(STRQFile.Requests.Count - 1);

            foreach (STRQRequest Request in Removed)
                SilenceRequest(Request);

            UpdateLayout(STRQFile);

            return Removed.Count;
        }

        public static void SilenceRequest(STRQRequest Request)
        {
            Request.Command = (int)STRQCommand.None;
            Request.SoundIndex = -1;
        }

        public static void AssignSound(STRQ STRQFile, STRQRequest Request, int SoundIndex)
        {
            if (SoundIndex < 0)
            {
                SilenceRequest(Request);
                return;
            }

            if (Request.IsSilent)
            {
                STRQRequest Template = STRQFile.Requests
                    .Where(x => x != Request && x.Command == (int)STRQCommand.Play && x.SoundIndex >= 0 && x.Volume > 0)
                    .OrderBy(x => x.Group1 == Request.Group1 && x.Group2 == Request.Group2 ? 0 : 1)
                    .ThenBy(x => Math.Abs(x.RequestNumber - Request.RequestNumber))
                    .FirstOrDefault();

                ushort RequestNumber = Request.RequestNumber;
                short Link = Request.Link;

                if (Template != null)
                    Request.Data = (byte[])Template.Data.Clone();
                else if (Request.Volume <= 0)
                    Request.Volume = 127;

                Request.RequestNumber = RequestNumber;
                Request.Link = Link;
                Request.Command = (int)STRQCommand.Play;
            }

            Request.SoundIndex = SoundIndex;
        }

        public static void UpdateEntries(STRQ STRQFile)
        {
            if (STRQFile.STRQEntries == null || STRQFile.STRQEntries.Count == 0)
                return;

            int BaseOffset = STRQFile.STRQEntries[0].FileNamePos;
            int TempOffset = BaseOffset;

            for (int i = 1; i < STRQFile.Entries + 1; i++)
            {
                STRQEntry Entry = STRQFile.STRQEntries[i - 1];

                // String validations

                string Path = StringHelper.ValidatePath(Entry.Path);
                string Name = StringHelper.ValidateName(Entry.Name);
                string FileFullPath = Path + Name;

                Entry.Path = Path;
                Entry.Name = Name;

                // Update path offsets (not needed for the last entry so we skip the last index)

                if (i >= STRQFile.Entries) 
                    continue;

                TempOffset += StringHelper.PathEncoding.GetByteCount(FileFullPath) + 1;
                STRQFile.STRQEntries[i].FileNamePos = TempOffset;
            }
        }
    }
}
