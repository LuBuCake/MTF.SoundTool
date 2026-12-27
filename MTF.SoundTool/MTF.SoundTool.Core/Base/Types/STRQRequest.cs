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

namespace MTF.SoundTool.Base.Types
{
    public class STRQRequest
    {
        public const int Size = 164;

        public byte[] Data { get; set; } = new byte[Size];

        public ushort RequestNumber
        {
            get => BitConverter.ToUInt16(Data, 0x00);
            set => SetBytes(0x00, BitConverter.GetBytes(value));
        }

        public int Category
        {
            get => BitConverter.ToInt32(Data, 0x04);
            set => SetBytes(0x04, BitConverter.GetBytes(value));
        }

        public int Command
        {
            get => BitConverter.ToInt32(Data, 0x08);
            set => SetBytes(0x08, BitConverter.GetBytes(value));
        }

        public short Group1
        {
            get => BitConverter.ToInt16(Data, 0x16);
            set => SetBytes(0x16, BitConverter.GetBytes(value));
        }

        public short Group2
        {
            get => BitConverter.ToInt16(Data, 0x18);
            set => SetBytes(0x18, BitConverter.GetBytes(value));
        }

        public short Group3
        {
            get => BitConverter.ToInt16(Data, 0x1A);
            set => SetBytes(0x1A, BitConverter.GetBytes(value));
        }

        public byte Priority
        {
            get => Data[0x1C];
            set => Data[0x1C] = value;
        }

        public int Limit
        {
            get => BitConverter.ToInt32(Data, 0x20);
            set => SetBytes(0x20, BitConverter.GetBytes(value));
        }

        public short Link
        {
            get => BitConverter.ToInt16(Data, 0x24);
            set => SetBytes(0x24, BitConverter.GetBytes(value));
        }

        public short Volume
        {
            get => BitConverter.ToInt16(Data, 0x26);
            set => SetBytes(0x26, BitConverter.GetBytes(value));
        }

        public short Pan
        {
            get => BitConverter.ToInt16(Data, 0x28);
            set => SetBytes(0x28, BitConverter.GetBytes(value));
        }

        public int Pitch
        {
            get => BitConverter.ToInt32(Data, 0x2C);
            set => SetBytes(0x2C, BitConverter.GetBytes(value));
        }

        public int EffectSend
        {
            get => BitConverter.ToInt32(Data, 0x30);
            set => SetBytes(0x30, BitConverter.GetBytes(value));
        }

        public int LFESend
        {
            get => BitConverter.ToInt32(Data, 0x34);
            set => SetBytes(0x34, BitConverter.GetBytes(value));
        }

        public int Delay
        {
            get => BitConverter.ToInt32(Data, 0x3C);
            set => SetBytes(0x3C, BitConverter.GetBytes(value));
        }

        public int FadeTime
        {
            get => BitConverter.ToInt32(Data, 0x68);
            set => SetBytes(0x68, BitConverter.GetBytes(value));
        }

        public int SoundIndex
        {
            get => BitConverter.ToInt32(Data, 0x94);
            set => SetBytes(0x94, BitConverter.GetBytes(value));
        }

        public bool IsSilent => Command == (int)STRQCommand.None;

        private void SetBytes(int Offset, byte[] Value) => Value.CopyTo(Data, Offset);
    }

    public enum STRQCommand
    {
        None = 0,
        Play = 1,
        Stop = 2,
        Pause = 3,
        Random = 4,
        FadeIn = 5,
        FadeOut = 6,
        FadeToVolume = 7,
        FadeByVolume = 8,
        FadeToPercentage = 9,
        Prepare = 10,
        Release = 11
    }
}
