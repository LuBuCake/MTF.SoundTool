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
using System.Runtime.InteropServices;
using MTF.SoundTool.Base.Types;

namespace MTF.SoundTool.Base.Helpers
{
    public class WavePlayer : IDisposable
    {
        private const int WAVE_MAPPER = -1;
        private const uint WHDR_DONE = 0x1;

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WaveFormat
        {
            public ushort FormatTag;
            public ushort Channels;
            public uint SamplesPerSec;
            public uint AvgBytesPerSec;
            public ushort BlockAlign;
            public ushort BitsPerSample;
            public ushort Size;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveHeader
        {
            public IntPtr Data;
            public uint BufferLength;
            public uint BytesRecorded;
            public IntPtr User;
            public uint Flags;
            public uint Loops;
            public IntPtr Next;
            public IntPtr Reserved;
        }

        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(out IntPtr Device, int DeviceID, ref WaveFormat Format, IntPtr Callback, IntPtr Instance, int Flags);

        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr Device, IntPtr Header, int Size);

        [DllImport("winmm.dll")]
        private static extern int waveOutUnprepareHeader(IntPtr Device, IntPtr Header, int Size);

        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr Device, IntPtr Header, int Size);

        [DllImport("winmm.dll")]
        private static extern int waveOutPause(IntPtr Device);

        [DllImport("winmm.dll")]
        private static extern int waveOutRestart(IntPtr Device);

        [DllImport("winmm.dll")]
        private static extern int waveOutReset(IntPtr Device);

        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr Device);

        private static readonly int HeaderSize = Marshal.SizeOf(typeof(WaveHeader));
        private static readonly int FlagsOffset = (int)Marshal.OffsetOf(typeof(WaveHeader), nameof(WaveHeader.Flags));

        private IntPtr Device = IntPtr.Zero;
        private IntPtr Header = IntPtr.Zero;
        private IntPtr Buffer = IntPtr.Zero;

        public object Source { get; private set; }
        public bool IsPaused { get; private set; }
        public bool IsFinished => Header != IntPtr.Zero && ((uint)Marshal.ReadInt32(Header, FlagsOffset) & WHDR_DONE) != 0;
        public bool IsActive => Device != IntPtr.Zero && !IsFinished;

        public bool Play(WAVE WAVEFile, object PlaybackSource)
        {
            Stop();

            if (WAVEFile?.Subchunk2Data == null || WAVEFile.Subchunk2Data.Length == 0)
                return false;

            WaveFormat Format = new WaveFormat
            {
                FormatTag = 1,
                Channels = WAVEFile.NumChannels,
                SamplesPerSec = WAVEFile.SampleRate,
                AvgBytesPerSec = WAVEFile.SampleRate * WAVEFile.NumChannels * 2,
                BlockAlign = (ushort)(WAVEFile.NumChannels * 2),
                BitsPerSample = 16,
                Size = 0
            };

            if (waveOutOpen(out Device, WAVE_MAPPER, ref Format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
            {
                Device = IntPtr.Zero;
                return false;
            }

            int Length = WAVEFile.Subchunk2Data.Length * 2;
            Buffer = Marshal.AllocHGlobal(Length);
            Marshal.Copy(WAVEFile.Subchunk2Data, 0, Buffer, WAVEFile.Subchunk2Data.Length);

            Header = Marshal.AllocHGlobal(HeaderSize);
            Marshal.StructureToPtr(new WaveHeader { Data = Buffer, BufferLength = (uint)Length }, Header, false);

            if (waveOutPrepareHeader(Device, Header, HeaderSize) != 0 || waveOutWrite(Device, Header, HeaderSize) != 0)
            {
                Stop();
                return false;
            }

            Source = PlaybackSource;
            return true;
        }

        public void Pause()
        {
            if (!IsActive || IsPaused)
                return;

            waveOutPause(Device);
            IsPaused = true;
        }

        public void Resume()
        {
            if (!IsActive || !IsPaused)
                return;

            waveOutRestart(Device);
            IsPaused = false;
        }

        public void Stop()
        {
            if (Device != IntPtr.Zero)
            {
                waveOutReset(Device);

                if (Header != IntPtr.Zero)
                    waveOutUnprepareHeader(Device, Header, HeaderSize);

                waveOutClose(Device);
                Device = IntPtr.Zero;
            }

            if (Header != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(Header);
                Header = IntPtr.Zero;
            }

            if (Buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(Buffer);
                Buffer = IntPtr.Zero;
            }

            Source = null;
            IsPaused = false;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
