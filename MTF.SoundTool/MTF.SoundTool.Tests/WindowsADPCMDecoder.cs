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
using System.Runtime.InteropServices;

namespace MTF.SoundTool.Tests
{
    public static class WindowsADPCMDecoder
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct StreamHeader
        {
            public int cbStruct;
            public int fdwStatus;
            public IntPtr dwUser;
            public IntPtr pbSrc;
            public int cbSrcLength;
            public int cbSrcLengthUsed;
            public IntPtr dwSrcUser;
            public IntPtr pbDst;
            public int cbDstLength;
            public int cbDstLengthUsed;
            public IntPtr dwDstUser;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 10)]
            public IntPtr[] dwReservedDriver;
        }

        [DllImport("msacm32.dll")]
        private static extern int acmStreamOpen(out IntPtr Stream, IntPtr Driver, byte[] Source, byte[] Destination, IntPtr Filter, IntPtr Callback, IntPtr Instance, int Flags);

        [DllImport("msacm32.dll")]
        private static extern int acmStreamPrepareHeader(IntPtr Stream, ref StreamHeader Header, int Flags);

        [DllImport("msacm32.dll")]
        private static extern int acmStreamConvert(IntPtr Stream, ref StreamHeader Header, int Flags);

        [DllImport("msacm32.dll")]
        private static extern int acmStreamUnprepareHeader(IntPtr Stream, ref StreamHeader Header, int Flags);

        [DllImport("msacm32.dll")]
        private static extern int acmStreamClose(IntPtr Stream, int Flags);

        public static short[] Decode(string FilePath)
        {
            byte[] Data = File.ReadAllBytes(FilePath);
            int FmtSize = BitConverter.ToInt32(Data, 0x10);
            byte[] Source = new byte[FmtSize];
            Array.Copy(Data, 0x14, Source, 0, FmtSize);

            int Channels = BitConverter.ToUInt16(Source, 2);
            int SampleRate = BitConverter.ToInt32(Source, 4);
            byte[] Destination = new byte[18];
            BitConverter.GetBytes((ushort)1).CopyTo(Destination, 0);
            BitConverter.GetBytes((ushort)Channels).CopyTo(Destination, 2);
            BitConverter.GetBytes(SampleRate).CopyTo(Destination, 4);
            BitConverter.GetBytes(SampleRate * Channels * 2).CopyTo(Destination, 8);
            BitConverter.GetBytes((ushort)(Channels * 2)).CopyTo(Destination, 12);
            BitConverter.GetBytes((ushort)16).CopyTo(Destination, 14);

            int DataPosition = 0x14 + FmtSize;
            int DataSize = BitConverter.ToInt32(Data, DataPosition + 4);
            int OutputSize = DataSize * 8;

            if (acmStreamOpen(out IntPtr Stream, IntPtr.Zero, Source, Destination, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                throw new InvalidOperationException("The Windows MS ADPCM codec could not open the file.");

            IntPtr SourceBuffer = Marshal.AllocHGlobal(DataSize);
            IntPtr OutputBuffer = Marshal.AllocHGlobal(OutputSize);

            try
            {
                Marshal.Copy(Data, DataPosition + 8, SourceBuffer, DataSize);

                StreamHeader Header = new StreamHeader();
                Header.cbStruct = Marshal.SizeOf(typeof(StreamHeader));
                Header.pbSrc = SourceBuffer;
                Header.cbSrcLength = DataSize;
                Header.pbDst = OutputBuffer;
                Header.cbDstLength = OutputSize;
                Header.dwReservedDriver = new IntPtr[10];

                acmStreamPrepareHeader(Stream, ref Header, 0);

                if (acmStreamConvert(Stream, ref Header, 0x34) != 0)
                    throw new InvalidOperationException("The Windows MS ADPCM codec could not decode the file.");

                short[] Result = new short[Header.cbDstLengthUsed / 2];
                Marshal.Copy(OutputBuffer, Result, 0, Result.Length);
                acmStreamUnprepareHeader(Stream, ref Header, 0);

                return Result;
            }
            finally
            {
                acmStreamClose(Stream, 0);
                Marshal.FreeHGlobal(SourceBuffer);
                Marshal.FreeHGlobal(OutputBuffer);
            }
        }
    }
}
